#requires -Version 7.3
# Keep the release independent of this test. Each negative control starts
# with the development profile and disables just the option under test.
[CmdletBinding()]
param(
    [string] $Cli,
    [string] $VsExtension
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = Split-Path $PSScriptRoot
$fixtures = "$PSScriptRoot/TSqlFormatter.Core.Tests"
$source = "$repo/artifacts/profile-a-profile/$([guid]::NewGuid().ToString('N'))"
$profile = Get-Content "$repo/local/profiles/source/ProfileA.json" -Raw
$rules = [ordered]@{
    canonicalTypes = 'CV0788,CV0788,DE0402'
    collapseEmptyBatches = 'RD0228'
    explicitAliases = 'CV0278,CV0278'
    explicitSortDirections = 'AM0154'
    explicitTableHints = 'DE0273'
    explicitTransactions = 'CV0224'
    expressionAliases = 'CV0278'
    keywordSpelling = 'CV0290'
    omitDeclarationAs = 'CV0783'
    omitParameterParentheses = 'CV0285'
    parenthesizeTop = 'DE0407'
    simplifyGrouping = 'RD0247'
    standardComparisons = 'CV0209,CV0209,CV0209'
    twoWordJoins = 'CV0208,CV0208'
    flattenElseIf = 'RD0716'
    separateThrow = 'FA0256'
    wrapIfBranches = 'FM0137,FM0137'
    wrapModuleBodies = 'FM0120'
    wrapWhileBodies = 'FM0150'
    normalizeCommentWhitespace = 'FM0239'
}

function Write-ControlProfile([string] $Name, [hashtable] $Overrides) {
    $settings = $profile | ConvertFrom-Json -AsHashtable
    foreach ($key in $Overrides.Keys) {
        if ($settings.rules[$key] -isnot [bool] -or !$settings.rules[$key]) { throw "Expected $key enabled in ProfileA" }
        $settings.rules[$key] = $Overrides[$key]
    }
    $dir = [IO.Directory]::CreateDirectory("$source/$Name").FullName
    $settings | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath "$dir/.tsqlformatter.json"
}

$expected = @{}
$golden = @{}
Write-ControlProfile 'full' @{}
foreach ($name in $rules.Keys) {
    $key = if ($name -eq 'normalizeCommentWhitespace') { "layout.$name" } else { "syntax.$name" }
    Write-ControlProfile $name @{ $key = $false }
    $file = "dbo.$name.sql"
    if ($name -eq 'normalizeCommentWhitespace') {
        $file = 'dbo.discount.sql'
        $original = [IO.File]::ReadAllText("$fixtures/ProfileALayout/$file")
        $sql = $original.Replace('-- sign', '--sign')
        if ($original -ceq $sql) { throw 'Missing comment fixture' }
        [IO.File]::WriteAllText("$source/full/$file", $sql, [Text.UTF8Encoding]::new($true))
    } else {
        $suite = if (Test-Path "$fixtures/ProfileASyntax/input/$file") { 'ProfileASyntax' } else { 'ProfileABlocks' }
        Copy-Item -LiteralPath "$fixtures/$suite/input/$file" -Destination "$source/full/$file"
        $golden["full/$file"] = "$fixtures/$suite/expected/$file"
    }
    Copy-Item -LiteralPath "$source/full/$file" -Destination "$source/$name/$file"
    $expected["$name/$file"] = $rules[$name]
}
foreach ($mode in '00', '01', '10', '11') {
    Write-ControlProfile "comments-$mode" @{
        'layout.alignListComments' = $mode[0] -eq '1'
        'layout.alignCommentGroups' = $mode[1] -eq '1'
    }
    if ($mode[1] -eq '0') {
        $expected["comments-$mode/dbo.report_items.sql"] = 'FM0243,FM0244'
        $expected["comments-$mode/dbo.task_flags.sql"] = 'FM0246'
    }
    foreach ($file in 'dbo.discount.sql', 'dbo.report_items.sql', 'dbo.task_flags.sql') {
        Copy-Item -LiteralPath "$fixtures/ProfileALayout/$file" -Destination "$source/comments-$mode/$file"
    }
}

$options = @()
if ($Cli) { $options += @('-Cli', $Cli) }
if ($VsExtension) { $options += @('-VsExtension', $VsExtension) }
$count = 2 * $rules.Count + 12
$output = & pwsh -NoProfile -File "$repo/scripts/Verify-ProfileALint.ps1" -Source $source -ExpectedFiles $count @options
$code = $LASTEXITCODE
$output | Write-Host
$directory = ($output | Where-Object { $_ -like 'ProfileA report: *' }) -replace '^ProfileA report: ', ''
if (!$directory -or $code -notin 0,1) { throw 'Profile comparison did not complete.' }
$summary = Get-Content "$directory/summary.json" -Raw | ConvertFrom-Json
if (!$summary.complete -or $summary.after.error) { throw 'Incomplete or invalid SQL in the controls.' }
$results = Get-Content "$directory/files.json" -Raw | ConvertFrom-Json
if ($results.Count -ne $count) { throw 'Missing results' }
foreach ($row in $results) {
    $name = $row.file
    if ($golden.ContainsKey($name) -and
        (Get-FileHash -LiteralPath "$directory/after/$name").Hash -ne (Get-FileHash -LiteralPath $golden[$name]).Hash) {
        throw "Unexpected formatted bytes in $name"
    }
    $warnings = @($row.issues | Where-Object { $_.after -and $_.after.level -eq 'warning' } |
        ForEach-Object { $_.after.id } | Sort-Object)
    if ($expected.ContainsKey($name)) {
        if (($warnings -join ',') -ne $expected[$name]) {
            throw "Unexpected control result for $name. Expected $($expected[$name]), got $warnings."
        }
        $expected.Remove($name)
    } elseif ($warnings.Count) {
        throw "Unexpected warning in $name ($warnings)"
    }
}
if ($expected.Count) { throw "Missing negative controls: $($expected.Keys)" }
Write-Host 'ProfileA profile verified. The combined report includes intentional warnings from disabled settings.'
