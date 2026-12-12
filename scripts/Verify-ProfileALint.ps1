#requires -Version 7.3
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Source,
    [string] $Profile = "$PSScriptRoot/../examples/profiles/ProfileA.json",
    [string] $Cli = "$PSScriptRoot/../src/TSqlFormatter.Cli/bin/Release/net10.0/TSqlFormatter.Cli.dll",
    [string] $VsExtension,
    [string] $EditorConfig,
    [ValidateRange(1, [int]::MaxValue)][int] $ExpectedFiles
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. "$PSScriptRoot/ProfileALint/ExternalAnalyzer.ps1"
. "$PSScriptRoot/ProfileALint/Compare.ps1"

function Get-FileIdentity([string] $Path) {
    $file = Get-Item -LiteralPath $Path
    $identity = [ordered]@{ path = $file.FullName; sha256 = (Get-FileHash -LiteralPath $file.FullName).Hash }
    if ($file.Extension -eq '.dll') { $identity.version = $file.VersionInfo.ProductVersion }
    return $identity
}

function Copy-ProfileASnapshot {
    $inputs = @{}
    if (Test-Path -LiteralPath (Join-Path $Source '.git')) {
        $manifest.sourceCommit = git -C $Source rev-parse HEAD
        if ($LASTEXITCODE) { throw 'Cannot determine local source commit.' }
        $names = git -C $Source -c core.quotepath=false ls-files --cached --others --exclude-standard
        if ($LASTEXITCODE) { throw 'Cannot enumerate source files.' }
    } else {
        $names = Get-ChildItem -LiteralPath $Source -Recurse -File -Force |
            ForEach-Object { [IO.Path]::GetRelativePath($Source, $_.FullName) }
    }
    foreach ($name in $names) {
        if ([IO.Path]::GetExtension($name) -eq '.sql' -or
            [IO.Path]::GetFileName($name) -in '.editorconfig', '.tsqlformatter.json') {
            $inputs[$name.Replace('\', '/')] = Join-Path $Source $name
        }
    }
    $sql = @($inputs.Keys | Where-Object { $_ -like '*.sql' } | Sort-Object)
    if (!$sql.Count -or ($ExpectedFiles -and $sql.Count -ne $ExpectedFiles)) {
        throw "Unexpected number of SQL files: $($sql.Count) (expected $ExpectedFiles)"
    }
    $defaults = @{ '.tsqlformatter.json' = $Profile; '.editorconfig' = $EditorConfig }
    foreach ($key in $defaults.Keys) {
        if (!$defaults[$key]) { continue }
        if ($inputs[$key] -and (Get-FileHash -LiteralPath $inputs[$key]).Hash -ne
            (Get-FileHash -LiteralPath $defaults[$key]).Hash) { throw "Conflicting $key in source root." }
        $inputs[$key] = $defaults[$key]
    }
    # Isolate both copies from the formatter repository's own .editorconfig.
    Set-Content -LiteralPath "$run/.editorconfig" -Value 'root = true'
    foreach ($name in ($inputs.Keys | Sort-Object)) {
        $inputFile = Get-Item -LiteralPath $inputs[$name] -Force
        if ($inputFile.LinkType) { throw "Refusing linked input $name" }
        foreach ($root in $beforeRoot, $afterRoot) {
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName("$root/$name"))
        }
        [IO.File]::Copy($inputFile.FullName, "$beforeRoot/$name")
        [IO.File]::Copy("$beforeRoot/$name", "$afterRoot/$name")
        $manifest.inputs[$name] = (Get-FileHash -LiteralPath "$beforeRoot/$name").Hash
    }
    return $sql
}

function Get-ProfileAComparison([string[]] $Paths, $Before, $After) {
    foreach ($path in $Paths) {
        Set-SqlAnchors "$beforeRoot/$path" $Before[$path]
        Set-SqlAnchors "$afterRoot/$path" $After[$path]
        $issues = @(Compare-SqlDiagnostics $Before[$path] $After[$path])
        $hash = (Get-FileHash -LiteralPath "$afterRoot/$path").Hash
        [pscustomobject]@{
            file = $path
            sha256 = $hash
            changed = $hash -ne $manifest.inputs[$path]
            before = Get-LevelCounts $Before[$path]
            after = Get-LevelCounts $After[$path]
            added = Get-LevelCounts @($issues.Where({ $_.status -eq 'added' }) | ForEach-Object { $_.after })
            removed = Get-LevelCounts @($issues.Where({ $_.status -eq 'removed' }) | ForEach-Object { $_.before })
            issues = $issues
        }
    }
}

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$run = [IO.Path]::GetFullPath("$PSScriptRoot/../artifacts/profile-a-lint/$stamp-$([guid]::NewGuid().ToString('N').Substring(0,8))")
$beforeRoot = "$run/before"
$afterRoot = "$run/after"
[void][IO.Directory]::CreateDirectory($run)
Write-Host "ProfileA report: $run"
$manifest = [ordered]@{ tools = [ordered]@{}; inputs = [ordered]@{}; powershell = $PSVersionTable.PSVersion.ToString() }
$report = [ordered]@{ complete = $false; passed = $false }
$code = 2
try {
    $Source = (Resolve-Path -LiteralPath $Source).Path
    $manifest.source = $Source
    $manifest.tools.profile = Get-FileIdentity $Profile
    $manifest.tools.cli = Get-FileIdentity $Cli
    $cliDir = Split-Path $manifest.tools.cli.path
    foreach ($name in 'TSqlFormatter.Core', 'TSqlFormatter.Configuration', 'Microsoft.SqlServer.TransactSql.ScriptDom') {
        $manifest.tools[$name] = Get-FileIdentity "$cliDir/$name.dll"
    }
    $plugin = Import-ExternalAnalyzerExtension $VsExtension
    $paths = @(Copy-ProfileASnapshot)
    $report.files = $paths.Count
    Write-Host "Checking $($paths.Count) original files in both orders"
    $before = Get-VerifiedDiagnostics $plugin $beforeRoot $paths
    Write-Host 'Formatting the snapshot and checking idempotence'
    foreach ($mode in '--write', '--check') {
        $log = "formatter-$($mode.TrimStart('-')).log"
        & dotnet $manifest.tools.cli.path $afterRoot $mode *> "$run/$log"
        if ($LASTEXITCODE) { throw "Formatter $mode failed ($LASTEXITCODE). See $log" }
    }
    Write-Host 'Checking formatted files in both orders'
    $after = Get-VerifiedDiagnostics $plugin $afterRoot $paths
    $results = @(Get-ProfileAComparison $paths $before $after)
    ConvertTo-Json -InputObject $results -Depth 10 | Set-Content -LiteralPath "$run/files.json"
    Get-RuleSummary $results $plugin.levels | Export-Csv -LiteralPath "$run/rules.csv"
    $report.changed = $results.Where({ $_.changed }).Count
    foreach ($group in 'before', 'after', 'added', 'removed') {
        $counts = Get-LevelCounts @()
        foreach ($result in $results) {
            foreach ($level in 'error', 'warning', 'hint') { $counts[$level] += $result.$group[$level] }
        }
        $report[$group] = $counts
    }
    $report.complete = $true
    $report.passed = !$report.after.error -and !$report.after.warning
    $code = if ($report.passed) { 0 } else { 1 }
} catch {
    $report.failure = $_.Exception.Message
    [Console]::Error.WriteLine("Incomplete: $_ $($_.ScriptStackTrace)")
} finally {
    $manifest | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath "$run/manifest.json"
    $report | ConvertTo-Json | Set-Content -LiteralPath "$run/summary.json"
    Write-Host ($report | ConvertTo-Json -Compress)
}
exit $code
