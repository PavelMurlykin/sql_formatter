#requires -Version 7.3
# Reproduce the original findings by default. Check the target after layout fixes with -RequireNoGrowth.
param(
    [string] $VsExtension,
    [string] $Cli,
    [string] $Profile,
    [switch] $RequireNoGrowth
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = Split-Path $PSScriptRoot
$source = "$PSScriptRoot/TSqlFormatter.Core.Tests/ProfileALayout"
$initial = @{
    'archived'     = @{ FM0229 = 2; FM0232 = 2 }
    'discount'     = @{ FM0230 = 1 }
    'make_note'    = @{ FM0253 = 1 }
    'measure'      = @{ FM0218 = 1 }
    'merge_stamp'  = @{ FM0255 = 1 }
    'queue_view'   = @{ FM0219 = 1 }
    'report_items' = @{ FM0243 = 1; FM0244 = 1 }
    'search_items' = @{ RD0235 = 1 }
    'submit_task'  = @{ FM0210 = 1; FM0270 = 1 }
    'task_flags'   = @{ FM0246 = 1 }
}
$options = @()
if ($VsExtension) { $options += @('-VsExtension', $VsExtension) }
if ($Cli) { $options += @('-Cli', $Cli) }
if ($Profile) { $options += @('-Profile', $Profile) }
$output = & pwsh -NoProfile -File "$repo/scripts/Verify-ProfileALint.ps1" -Source $source -ExpectedFiles $initial.Count @options
$code = $LASTEXITCODE
$output | Write-Host
$summary = $output[-1] | ConvertFrom-Json
if (!$summary.complete -or $code -notin 0,1 -or $summary.after.error) { throw 'Fixture run failed.' }
$directory = ($output | Where-Object { $_ -like 'ProfileA report: *' }) -replace '^ProfileA report: ', ''
$rows = @(Import-Csv -LiteralPath "$directory/growth.csv" | Where-Object level -ne hint)
if (!$RequireNoGrowth) {
    $expected = foreach ($name in $initial.Keys) {
        foreach ($id in $initial[$name].Keys) { "dbo.$name.sql/$id/$($initial[$name][$id])" }
    }
    $actual = @($rows | ForEach-Object { "$($_.file)/$($_.id)/$($_.increase)" })
    if ((Compare-Object $expected $actual) -or $summary.newlyFailing -ne 4 -or
        $summary.growthFiles -ne 10 -or $summary.growth.warning -ne 15 -or $code -ne 1 -or $summary.passed) {
        throw 'Expected the original 13 layout regressions, with the absolute gate still failing.'
    }
} elseif ($rows.Count -or $summary.newlyFailing -or $summary.growthFiles) {
    throw 'The formatter still increases lint findings on the layout fixtures.'
}
Write-Host 'Layout comparison verified. The absolute lint result is in summary.json.'
