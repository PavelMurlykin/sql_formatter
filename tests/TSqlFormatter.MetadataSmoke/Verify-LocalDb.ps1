# Run in a fresh PowerShell process after a Release build of the SSMS20 project.
# Only this harness creates a disposable LocalDB fixture. The catalog reader has no DDL.
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/../..").Path
$dir=Join-Path $root "src/TSqlFormatter.Ssms20/bin/Release/net472"
foreach ($dll in @('Microsoft.SqlServer.TransactSql.ScriptDom','Newtonsoft.Json','TSqlFormatter.Core')) {
 [void][Reflection.Assembly]::LoadFrom((Resolve-Path "$dir/$dll.dll"))
}
$ct=[Threading.CancellationToken]::None
$svc=[TSqlFormatter.Core.Metadata.SqlServerMetadataService]::new()
$catalog='FormatterStage4_'+[guid]::NewGuid().ToString('N')
$created=$false
$admin=[System.Data.SqlClient.SqlConnection]::new('Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=true;Pooling=false;Connect Timeout=8')
$con=[System.Data.SqlClient.SqlConnection]::new("Server=(localdb)\MSSQLLocalDB;Database=$catalog;Integrated Security=true;Pooling=false;Connect Timeout=8")
function Test-Value($actual,$expected,$label){
 if ($actual -cne $expected) { throw "$label got '$actual' wanted '$expected'" }
 "PASS $label"
}
function Get-Snapshot([bool]$force=$false){$svc.ReadAsync($con,$force,$ct).GetAwaiter().GetResult()}
function Invoke-Fixture([string]$sql) {Invoke-DDL $con $sql}
function Invoke-DDL($connection,[string]$sql) {
 $cmd=$connection.CreateCommand()
 $cmd.CommandText=$sql
 try{[void]$cmd.ExecuteNonQuery()}finally{$cmd.Dispose()}
}
function Test-Expansion([string]$query,$value){
 $plan=[TSqlFormatter.Core.Snippets.QuickSql]::Plan($query.Replace('|',''),$query.IndexOf('|'),$ct,$null)
 if(!$plan){throw 'No plan'}
 $text=$svc.ExpandAsync($con,$plan,$null,$ct).GetAwaiter().GetResult()
 Test-Value $text $value $query
}
function Get-Join([string]$sql,[string]$mapping='', [bool]$byName=$true){
 $plan=[TSqlFormatter.Core.Snippets.QuickSql]::Plan($sql,$sql.Length,$ct,$null)
 if(!$plan){throw 'Missing JOIN plan'}
 $svc.JoinsAsync($con,$plan,$mapping,$byName,$null,$ct).GetAwaiter().GetResult()
}
function Read-Join([string]$sql,[string]$condition){
 $cmd=$con.CreateCommand()
 $cmd.CommandText=$sql+$condition
 try {
  $reader=$cmd.ExecuteReader()
  $values=@(while($reader.Read()){"$($reader[0])/$($reader[1])"})
  $values -join ','
 }finally{if($reader){$reader.Close()};$cmd.Dispose()}
}
try {
 $admin.Open()
 Invoke-DDL $admin "CREATE DATABASE [$catalog];"
 $created=$true
 $con.Open()
 $setup=@'
CREATE SCHEMA qs AUTHORIZATION dbo;
GO
CREATE TYPE qs.Code FROM nvarchar(26) NOT NULL;
GO
CREATE TABLE qs.Regions (
 TenantId int NOT NULL,
 RegionId int NOT NULL,
 RegionName qs.Code NOT NULL,
 CONSTRAINT PK_QSRegions PRIMARY KEY (TenantId,RegionId)
);
CREATE TABLE qs.Orders (
 Id int NOT NULL PRIMARY KEY,
 TenantId int NOT NULL,
 RegionId int NOT NULL,
 [Order] decimal(18,4) NULL,
 CONSTRAINT FK_QSRegion FOREIGN KEY (TenantId,RegionId) REFERENCES qs.Regions(TenantId,RegionId)
);
CREATE INDEX IX_QSByRegion ON qs.Orders (RegionId DESC,TenantId) INCLUDE ([Order]);
INSERT qs.Regions VALUES (1,5,N'North'),(2,5,N'East');
INSERT qs.Orders VALUES(250,1,5,45.1200),(500,2,5,123.4500);
GO
CREATE VIEW qs.VisibleOrders AS SELECT Id, [Order] AS [Value] FROM qs.Orders;
GO
CREATE PROCEDURE qs.ListOrders @TenantId int, @Amount decimal(18,4) OUTPUT AS
 SELECT @Amount=SUM([Order]) FROM qs.Orders WHERE TenantId=@TenantId;
GO
CREATE FUNCTION qs.Increment(@Number int) RETURNS int AS BEGIN RETURN @Number+1; END
GO
CREATE USER CatalogReader WITHOUT LOGIN;
GRANT SELECT ON qs.VisibleOrders TO CatalogReader;
'@
 foreach($batch in ($setup -split '(?m)^GO\s*$')) {
  if ($batch.Trim()) {Invoke-DDL $con $batch}
 }
 $a=Get-Snapshot
 Test-Value ([object]::ReferenceEquals((Get-Snapshot),$a)) $true 'cache hit'
 Test-Value $a.Columns.Count 9 '7 table columns and 2 view columns, no internal rows'
 Test-Value (@($a.Indexes | Where-Object { !$a.Objects.ContainsKey($_.ObjectId) }).Count) 0 'no orphan indexes'
 Test-Value (@($a.IndexColumns | Where-Object { !$a.Objects.ContainsKey($_.ObjectId) }).Count) 0 'no orphan index columns'
 $schema=($a.Schemas.Keys | Where-Object {$a.Schemas[$_] -eq 'qs'})
 $objects=@($a.Objects.Values | Where-Object SchemaId -eq $schema)
 Test-Value $objects.Count 5 '5 visible objects'
 $orders=$objects | Where-Object Name -eq 'Orders'
 $regions=$objects | Where-Object Name -eq 'Regions'
 $proc=$objects | Where-Object Name -eq 'ListOrders'
 $fn=$objects | Where-Object Name -eq 'Increment'
 $view=$objects | Where-Object Name -eq 'VisibleOrders'
 Test-Value $view.Kind 'V' 'view'
 Test-Value $orders.Kind 'U' 'table'
 Test-Value $proc.HasSqlModule $true 'module'
 Test-Value ($svc.ReadDefinitionAsync($con,$proc.Id,$ct).GetAwaiter().GetResult() -match 'SUM\(') $true 'definition on demand'
 Test-Value (@($a.Parameters | Where-Object ObjectId -eq $proc.Id).Count) 2 'parameters'
 Test-Value ($a.Parameters | Where-Object {$_.ObjectId -eq $proc.Id -and $_.Ordinal -eq 2}).Output $true 'output'
 Test-Value (@($a.Parameters | Where-Object ObjectId -eq $fn.Id).Count) 2 'function return and input'
 $t=($a.Columns | Where-Object {$_.ObjectId -eq $regions.Id -and $_.Name -eq 'RegionName'}).TypeId
 Test-Value $a.Types[$t].Name 'Code' 'alias type'
 Test-Value ($a.Indexes | Where-Object {$_.ObjectId -eq $regions.Id -and $_.PrimaryKey}).Name 'PK_QSRegions' 'primary key'
 Test-Value (@($a.IndexColumns | Where-Object {$_.ObjectId -eq $orders.Id -and $_.Included}).Count) 1 'INCLUDE'
 Test-Value (@($a.ForeignKeyColumns | Where-Object ConstraintId -eq ($a.ForeignKeys | Where-Object Name -eq 'FK_QSRegion').Id).Count) 2 'FK parts'
 Test-Expansion 'SELECT o.*| FROM qs.Orders o' 'o.Id, o.TenantId, o.RegionId, o.[Order]'
 Test-Expansion 'WITH q AS (SELECT o.* FROM qs.Orders o) SELECT d.*| FROM (SELECT q.*, 1 AS [Rank No] FROM q) d' 'd.Id, d.TenantId, d.RegionId, d.[Order], d.[Rank No]'
 Test-Expansion 'WITH q AS (SELECT Id AS [Key], [Order] AS Amount FROM qs.Orders) SELECT *| FROM q' 'q.[Key], q.Amount'
 Test-Expansion 'WITH q AS (SELECT o.* FROM qs.Orders o) SELECT *| FROM q a JOIN q b ON a.Id=b.Id' 'a.Id, a.TenantId, a.RegionId, a.[Order], b.Id, b.TenantId, b.RegionId, b.[Order]'
 Test-Expansion 'SELECT *| FROM (SELECT o.*, 1 AS Id FROM qs.Orders o) d' $null
 Test-Expansion 'SELECT *| FROM qs.VisibleOrders v' 'v.Id, v.Value'
 Test-Expansion 'SELECT * FROM qs.Regions r JOIN qs.Orders o|' ' ON o.TenantId = r.TenantId AND o.RegionId = r.RegionId'
 Test-Expansion 'SELECT * FROM qs.Orders o JOIN qs.Regions r|' ' ON r.TenantId = o.TenantId AND r.RegionId = o.RegionId'
 Invoke-Fixture @'
CREATE TABLE dbo.Clients (
 ClientId int NOT NULL PRIMARY KEY,
 ClientName nvarchar(32) NOT NULL
);
CREATE TABLE dbo.Contracts (
 ContractId int PRIMARY KEY,
 BillingId int NOT NULL,
 ShippingId int NOT NULL,
 CONSTRAINT FK_Billing FOREIGN KEY (BillingId) REFERENCES dbo.Clients(ClientId),
 CONSTRAINT FK_Shipping FOREIGN KEY (ShippingId) REFERENCES dbo.Clients(ClientId)
);
CREATE TABLE dbo.Sales (
 SaleId int NOT NULL PRIMARY KEY,
 SiteNo int NOT NULL,
 Price decimal(10,2) NOT NULL
);
CREATE TABLE dbo.Regions (
 SiteNo int NOT NULL PRIMARY KEY,
 Area nvarchar(32) NOT NULL
);
CREATE TABLE dbo.Managers (
 ManagerId int NOT NULL PRIMARY KEY,
 SupervisorId int NULL CONSTRAINT FK_Supervisor REFERENCES dbo.Managers(ManagerId)
);
CREATE TABLE dbo.Locations (
 TenantId int NOT NULL,
 LocationId int NOT NULL,
 Label nvarchar(32) NOT NULL,
 CONSTRAINT PK_Locations PRIMARY KEY(TenantId, LocationId)
);
CREATE TABLE dbo.Deliveries (
 DeliveryId int NOT NULL PRIMARY KEY,
 TenantId int NOT NULL,
 LocationId int NOT NULL,
 CONSTRAINT FK_DeliveryLocation FOREIGN KEY(TenantId, LocationId) REFERENCES dbo.Locations(TenantId, LocationId)
);
INSERT dbo.Clients VALUES (1,N'North'),(2,N'East');
INSERT dbo.Contracts VALUES(100,1,2),(200,2,1);
INSERT dbo.Sales VALUES (10,1,39.50),(20,2,94.25);
INSERT dbo.Regions VALUES (1,N'North'),(2,N'East');
INSERT dbo.Managers VALUES(1,NULL),(2,1);
INSERT dbo.Locations VALUES (1,5,N'North'),(2,5,N'East');
INSERT dbo.Deliveries VALUES(10,1,5),(20,2,5);
'@
 $null=Get-Snapshot $true
 $fk='SELECT d.DeliveryId, l.Label FROM dbo.Locations l JOIN dbo.Deliveries d'
 $unique=Get-Join $fk
 Test-Value $unique.Automatic ' ON d.TenantId = l.TenantId AND d.LocationId = l.LocationId' 'Composite ON automatic'
 Test-Value (Read-Join $fk ($unique.Automatic+' ORDER BY d.DeliveryId')) '10/North,20/East' 'Execute composite ON'
 $two='SELECT c.ContractId, p.ClientName FROM dbo.Clients p LEFT JOIN dbo.Contracts AS c'
 $choices=Get-Join $two
 Test-Value $choices.Items.Count 2 'two FK choices'
 Test-Value $choices.Automatic $null 'ambiguous FK requires confirmation'
 Test-Value (Read-Join $two ($choices.Items[0].Condition+' ORDER BY c.ContractId')) '100/North,200/East' 'execute billing'
 Test-Value (Read-Join $two ($choices.Items[1].Condition+' ORDER BY c.ContractId')) '100/East,200/North' 'execute shipping'
 $loop=Get-Join 'SELECT e.ManagerId AS Staff, m.ManagerId AS Supervisor FROM dbo.Managers e JOIN dbo.Managers m'
 Test-Value $loop.Items.Count 2 'both self-join directions'
 Test-Value $loop.Automatic $null 'self-join confirmation'
 $guess=Get-Join 'SELECT s.Price, a.Area FROM dbo.Sales s JOIN dbo.Regions a'
 Test-Value $guess.Items[0].Condition ' ON a.SiteNo = s.SiteNo' 'same name and type'
 Test-Value $guess.Automatic $null 'single guess requires confirmation'
 Test-Value (Get-Join 'SELECT s.Price, a.Area FROM dbo.Sales s JOIN dbo.Regions a' '' $false).Items.Count 0 'name matching disabled'
 $manual=Get-Join 'SELECT s.Price, a.Area FROM dbo.Sales s JOIN dbo.Regions a' 'dbo.Sales.SiteNo = dbo.Regions.SiteNo' $false
 Test-Value $manual.Items[0].Origin.ToString() 'Rule' 'manual mapping'
 Test-Value $manual.Automatic $null 'manual rule needs approval'
 Test-Value (Get-Join 'SELECT * FROM dbo.Sales s JOIN dbo.Clients p').Items.Count 0 'no matching columns'
 $constrained=Get-Join $fk 'dbo.Deliveries.TenantId = dbo.Locations.TenantId AND dbo.Deliveries.LocationId = dbo.Locations.LocationId'
 Test-Value $constrained.Items.Count 1 'identical conditions collapsed'

 # Execute accepted conditions on known data. Client code never executes the editor text.
 $namedSql='SELECT s.SaleId, a.Area FROM dbo.Sales s JOIN dbo.Regions a'
 Test-Value (Read-Join $namedSql ($guess.Items[0].Condition+' ORDER BY s.SaleId')) '10/North,20/East' 'execute name match'
 $mappedSql='SELECT s.SaleId, p.ClientName FROM dbo.Sales s JOIN dbo.Clients p'
 $configured=Get-Join $mappedSql 'dbo.Sales.SiteNo = dbo.Clients.ClientId' $false
 Test-Value $configured.Items[0].Condition ' ON p.ClientId = s.SiteNo' 'different names by rule'
 Test-Value (Read-Join $mappedSql ($configured.Items[0].Condition+' ORDER BY s.SaleId')) '10/North,20/East' 'execute mapped pair'
 $hierarchy='SELECT e.ManagerId, m.ManagerId FROM dbo.Managers e JOIN dbo.Managers m'
 Test-Value (Read-Join $hierarchy $loop.Items[0].Condition) '1/2' 'execute supervisor to employee'
 Test-Value (Read-Join $hierarchy $loop.Items[1].Condition) '2/1' 'execute employee to supervisor'
 Invoke-Fixture 'ALTER TABLE dbo.Deliveries NOCHECK CONSTRAINT FK_DeliveryLocation'
 $null=Get-Snapshot $true
 Test-Value (Get-Join $fk '' $false).Items.Count 0 'disabled foreign key ignored'
 Invoke-Fixture 'ALTER TABLE dbo.Deliveries WITH NOCHECK CHECK CONSTRAINT FK_DeliveryLocation'
 $null=Get-Snapshot $true
 $untrusted=Get-Join $fk
 Test-Value $untrusted.Automatic $null 'untrusted foreign key needs confirmation'
 Test-Value $untrusted.Items[0].Origin.ToString() 'UntrustedKey' 'untrusted foreign key labelled'
 Invoke-Fixture 'ALTER TABLE dbo.Deliveries WITH CHECK CHECK CONSTRAINT FK_DeliveryLocation'
 $null=Get-Snapshot $true
 Test-Value (Get-Join $fk).Automatic $unique.Automatic 'foreign key trusted after validation'

 $b=Get-Snapshot $true
 Test-Value ([object]::ReferenceEquals($a,$b)) $false 'forced refresh'
 Invoke-Fixture "EXECUTE AS USER = 'CatalogReader'"
 try {
  $limited=Get-Snapshot
  Test-Value ([object]::ReferenceEquals($limited,$b)) $false 'context isolation'
  Test-Value $limited.Objects.ContainsKey($orders.Id) $false 'hidden table'
  Test-Value $limited.Objects.ContainsKey($view.Id) $true 'visible view'
  Test-Value ($null -eq $svc.ReadDefinitionAsync($con,$proc.Id,$ct).GetAwaiter().GetResult()) $true 'definition hidden'
  Test-Expansion 'SELECT *| FROM qs.Orders o' $null
 } finally { Invoke-Fixture 'REVERT' }
 Test-Value ([object]::ReferenceEquals((Get-Snapshot),$b)) $true 'restored principal'
 $con.ChangeDatabase('tempdb')
 Test-Value ([object]::ReferenceEquals((Get-Snapshot),$b)) $false 'database isolation'
 $con.ChangeDatabase($catalog)
 $svc.Enabled=$false
 try { [void](Get-Snapshot);throw 'access still enabled' }catch {if($_.Exception.GetBaseException() -isnot [OperationCanceledException]){throw}}
 $svc.Enabled=$true
 Test-Value ([object]::ReferenceEquals((Get-Snapshot),$b)) $false 'disable evicts cache'
 $old=Get-Snapshot
 Invoke-Fixture "WAITFOR DELAY '00:00:00.030'"
 Invoke-Fixture 'ALTER VIEW qs.VisibleOrders AS SELECT Id, TenantId, [Order] AS [Value] FROM qs.Orders;'
 Test-Expansion 'SELECT *| FROM qs.VisibleOrders v' 'v.Id, v.TenantId, v.Value'
 Test-Value ([object]::ReferenceEquals((Get-Snapshot),$old)) $false 'changed view invalidates snapshot'
}finally{
 $con.Dispose()
 try {
  if($created) { Invoke-DDL $admin "DROP DATABASE [$catalog];" }
 }finally{$admin.Dispose()}
}
