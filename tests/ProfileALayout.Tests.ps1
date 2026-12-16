#requires -Version 7.3
# The current build must not add warnings. Reproduce the control only when
# explicitly testing the original released CLI with -ExpectInitialGrowth.
[CmdletBinding(DefaultParameterSetName = 'Current')]
param(
    [string] $VsExtension,
    [string] $Cli,
    [string] $Profile,
    [Parameter(ParameterSetName = 'Current')][switch] $RequireNoGrowth,
    [Parameter(ParameterSetName = 'Original', Mandatory)][switch] $ExpectInitialGrowth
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
if ($ExpectInitialGrowth) {
    $expected = foreach ($name in $initial.Keys) {
        foreach ($id in $initial[$name].Keys) { "dbo.$name.sql/$id/$($initial[$name][$id])" }
    }
    $actual = @($rows | ForEach-Object { "$($_.file)/$($_.id)/$($_.increase)" })
    if ((Compare-Object $expected $actual) -or $summary.newlyFailing -ne 4 -or
        $summary.growthFiles -ne 10 -or $summary.growth.warning -ne 15 -or $code -ne 1 -or $summary.passed) {
        throw 'Expected the original 13 layout regressions, with the absolute gate still failing.'
    }
} else {
    $targetRules = @($initial.Values | ForEach-Object { $_.Keys })
    $remaining = @(Import-Csv -LiteralPath "$directory/rules.csv" |
        Where-Object { $_.id -in $targetRules -and [int]$_.after -gt 0 })
    if ($remaining.Count) { throw "Unresolved layout rules: $($remaining.id -join ', ')" }
    if ($rows.Count -or $summary.newlyFailing -or $summary.growthFiles) {
        throw 'The formatter still increases lint findings on the layout fixtures.'
    }
}
Write-Host 'Layout comparison verified. The absolute lint result is in summary.json.'
