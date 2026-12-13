#requires -Version 7.3
[CmdletBinding()]
param(
    [string] $VsExtension,
    [string] $Cli,
    [string] $Profile
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = Split-Path $PSScriptRoot
$work = Join-Path $repo "artifacts/profile-a-lint/controls-$([guid]::NewGuid())"
[void][IO.Directory]::CreateDirectory($work)

# Positive SQL 150 counterparts for the 37 incomplete ExternalAnalyzer inputs.
# Keep the original corpus separate. These checks do not replace failed rules.
function Write-Control([string] $Name, [string] $Sql) {
    $text = ($Sql.Trim() -replace '\r?\n', "`r`n") + "`r`nGO`r`n"
    [IO.File]::WriteAllText("$work/$Name.sql", $text, [Text.UTF8Encoding]::new($true))
}

# The trigger checks need a T-SQL body. Vary events and affected rowsets.
foreach ($index in 1,2,5,7,8,9,10,11,20,21,22,23,31,33) {
    $event = @('INSERT', 'UPDATE', 'DELETE')[$index % 3]
    $rows = if ($event -eq 'DELETE') { 'deleted' } else { 'inserted' }
    $name = "dbo.items_${index}_record_change"
    Write-Control $name @"
CREATE TRIGGER $name ON dbo.items_$index AFTER $event
AS
BEGIN
    IF @@ROWCOUNT = 0
    BEGIN
        RETURN;
    END;
    SET NOCOUNT ON;
    INSERT INTO dbo.audit_log (item_id) SELECT item_id FROM $rows;
END;
"@
}

# A named result variable replaces the external TVF result with no variable.
foreach ($index in 3,4,12,14,18,19,28,29,30) {
    $name = "dbo.list_items_$index"
    Write-Control $name @"
CREATE FUNCTION $name (@item_id INT)
RETURNS @result TABLE (item_id INT NOT NULL PRIMARY KEY CLUSTERED)
AS
BEGIN
    INSERT INTO @result (item_id) SELECT item_id FROM dbo.items_$index WHERE item_id = @item_id;
    RETURN;
END;
"@
}

Write-Control 'audit_data' 'CREATE SCHEMA audit_data AUTHORIZATION dbo;'
Write-Control 'dbo.items' @'
CREATE TABLE dbo.items
(
    item_id INT NOT NULL
    , valid_from DATETIME2(7) GENERATED ALWAYS AS ROW START NOT NULL
    , valid_to DATETIME2(7) GENERATED ALWAYS AS ROW END NOT NULL
    , PERIOD FOR SYSTEM_TIME (valid_from, valid_to)
    , CONSTRAINT PK_dbo_items PRIMARY KEY CLUSTERED (item_id)
)
WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = dbo.items_history));
'@
Write-Control 'dbo.versions' @'
CREATE TABLE dbo.versions
(
    item_id INT NOT NULL
    , version_stamp ROWVERSION NOT NULL
    , CONSTRAINT PK_dbo_versions PRIMARY KEY CLUSTERED (item_id)
);
'@

# Use an index with named key columns instead of an implicit columnstore key.
foreach ($index in 26,27,32) {
    Write-Control "IX_dbo_items_${index}_item_id" @"
CREATE NONCLUSTERED INDEX IX_dbo_items_${index}_item_id
    ON dbo.items_$index (item_id)
    WITH (DATA_COMPRESSION = PAGE)
    ON item_ranges (item_id);
"@
}

# COMPUTE, legacy RAISERROR and named windows are outside the SQL 150 grammar.
Write-Control 'dbo.totals' 'CREATE VIEW dbo.totals AS SELECT region, SUM(amount) AS total FROM dbo.sales GROUP BY region;'
Write-Control 'dbo.raise_error' @'
CREATE PROCEDURE dbo.raise_error @message NVARCHAR(2048)
AS
BEGIN
    SET NOCOUNT ON;
    THROW 50001, @message, 1;
END;
'@
foreach ($index in 24,25,34,35,36,37) {
    $frame = if ($index -ge 36) { ' ROWS BETWEEN 2 PRECEDING AND CURRENT ROW' } else { '' }
    Write-Control "dbo.window_$index" @"
CREATE VIEW dbo.window_$index AS
SELECT item_id
    , SUM(amount) OVER (PARTITION BY order_id ORDER BY item_id$frame) AS running_total
FROM dbo.sales_$index;
"@
}

$options = @()
if ($VsExtension) { $options += @('-VsExtension', $VsExtension) }
if ($Cli) { $options += @('-Cli', $Cli) }
if ($Profile) { $options += @('-Profile', $Profile) }
& pwsh -NoProfile -File "$repo/scripts/Verify-ProfileALint.ps1" -Source $work -ExpectedFiles 37 @options
if ($LASTEXITCODE) { throw 'SQL 150 counterpart checks failed.' }
