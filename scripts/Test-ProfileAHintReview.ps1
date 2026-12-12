#requires -Version 7.3
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Report,
    [Parameter(Mandatory)][string] $Review,
    [switch] $Create
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# The file hash also covers context outside the token window, e.g. a declaration
# or a transaction boundary. Keep identical diagnostics as separate occurrences.
function Get-ReviewKey($Row) {
    ConvertTo-Json -Compress -InputObject @(
        $Row.file, $Row.sha256, $Row.rule, $Row.line, $Row.column,
        $Row.token, $Row.message, $Row.occurrence
    )
}

$summary = Get-Content -Raw -LiteralPath "$Report/summary.json" | ConvertFrom-Json
if (!$summary.complete -or !$summary.passed -or $summary.files -lt 1 -or
    $summary.after.error -or $summary.after.warning) {
    throw 'Hint review requires a complete, passing lint report.'
}
$manifest = Get-Content -Raw -LiteralPath "$Report/manifest.json" | ConvertFrom-Json
$files = Get-Content -Raw -LiteralPath "$Report/files.json" | ConvertFrom-Json -NoEnumerate
$root = (Get-Item -LiteralPath "$Report/after").FullName + [IO.Path]::DirectorySeparatorChar
$paths = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$rows = @(foreach ($file in $files) {
    $path = [IO.Path]::GetFullPath($file.file, $root)
    if (!$path.StartsWith($root, [StringComparison]::Ordinal) -or
        (Get-FileHash -LiteralPath $path).Hash -ne $file.sha256) {
        throw "Invalid or changed snapshot at $($file.file)"
    }
    if (!$paths.Add($path) -or $file.after.error -or $file.after.warning) {
        throw "Duplicate file or failing diagnostics in $($file.file)"
    }
    $hints = @($file.issues | Where-Object { $_.after })
    if ($hints.Count -ne $file.after.hint) { throw "Incorrect hint count in $($file.file)" }
    $counts = [Collections.Generic.Dictionary[string,int]]::new([StringComparer]::Ordinal)
    foreach ($issue in $hints) {
        $hint = $issue.after
        if ($hint.level -ne 'hint') { throw "Non-hint diagnostic in $($file.file)" }
        $row = [ordered]@{
            file = $file.file; sha256 = $file.sha256; rule = $hint.id
            line = $hint.line; column = $hint.column; token = $hint.token
            message = $hint.message; occurrence = 0
            decision = ''; reason = ''; task = ''
        }
        $key = Get-ReviewKey $row
        if (!$counts.ContainsKey($key)) { $counts[$key] = 0 }
        $counts[$key]++
        $row.occurrence = $counts[$key]
        $row
    }
})
if ($paths.Count -ne $summary.files -or $rows.Count -ne $summary.after.hint) {
    throw 'File or hint count does not match the lint summary.'
}
$expected = [ordered]@{
    version = 1
    config = $manifest.tools.config.sha256
    linter = $manifest.tools.linter.sha256
    rows = $rows
}
if ($Create) {
    $expected | ConvertTo-Json -Depth 6 | Out-File -LiteralPath $Review -Encoding utf8 -NoClobber
    Write-Output "Created $($rows.Count) unreviewed hints."
    return
}

$actual = Get-Content -Raw -LiteralPath $Review | ConvertFrom-Json
if ($actual.version -ne $expected.version -or $actual.config -cne $expected.config -or
    $actual.linter -cne $expected.linter) {
    throw 'Review format, ExternalAnalyzer configuration or linter changed.'
}
$pending = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($row in $rows) { [void]$pending.Add((Get-ReviewKey $row)) }
$followUp = 0
foreach ($row in $actual.rows) {
    $where = "$($row.file) ($($row.line), $($row.column)) $($row.rule)"
    if (!$pending.Remove((Get-ReviewKey $row))) { throw "Stale or duplicate review at $where" }
    if ($row.decision -isnot [string] -or $row.decision -cnotin 'keep', 'follow-up' -or
        $row.reason -isnot [string] -or
        [string]::IsNullOrWhiteSpace($row.reason)) { throw "Missing decision or reason at $where" }
    if ($row.decision -ceq 'follow-up') {
        if ($row.task -isnot [string] -or [string]::IsNullOrWhiteSpace($row.task)) {
            throw "Missing follow-up task at $where"
        }
        $followUp++
    }
}
if ($pending.Count) { throw "Unreviewed hints: $($pending.Count)" }
[pscustomobject]@{
    files = $paths.Count; hints = $rows.Count; kept = $rows.Count - $followUp; followUp = $followUp
}
