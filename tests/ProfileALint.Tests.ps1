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
[void][Reflection.Assembly]::LoadFrom("$repo/src/TSqlFormatter.Cli/bin/Release/net10.0/Microsoft.SqlServer.TransactSql.ScriptDom.dll")
function New-Finding([int] $Line) {
    [pscustomobject]@{ id = 'FM0471'; level = 'hint'; line = $Line; column = 1 }
}
$before = @((New-Finding 1), (New-Finding 1))
$after = @((New-Finding 2), (New-Finding 3))
[IO.File]::WriteAllText($file, "select [x], y")
Set-SqlAnchors $file $before
[IO.File]::WriteAllLines($file, @('', 'SELECT x,', 'y;'))
Set-SqlAnchors $file $after
$diff = Compare-SqlDiagnostics $before $after
if (($diff.status -join ',') -ne 'moved,added,removed') { throw 'Incorrect matching or duplicate accounting.' }

function Test-ProfileARun([string] $Sql, [int] $Code, [string] $Failure = '', [int] $Count = 1, [string] $Adapter = $VsExtension) {
    [IO.File]::WriteAllLines($file, @($Sql, 'GO'), [Text.UTF8Encoding]::new($true))
    $original = (Get-FileHash $file).Hash
    $options = if ($Adapter) { @('-VsExtension', $Adapter) }
    $output = & pwsh -NoProfile -File "$repo/scripts/Verify-ProfileALint.ps1" -Source $work -ExpectedFiles $Count @options 2>&1
    $exitCode = $LASTEXITCODE
    $summary = $output[-1] | ConvertFrom-Json
    if ($exitCode -ne $Code -or $summary.complete -ne ($Code -ne 2) -or $summary.passed -ne ($Code -eq 0) -or
        ($Failure -and $summary.failure -notmatch $Failure) -or (Get-FileHash $file).Hash -ne $original) {
        throw "Unexpected audit result for $Sql ($exitCode) $output"
    }
}

Test-ProfileARun 'CREATE SCHEMA demo AUTHORIZATION dbo;' 0
Test-ProfileARun 'CREATE SCHEMA demo;' 1
Test-ProfileARun 'SELECT FROM' 2 'Parsing'
Test-ProfileARun 'CREATE TRIGGER dbo.test ON dbo.sample AFTER INSERT AS EXTERNAL NAME [Lib].[Type].[Callback];' 2 'Failed checking rule'
Test-ProfileARun 'SELECT 1;' 2 'Unexpected number' -Count 2
Test-ProfileARun 'SELECT 1;' 2 'missing-adapter' -Adapter "$work/missing-adapter"
Write-Host 'ProfileA comparison and six integration checks passed.'
