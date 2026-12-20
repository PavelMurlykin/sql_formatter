#requires -Version 7.3
param([string] $VsExtension)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = Split-Path $PSScriptRoot
$work = Join-Path $repo "artifacts/profile-a-lint/test-$([guid]::NewGuid())"
[void][IO.Directory]::CreateDirectory($work)
$file = "$work/demo.sql"

# Two equal diagnostics at one position must not consume a third at a different
# position. Changes in whitespace, optional quotes or semicolons are harmless.
. "$repo/scripts/ProfileALint/Compare.ps1"
. "$repo/scripts/ProfileALint/Report.ps1"
[void][Reflection.Assembly]::LoadFrom("$repo/src/TSqlFormatter.Cli/bin/Release/net10.0/Microsoft.SqlServer.TransactSql.ScriptDom.dll")
function New-Finding([int] $Line) {
    [pscustomobject]@{ id = 'FM0471'; level = 'hint'; line = $Line; column = 1; message = 'demo' }
}
$before = @((New-Finding 1), (New-Finding 1))
$after = @((New-Finding 2), (New-Finding 3))
[IO.File]::WriteAllText($file, "select [x], y")
Set-SqlAnchors $file $before
[IO.File]::WriteAllLines($file, @('', 'SELECT x,', 'y;'))
Set-SqlAnchors $file $after
$diff = Compare-SqlDiagnostics $before $after
if (($diff.status -join ',') -ne 'moved,added,removed') { throw 'Incorrect matching or duplicate accounting.' }

# Counts alone cannot identify a changed fragment, message or rule.
$old = @(New-Finding 1)
$current = @(New-Finding 1)
[IO.File]::WriteAllText($file, 'SELECT x;')
Set-SqlAnchors $file $old
[IO.File]::WriteAllText($file, 'SELECT z;')
Set-SqlAnchors $file $current
if (((Compare-SqlDiagnostics $old $current).status -join ',') -ne 'added,removed') {
    throw 'Changed token context went undetected.'
}
$current[0].fragment = $old[0].fragment
$current[0].message = 'other'
$comparison = New-ProfileAFileComparison 'demo.sql' 'x' 'x' $old $current
if ($comparison.added.hint -ne 1 -or $comparison.removed.hint -ne 1 -or
    $comparison.newlyFailing -or $comparison.growth.Count) { throw 'Incorrect message comparison.' }
$current[0].id = 'FM0230'
$current[0].level = $old[0].level = 'warning'
$comparison = New-ProfileAFileComparison 'demo.sql' 'x' 'y' $old $current
if ($comparison.before.warning -ne $comparison.after.warning -or $comparison.newlyFailing -or
    $comparison.growth.Count -ne 1 -or $comparison.growth[0].id -ne 'FM0230' -or
    $comparison.growth[0].increase -ne 1) { throw 'A different rule hid the increase.' }

function Test-ProfileARun([string] $Sql, [int] $Code, [string] $Failure = '', [int] $Count = 1,
    [string] $Adapter = $VsExtension, [string] $Profile, [string] $Baseline, [switch] $PassThru) {
    [IO.File]::WriteAllLines($file, @($Sql, 'GO'), [Text.UTF8Encoding]::new($true))
    $original = (Get-FileHash $file).Hash
    $options = @()
    if ($Adapter) { $options += @('-VsExtension', $Adapter) }
    if ($Profile) { $options += @('-Profile', $Profile) }
    if ($Baseline) { $options += @('-BaselineReport', $Baseline) }
    $output = & pwsh -NoProfile -File "$repo/scripts/Verify-ProfileALint.ps1" -Source $work -ExpectedFiles $Count @options 2>&1
    $exitCode = $LASTEXITCODE
    $summary = $output[-1] | ConvertFrom-Json
    if ($exitCode -ne $Code -or $summary.complete -ne ($Code -ne 2) -or $summary.passed -ne ($Code -eq 0) -or
        ($Failure -and $summary.failure -notmatch $Failure) -or (Get-FileHash $file).Hash -ne $original) {
        throw "Unexpected audit result for $Sql ($exitCode) $output"
    }
    if ($PassThru) {
        $path = ($output | Where-Object { $_ -like 'ProfileA report: *' }) -replace '^ProfileA report: ', ''
        return [pscustomobject]@{ path = $path; result = Get-Content "$path/summary.json" -Raw | ConvertFrom-Json }
    }
}

$sql = 'CREATE SCHEMA demo AUTHORIZATION dbo;'
$clean = Test-ProfileARun $sql 0 -PassThru
Test-ProfileARun 'CREATE SCHEMA demo;' 1
Test-ProfileARun 'SELECT FROM' 2 'Parsing'
Test-ProfileARun 'CREATE TRIGGER dbo.test ON dbo.sample AFTER INSERT AS EXTERNAL NAME [Lib].[Type].[Callback];' 2 'Failed checking rule'
Test-ProfileARun 'SELECT 1;' 2 'Unexpected number' -Count 2
Test-ProfileARun 'SELECT 1;' 2 'missing-adapter' -Adapter "$work/missing-adapter"
# A different root profile is a permitted comparison. Changing even one
# source byte or reusing an incomplete report is not.
$profile = Get-Content "$repo/local/profiles/source/ProfileA.json" -Raw | ConvertFrom-Json
$profile.rules.'textCase.keyword' = 'lower'
$profile | ConvertTo-Json -Depth 20 | Set-Content "$work/lower.json"
$bad = Test-ProfileARun $sql 1 -Profile "$work/lower.json" -Baseline $clean.path -PassThru
$delta = $bad.result.versusBaseline
$regressions = @(Import-Csv "$($bad.path)/versus-baseline/regressions.csv")
$growth = @(Import-Csv "$($bad.path)/versus-baseline/growth.csv" | Where-Object level -eq warning)
if ($delta.changed -ne 1 -or $delta.newlyFailing -ne 1 -or $delta.growthFiles -ne 1 -or
    !$delta.growth.warning -or $regressions.Count -ne $delta.after.warning -or
    ($growth | Measure-Object increase -Sum).Sum -ne $delta.growth.warning) {
    throw 'Missing profile regressions.'
}
$repeat = Test-ProfileARun $sql 1 -Profile "$work/lower.json" -Baseline $bad.path -PassThru
$delta = $repeat.result.versusBaseline
if ($delta.changed -or $delta.newlyFailing -or $delta.growthFiles -or
    $delta.added.warning -or $delta.removed.warning) { throw 'Identical failing output must have zero deltas.' }
$incomplete = Test-ProfileARun "$sql " 2 'Baseline input mismatch' -Baseline $clean.path -PassThru
Test-ProfileARun $sql 2 'Incomplete baseline' -Baseline $incomplete.path
Add-Content -LiteralPath "$($clean.path)/after/demo.sql" -Value '-- tampered'
Test-ProfileARun $sql 2 'Baseline output changed' -Baseline $clean.path
$record = Get-Content "$($bad.path)/manifest.json" -Raw | ConvertFrom-Json
$record.loadedRules = $record.loadedRules[1..($record.loadedRules.Count - 1)]
$record | ConvertTo-Json -Depth 8 | Set-Content "$($bad.path)/manifest.json"
Test-ProfileARun $sql 2 'Baseline rule inventory mismatch' -Baseline $bad.path
Write-Host 'ProfileA comparison and twelve integration checks passed.'
