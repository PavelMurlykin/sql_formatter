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
