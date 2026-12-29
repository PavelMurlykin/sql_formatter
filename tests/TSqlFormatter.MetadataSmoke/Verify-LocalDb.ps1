# Run in a fresh PowerShell process after a Release build or point -AssemblyDirectory at extracted VSIX libraries.
# Only this harness creates a disposable LocalDB fixture. The catalog reader has no DDL.
param([string]$AssemblyDirectory, [switch]$LargeCatalog)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/../..").Path
$dir=Join-Path $root "src/TSqlFormatter.Ssms20/bin/Release/net472"
if ($AssemblyDirectory) { $dir=(Resolve-Path -LiteralPath $AssemblyDirectory).Path }
foreach ($dll in @('Microsoft.SqlServer.TransactSql.ScriptDom','Newtonsoft.Json','TSqlFormatter.Core','TSqlFormatter.Configuration')) {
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
 # Stage 7. Only the harness substitutes sample values and executes generated text.
 $parser=[Microsoft.SqlServer.TransactSql.ScriptDom.TSql180Parser]::new($true)
 function Test-ParsedSql([string]$sql){
  $reader=[IO.StringReader]::new($sql)
  $errors=$null
  try { [void]$parser.Parse($reader,[ref]$errors) } finally { $reader.Dispose() }
  if($errors.Count){throw "Generated SQL parse error: $($errors[0].Message)"}
 }
 function Get-CommandEdit([string]$sql,[bool]$types=$true,[bool]$variables=$false){
  $plan=[TSqlFormatter.Core.Snippets.QuickSql]::Plan($sql,$sql.Length,$ct,$null)
  if(!$plan){throw "No plan for $sql"}
  $edit=$svc.CommandAsync($con,$plan,$types,$variables,$null,$ct).GetAwaiter().GetResult()
  if($edit){ Test-ParsedSql $edit.Text }
  $edit
 }
 function Test-Scalar([string]$sql,$expected,$label){
  $cmd=$con.CreateCommand()
  $cmd.CommandText=$sql
  try { Test-Value $cmd.ExecuteScalar() $expected $label } finally { $cmd.Dispose() }
 }
 Invoke-Fixture @'
CREATE TABLE qs.Calls (Id int IDENTITY, InputValue decimal(12,2));
CREATE TABLE qs.Invoice (
 Id int IDENTITY NOT NULL,
 Tenant int NOT NULL,
 [Line total] decimal(12,2) NOT NULL,
 Label nvarchar(40) NULL DEFAULT N'new',
 Tax AS ([Line total] * 0.2),
 Stamp rowversion,
 CONSTRAINT PK_Invoice PRIMARY KEY(Tenant,Id)
);
CREATE TABLE qs.NoKey (Amount int NOT NULL);
INSERT INTO qs.NoKey VALUES (1),(2);
CREATE TABLE qs.AutoOnly (Id bigint IDENTITY, Stamp rowversion);
CREATE TABLE qs.HistoryItem (Id int NOT NULL PRIMARY KEY, ItemName varchar(20),
 Starts datetime2 GENERATED ALWAYS AS ROW START NOT NULL DEFAULT SYSUTCDATETIME(),
 Ends datetime2 GENERATED ALWAYS AS ROW END NOT NULL DEFAULT '9999-12-31 23:59:59.9999999',
 PERIOD FOR SYSTEM_TIME (Starts, Ends));
'@
 Invoke-Fixture 'CREATE TYPE qs.InputRows AS TABLE (Id int);'
 Invoke-Fixture @'
CREATE OR ALTER PROCEDURE qs.Calculate
 @total decimal(12,2), @rows qs.InputRows READONLY, @optional int=7, @result int OUTPUT
AS
 INSERT INTO qs.Calls(InputValue) VALUES (@total);
 SELECT @result = ISNULL(@total,0)+@optional+COUNT(*) FROM @rows;
'@
 Invoke-Fixture "CREATE VIEW qs.InvoiceView AS SELECT Id, Tenant, Label FROM qs.Invoice;"
 Invoke-Fixture "CREATE FUNCTION qs.IncrementAmount(@n int) RETURNS int AS BEGIN RETURN @n+1; END;"
 Invoke-Fixture "CREATE TRIGGER qs.InvoiceTrigger ON qs.Invoice AFTER INSERT AS BEGIN SET NOCOUNT ON; END;"
 Invoke-Fixture "CREATE PROCEDURE qs.HiddenProc WITH ENCRYPTION AS SELECT 1;"
 $insert=Get-CommandEdit 'INSERT INTO qs.Invoice'
 Test-Value $insert.Parameters.Count 3 'INSERT omits identity, computed, rowversion'
 Test-Value ($insert.Text.Contains('decimal(12,2) NOT NULL')) $true 'INSERT required precision and scale'
 Test-Value ($insert.Text.Contains('nvarchar(40) NULL DEFAULT')) $true 'INSERT Unicode size and default'
 Test-Scalar 'SELECT COUNT(*) FROM qs.Invoice' 0 'generation is read only'
 Invoke-Fixture ('DECLARE @Tenant int = 4, @value3 decimal(12,2) = 80; ' + $insert.Text)
 Test-Scalar "SELECT COUNT(*) FROM qs.Invoice WHERE Label=N'new' AND Tax=16" 1 'execute INSERT with server default'
 $only=Get-CommandEdit 'INSERT qs.AutoOnly'
 Invoke-Fixture $only.Text
 Test-Scalar 'SELECT COUNT(*) FROM qs.AutoOnly' 1 'execute DEFAULT VALUES'
 $period=Get-CommandEdit 'INSERT qs.HistoryItem'
 Test-Value $period.Parameters.Count 2 'omit generated period'
 Invoke-Fixture ("DECLARE @Id int=1, @ItemName varchar(20)='Part';" + $period.Text)
 Test-Scalar 'SELECT COUNT(*) FROM qs.HistoryItem WHERE Starts < Ends' 1 'execute INSERT with generated period'
 Invoke-Fixture "INSERT qs.Invoice (Tenant,[Line total]) VALUES (4,1),(3,2)"
 $update=Get-CommandEdit 'UPDATE qs.Invoice' $false
 Test-Value ($update.Text.Contains('/*')) $false 'UPDATE types disabled'
 Test-Value ($update.Text -match 'WHERE Tenant = @Tenant\s+AND Id = @Id') $true 'UPDATE in primary key order'
 Invoke-Fixture ("DECLARE @Tenant int=4,@Id int=1,@value3 decimal(12,2)=90,@Label nvarchar(40)=N'paid';" + $update.Text)
 Test-Scalar "SELECT SUM(CASE WHEN Tenant=4 AND Label=N'paid' AND Tax=18 THEN 1 ELSE 0 END) FROM qs.Invoice" 1 'execute composite key UPDATE'
 Test-Scalar "SELECT COUNT(*) FROM qs.Invoice WHERE Label='new'" 2 'other rows preserved'
 $safe=Get-CommandEdit 'UPDATE qs.NoKey'
 Test-Value ($safe.Text.Contains('WHERE 1 = 0')) $true 'no PK guard'
 Test-Scalar ('DECLARE @Amount int=10;' + $safe.Text + '; SELECT @@ROWCOUNT;') 0 'guard affects zero rows'
 $call=Get-CommandEdit 'EXEC qs.Calculate'
 Test-Scalar 'SELECT COUNT(*) FROM qs.Calls' 0 'generating EXEC did not invoke the procedure'
 Test-Value ($call.Text -match '@optional = DEFAULT') $true 'optional argument'
 Test-Value ($call.Text -match '@result = @result OUTPUT') $true 'output binding'
 Test-Value ($call.Text -match 'DECLARE @rows \[qs\]\.\[InputRows\]') $true 'typed table variable'
 $values=@(foreach($field in $call.Parameters){$call.Text.Substring($field.StartOffset,$field.Length)})
 Test-Value ($values -join '/') 'NULL/NULL/DEFAULT' 'Tab spans match values'
 Test-Scalar ($call.Text + '; SELECT @result') 7 'execute procedure with DEFAULT, TVP and OUTPUT'
 $vars=Get-CommandEdit 'EXECUTE qs.Calculate' $false $true
 Test-Scalar ($vars.Text.Replace('decimal(12,2) = NULL','decimal(12,2) = 10') + '; SELECT @result') 17 'execute DECLARE block'
 Test-Scalar 'SELECT COUNT(*) FROM qs.Calls' 2 'two explicit procedure runs'
 foreach($target in @('PROCEDURE qs.Calculate','VIEW qs.InvoiceView','FUNCTION qs.IncrementAmount','TRIGGER qs.InvoiceTrigger')){
  $edit=Get-CommandEdit "ALTER $target"
  if (!$edit) {throw "No edit for $target"}
  Test-Value ($edit.Text.Trim() -replace '\s+', ' ').StartsWith("ALTER $target") $true "module header $target"
  Invoke-Fixture $edit.Text
 }
 Test-Scalar 'SELECT qs.IncrementAmount(10)' 11 'call altered function'
 Test-Scalar 'SELECT COUNT(*) FROM qs.InvoiceView' 3 'read altered view'
 Test-Value (Get-CommandEdit 'ALTER PROC qs.HiddenProc') $null 'encrypted definition'
 Test-Value (Get-CommandEdit 'ALTER PROC qs.InvoiceView') $null 'mismatched type'
 Test-Value (Get-CommandEdit 'EXEC qs.Missing') $null 'missing procedure'
 Test-Value (Get-CommandEdit 'UPDATE qs.InvoiceView') $null 'no table metadata for a view'
 # Generate ALTER again after the server has stored the ALTER definition.
 Test-Value ((Get-CommandEdit 'ALTER VIEW qs.InvoiceView').Text.Trim().StartsWith('ALTER VIEW')) $true 'repeat ALTER'
 Test-Value (Get-CommandEdit 'UPDATE qs.AutoOnly') $null 'no writable columns'
 Invoke-Fixture 'ALTER PROCEDURE qs.Calculate @n int=4 AS SELECT @n;'
 Test-Scalar ((Get-CommandEdit 'EXEC qs.Calculate').Text) 4 'reload changed parameters'
 $query='SELECT i.Tenant AS site, UPPER(i.Label) AS label, SUM(i.[Line total]) total, COUNT(*) n FROM qs.Invoice AS i GB'
 $group=[TSqlFormatter.Core.Snippets.QuickSql]::Plan($query,$query.Length,$ct,$null)
 Test-Value $group.GroupBy 'GROUP BY i.Tenant, UPPER(i.Label)' 'GROUP BY ignores aliases and aggregates'
 Test-ParsedSql ($query.Replace(' GB',' '+$group.GroupBy))
 Test-Scalar ('SELECT SUM(total) FROM (' + $query.Replace(' GB',' '+$group.GroupBy) + ') x') 93 'execute grouped query'
 # Stage 8. The input is literal TSV. No clipboard or editor automation is involved.
 $editorSql="SELECT N'GO;';`r`nGO`r`nBEGIN SELECT CASE WHEN 1=1 THEN 42 END; END;"
 function Find-SqlPart([string]$sql,[int]$at,[string]$action){
  $part=[TSqlFormatter.Core.Navigation.QueryNavigation]::Find($sql,$at,$action,$ct)
  if($null -eq $part){throw "No destination for $action"}
  $sql.Substring($part.StartOffset,$part.Length)
 }
 $statement=Find-SqlPart $editorSql $editorSql.IndexOf('42') 'SelectStatement'
 Test-Scalar $statement 42 'execute selected nested statement'
 Test-Value (Find-SqlPart $editorSql $editorSql.IndexOf('BEGIN') 'NextStatement') $statement 'navigate into BEGIN'
 Test-Value (Find-SqlPart $editorSql $editorSql.IndexOf('CASE') 'MatchPair') 'END' 'CASE navigation'
 Test-Value (Find-SqlPart $editorSql $editorSql.LastIndexOf('END') 'MatchPair') 'BEGIN' 'BEGIN navigation'
 $pair='INSERT qs.Invoice (Tenant, [Line total]) VALUES (2,18.75),(3,21.50);'
 Test-Value (Find-SqlPart $pair $pair.IndexOf('21.50') 'MatchPair') '[Line total]' 'VALUES to column'
 Test-Value (Find-SqlPart $pair $pair.IndexOf('Tenant') 'MatchPair') '2' 'column to VALUES'

 function Resolve-Names([string]$sql){
  $svc.QualifyAsync($con,$sql,$ct).GetAwaiter().GetResult()
 }
 Invoke-Fixture @'
CREATE TABLE dbo.[Quick items] (Id int NOT NULL, [Gross amount] decimal(12,2));
INSERT dbo.[Quick items] VALUES (1,10.25),(2,20.50);
CREATE TABLE dbo.QuickLabels (Id int NOT NULL, Label nvarchar(10));
INSERT dbo.QuickLabels VALUES (1,N'One'),(2,N'Two');
'@
 $source='SELECT SUM([Gross amount]) AS total FROM [Quick items] i JOIN QuickLabels l ON i.Id=l.Id WHERE Label <> N''Id'';'
 $bound=Resolve-Names $source
 Test-Value $bound 'SELECT SUM(i.[Gross amount]) AS total FROM dbo.[Quick items] i JOIN dbo.QuickLabels l ON i.Id=l.Id WHERE l.Label <> N''Id'';' 'schema and unique column qualification'
 Test-Scalar $source 30.75 'original joined SELECT'
 Test-Scalar $bound 30.75 'rewritten joined SELECT'
 Test-Value (Resolve-Names $bound) $null 'second qualification is a no-op'
 Test-Value (Resolve-Names 'SELECT Id FROM dbo.[Quick items] i JOIN dbo.QuickLabels l ON l.Id=i.Id;') $null 'ambiguous Id left alone'
 Test-Value (Resolve-Names 'SELECT Label FROM UnknownTable;') $null 'unknown source'
 Test-Value (Resolve-Names 'SELECT TOP 1 x.Id FROM (SELECT Id FROM QuickLabels) x') $null 'nested scope'
 Test-Value (Resolve-Names 'SELECT Id FROM #local;') $null 'no temp binding'
 Test-Value (Resolve-Names 'USE master; SELECT Id FROM QuickLabels;') $null 'no database switch'
 Test-Value (Resolve-Names 'UPDATE QuickLabels SET Label=N''Changed'' WHERE Id=2;') 'UPDATE dbo.QuickLabels SET Label=N''Changed'' WHERE Id=2;' 'DML object qualification'
 Test-Scalar "SELECT COUNT(*) FROM dbo.QuickLabels WHERE Label=N'Changed'" 0 'qualification did not run DML'
 function Wrap-Sql([string]$sql,[string]$mode){
  $wrapped=[TSqlFormatter.Core.Navigation.SqlSurround]::Wrap($sql,$mode,'',"`r`n",$ct)
  if(!$wrapped){throw "No wrapper for $mode"}
  $wrapped
 }
 $inner="SELECT SUM([Gross amount]) AS total FROM dbo.[Quick items]; -- keep"
 foreach($mode in @('Cte','DerivedTable','TryCatch','Transaction')){
  $wrapped=Wrap-Sql $inner $mode
  Test-ParsedSql $wrapped
  Test-Scalar $wrapped 30.75 "execute $mode"
 }
 Test-Scalar (Wrap-Sql 'SELECT SUM([Gross amount]) FROM dbo.[Quick items]' 'Cte') 30.75 'CTE supplies an output name'
 Test-Scalar (Wrap-Sql 'SELECT 19' 'DerivedTable') 19 'derived unnamed expression'
 Test-Scalar (Wrap-Sql $inner 'Exists') 1 'execute EXISTS'
 Test-Scalar ('SELECT '+(Wrap-Sql '6+2' 'Parentheses')+'*3') 24 'expression precedence'
 Test-Scalar ('SELECT '+(Wrap-Sql "O'Brien" 'QuotedText')) "O'Brien" 'quoted SQL literal'
 $escaped=Wrap-Sql 'a]b' 'Brackets'
 Test-Scalar "SELECT $escaped FROM (SELECT 2 AS $escaped) x;" 2 'escaped identifier'
 $change=Wrap-Sql "UPDATE dbo.QuickLabels SET Label=N'Changed' WHERE Id=2; THROW 51000, 'rollback check', 1;" 'Transaction'
 try { Invoke-Fixture $change; throw 'expected test exception' }
 catch { if($_.Exception.GetBaseException().Number -ne 51000){throw} }
 Test-Scalar 'SELECT @@TRANCOUNT' 0 'transaction closed after exception'
 Test-Scalar "SELECT COUNT(*) FROM dbo.QuickLabels WHERE Label=N'Two'" 1 'failed transaction rolled back'

 $format=[TSqlFormatter.Core.Formatting.FormattingOptions]::Default
 $opt=[TSqlFormatter.Core.QueryResults.QueryResultOptions]::new($true,$false)
 $cells=[TSqlFormatter.Core.QueryResults.TsvTable]::Parse("Id`tLabel`r`n3`tO'Brien`r`n4`tFour",$ct)
 $ids=[TSqlFormatter.Core.QueryResults.TsvTable]::Parse("Id`r`n1`r`n3",$ct)
 $inList=[TSqlFormatter.Core.QueryResults.QueryResultSql]::CreateIn($ids,$opt,$format,$ct)
 $outside=[TSqlFormatter.Core.QueryResults.QueryResultSql]::CreateNotIn($ids,$opt,$format,$ct)
 $ins=[TSqlFormatter.Core.QueryResults.QueryResultSql]::CreateInsert($cells,'dbo.QuickLabels',$opt,$format,$ct)
 $rows=[TSqlFormatter.Core.QueryResults.QueryResultSql]::CreateValues($cells,$opt,$format,$ct)
 $tmp=[TSqlFormatter.Core.QueryResults.QueryResultSql]::CreateTempTable($cells,$opt,$format,$ct)
 Test-Scalar 'SELECT COUNT(*) FROM dbo.QuickLabels' 2 'preview generation did not run INSERT'
 Invoke-Fixture $ins
 Test-Scalar "SELECT COUNT(*) FROM dbo.QuickLabels WHERE Id $inList" 2 'execute INCL'
 Test-Scalar "SELECT SUM(Id) FROM dbo.QuickLabels WHERE Id $outside" 6 'execute NINCL'
 Test-Scalar "SELECT COUNT(*) FROM dbo.QuickLabels WHERE Label=N'O''Brien'" 1 'execute INSCL'
 Test-Scalar "SELECT SUM(Id) FROM ($rows) v(Id, Label);" 7 'execute VALCL'
 Test-Scalar ($tmp+' SELECT SUM(Id) FROM #Clipboard;') 7 'execute TTCL'
 $dupes=[TSqlFormatter.Core.QueryResults.TsvTable]::Parse("Id`tId`r`n1`t2",$ct)
 try {
  [void][TSqlFormatter.Core.QueryResults.QueryResultSql]::CreateTempTable($dupes,$opt,$format,$ct)
  throw 'accepted duplicate TSV headers'
 } catch { if($_.Exception.GetBaseException() -isnot [TSqlFormatter.Core.QueryResults.ResultDataException]){throw} }
 Test-Scalar 'SELECT COUNT(*) FROM dbo.QuickLabels' 4 'invalid clipboard data left rows intact'
 # Stage 9. Round-trip a user draft before using it with this active catalog.
 $settings=[TSqlFormatter.Configuration.QuickSqlSettings]::new()
 $settings.CacheMinutes=0
 $settings.JoinRules='dbo.Sales.SiteNo = dbo.Clients.ClientId'
 $settings.JoinByName=$false
 $settings.IgnoreCase=$false
 $settings.DeclareInputs=$true
 $settings.CommandTypes=$false
 $library=[TSqlFormatter.Configuration.QuickSnippetLibrary]::new([TSqlFormatter.Core.Snippets.SnippetStore]::BuiltIn,$settings)
 $sample=$library.Add('Quick sum',$null)
 $sample.Shortcut='stageNine'
 $sample.Body='SELECT SUM(Id) FROM dbo.QuickLabels;'
 $library.SaveTo($settings)
 $saved=[TSqlFormatter.Configuration.QuickSqlSettings]::Parse($settings.Serialize())
 $effective=$saved.Available([TSqlFormatter.Core.Snippets.SnippetStore]::BuiltIn)
 $catalogKeys=[TSqlFormatter.Core.Snippets.SnippetShortcuts]::new($effective,$saved.IgnoreCase)
 $entry=[TSqlFormatter.Core.Snippets.QuickSql]::Plan('stageNine',9,$ct,$catalogKeys)
 Test-Scalar $entry.SnippetBody 10 'settings template returned the expected sum'
 Test-Value ([TSqlFormatter.Core.Snippets.QuickSql]::Plan('stagenine',9,$ct,$catalogKeys)) $null 'case-sensitive expansion'
 $restored=Get-Join $mappedSql $saved.JoinRules $saved.JoinByName
 Test-Value (Read-Join $mappedSql ($restored.Items[0].Condition+' ORDER BY s.SaleId')) '10/North,20/East' 'round trip configured JOIN'
 $execTemplate=Get-CommandEdit 'EXEC qs.Calculate' $saved.CommandTypes $saved.DeclareInputs
 Test-Value ($execTemplate.Text.Contains('/*')) $false 'profile disables type comments'
 Test-Scalar $execTemplate.Text 4 'run procedure with reloaded settings'
 $svc.CacheMinutes=$saved.CacheMinutes
 $firstRead=Get-Snapshot
 Test-Value ([object]::ReferenceEquals((Get-Snapshot),$firstRead)) $false 'zero lifetime bypasses the catalog cache'
 $svc.CacheMinutes=4
 $nextRead=Get-Snapshot
 Test-Value ([object]::ReferenceEquals((Get-Snapshot),$nextRead)) $true 'cache reuse after re-enabling'
 $settings.Templates[0].Enabled=$false
 $inactive=[TSqlFormatter.Core.Snippets.SnippetShortcuts]::new($settings.Available([TSqlFormatter.Core.Snippets.SnippetStore]::BuiltIn),$settings.IgnoreCase)
 Test-Value ([TSqlFormatter.Core.Snippets.QuickSql]::Plan('stageNine',9,$ct,$inactive)) $null 'disabled snippet has no expansion'
 $svc.Enabled=$false
 try { [void](Get-Snapshot);throw 'access still enabled' }catch {if($_.Exception.GetBaseException() -isnot [OperationCanceledException]){throw}}
 $svc.Enabled=$true
 Test-Value ([object]::ReferenceEquals((Get-Snapshot),$b)) $false 'disable evicts cache'
 $old=Get-Snapshot
 Invoke-Fixture "WAITFOR DELAY '00:00:00.030'"
 Invoke-Fixture 'ALTER VIEW qs.VisibleOrders AS SELECT Id, TenantId, [Order] AS [Value] FROM qs.Orders;'
 Test-Expansion 'SELECT *| FROM qs.VisibleOrders v' 'v.Id, v.TenantId, v.Value'
 Test-Value ([object]::ReferenceEquals((Get-Snapshot),$old)) $false 'changed view invalidates snapshot'
 # Stage 10. Run last: earlier checks use exact counts in the smaller fixture.
 if ($LargeCatalog) {
  $baseline=Get-Snapshot
  $fields=(1..22 | ForEach-Object { 'Metric{0:D2} int NULL' -f $_ }) -join ','
  foreach ($index in 1..32) {
   $schemaName='bench{0:D2}' -f $index
   Invoke-Fixture "CREATE SCHEMA $schemaName;"
   $ddl=foreach ($number in 1..32) {
    $table='Fact{0:D2}' -f $number
    "CREATE TABLE $schemaName.$table (Id int PRIMARY KEY, RefId int NOT NULL REFERENCES $schemaName.LookupItem(Id), $fields);"
   }
   Invoke-Fixture ("CREATE TABLE $schemaName.LookupItem (Id int PRIMARY KEY, Caption varchar(10));" +
     "INSERT $schemaName.LookupItem VALUES (1,'site$index');" + ($ddl -join "`n") +
     "INSERT $schemaName.Fact32(Id,RefId) VALUES ($index,1);")
  }
  $names=1..256 | ForEach-Object { 'Field{0:D3}' -f $_ }
  $columns=($names | ForEach-Object { "$_ int NULL" }) -join ','
  Invoke-Fixture "CREATE TABLE bench32.WideRow ($columns); INSERT bench32.WideRow (Field256) VALUES (812);"
  $watch=[Diagnostics.Stopwatch]::StartNew()
  $large=Get-Snapshot $true
  $initial=$watch.ElapsedMilliseconds
  Test-Value ($large.Objects.Count-$baseline.Objects.Count) 1057 'large catalog table count'
  Test-Value ($large.Columns.Count-$baseline.Columns.Count) 24896 'large catalog column count'
  Test-Value ($large.ForeignKeys.Count-$baseline.ForeignKeys.Count) 1024 'large catalog FK count'
  $watch.Restart()
  $query='SELECT f.Id, d.Caption FROM bench32.Fact32 f JOIN bench32.LookupItem d'
  $ambiguous=Get-Join $query
  Test-Value $ambiguous.Items.Count 2 'two candidates with the same Id column'
  Test-Value $ambiguous.Automatic $null 'large catalog ambiguity needs confirmation'
  $join=Get-Join $query '' $false
  Test-Value $join.Automatic ' ON d.Id = f.RefId' 'large catalog schema-qualified FK'
  Test-Value (Read-Join $query $join.Automatic) '32/site32' 'large catalog last schema'
  Test-Value (Read-Join ($query.Replace('bench32','bench01')) $join.Automatic) '1/site1' 'same table names in another schema'
  $expected=($names | ForEach-Object { "w.$_" }) -join ', '
  Test-Expansion 'SELECT w.*| FROM bench32.WideRow w' $expected
  Test-Scalar "SELECT Field256 FROM (SELECT $expected FROM bench32.WideRow w) x" 812 'wide projection result'
  $edit=Get-CommandEdit 'INSERT INTO bench32.Fact32'
  Test-Value $edit.Parameters.Count 24 'all writable inputs in large catalog'
  Test-Value ([object]::ReferenceEquals((Get-Snapshot),$large)) $true 'large catalog cache hit'
  $warm=$watch.ElapsedMilliseconds
  Invoke-Fixture 'ALTER TABLE bench32.WideRow ADD TailValue int NULL;'
  Test-Expansion 'SELECT w.*| FROM bench32.WideRow w' ($expected+', w.TailValue')
  $fresh=Get-Snapshot
  Test-Value ($fresh.Columns.Count-$large.Columns.Count) 1 'large catalog refreshed after DDL'
  Test-Value ([object]::ReferenceEquals((Get-Snapshot),$fresh)) $true 'updated large catalog cached'
  "TIMING initial catalog ${initial}ms; cached operations ${warm}ms"
 }
}finally{
 $con.Dispose()
 try {
  if($created) { Invoke-DDL $admin "DROP DATABASE [$catalog];" }
 }finally{$admin.Dispose()}
}
