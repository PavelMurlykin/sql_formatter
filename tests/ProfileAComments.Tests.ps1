#requires -Version 7.3
# The inputs deliberately reproduce eight specific ExternalAnalyzer warnings.
param([string] $VsExtension, [string] $Cli, [string] $Profile)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$source = "$PSScriptRoot/TSqlFormatter.Core.Tests/ProfileAComments"
$verify = "$PSScriptRoot/../scripts/Verify-ProfileALint.ps1"
$options = @()
foreach ($key in $PSBoundParameters.Keys) { $options += @("-$key", $PSBoundParameters[$key]) }
$output = & pwsh -NoProfile -File $verify -Source $source -ExpectedFiles 4 @options
$code = $LASTEXITCODE
$output | Write-Host
$directory = ($output | Where-Object { $_ -like 'ProfileA report: *' }) -replace '^ProfileA report: ', ''
$summary = Get-Content -LiteralPath "$directory/summary.json" -Raw | ConvertFrom-Json
if ($code -notin 0,1 -or !$summary.complete -or $summary.growthFiles -or $summary.newlyFailing) {
    throw 'Incomplete comparison or new issues in a file.'
}

# Anchor by token ordinal, so indentation and line shifts do not change the baseline.
$before = @(
    'dbo.comment_examples.sql warning CV0245 14'
    'dbo.comment_examples.sql warning RD0240 19'
    'dbo.comment_examples.sql warning RD0241 19'
    'dbo.comment_examples.sql warning RD0242 26'
    'dbo.merge_price.sql warning FM0276 45'
    'dbo.mixed_name.sql warning RD0249 17'
    'dbo.mixed_name.sql hint NM0854 18'
    'dbo.protected_text.sql warning FM0255 24'
    'dbo.protected_text.sql warning CV0268 35'
)
$after = @(
    'dbo.comment_examples.sql warning RD0240 17'
    'dbo.comment_examples.sql warning RD0241 17'
    'dbo.comment_examples.sql warning RD0242 24'
    'dbo.mixed_name.sql warning RD0249 17'
    'dbo.mixed_name.sql hint NM0854 18'
    'dbo.protected_text.sql warning FM0255 24'
    'dbo.protected_text.sql warning CV0268 35'
)
$rows = Get-Content -LiteralPath "$directory/files.json" -Raw | ConvertFrom-Json
foreach ($side in 'before','after') {
    $expected = if ($side -eq 'before') { $before } else { $after }
    $actual = foreach ($row in $rows) {
        foreach ($issue in $row.issues) {
            $entry = $issue.$side
            if ($entry) { "$($row.file) $($entry.level) $($entry.id) $($entry.token)" }
        }
    }
    $diff = Compare-Object $expected @($actual) -CaseSensitive
    if ($diff) { throw "Unexpected $side diagnostics. $($diff | Out-String)" }
}
'FM0276 and CV0245 fixed. Six intentional warnings and one contextual hint retained.'
