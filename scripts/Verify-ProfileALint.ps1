#requires -Version 7.3
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Source,
    [string] $Profile = "$PSScriptRoot/../local/profiles/source/ProfileA.json",
    [string] $Cli = "$PSScriptRoot/../src/TSqlFormatter.Cli/bin/Release/net10.0/TSqlFormatter.Cli.dll",
    [string] $VsExtension,
    [string] $EditorConfig,
    [ValidateRange(1, [int]::MaxValue)][int] $ExpectedFiles,
    [string] $BaselineReport
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$analyzer = Join-Path $PSScriptRoot '../local/integration/Analyzer.ps1'
if (-not (Test-Path -LiteralPath $analyzer -PathType Leaf)) {
    throw 'The local external analyzer integration is unavailable. See examples/profiles/README.md.'
}
. $analyzer
. "$PSScriptRoot/ProfileALint/Compare.ps1"
. "$PSScriptRoot/ProfileALint/Report.ps1"
. "$PSScriptRoot/ProfileALint/Baseline.ps1"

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

function Get-ProfileAComparison([string[]] $Paths, $Before, $After, $Hashes) {
    foreach ($path in $Paths) {
        Set-SqlAnchors "$beforeRoot/$path" $Before[$path]
        Set-SqlAnchors "$afterRoot/$path" $After[$path]
        $Hashes[$path] = (Get-FileHash -LiteralPath "$afterRoot/$path").Hash
        New-ProfileAFileComparison $path $manifest.inputs[$path] $Hashes[$path] $Before[$path] $After[$path]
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
    if ($BaselineReport) { $BaselineReport = (Resolve-Path -LiteralPath $BaselineReport).Path }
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
        if (Select-String -LiteralPath "$run/$log" -Pattern 'TSF\d{4}:' -Quiet) {
            throw "Formatter $mode reported diagnostics. See $log"
        }
    }
    Write-Host 'Checking formatted files in both orders'
    $after = Get-VerifiedDiagnostics $plugin $afterRoot $paths
    Write-Host 'Comparing input and output diagnostics'
    $hashes = @{}
    $results = @(Get-ProfileAComparison $paths $before $after $hashes)
    $totals = Write-ProfileAComparison $run $results $plugin.levels
    foreach ($key in $totals.Keys) { $report[$key] = $totals[$key] }
    if ($BaselineReport) {
        Write-Host 'Comparing formatter versions on identical inputs'
        $baseline = Read-ProfileABaseline $BaselineReport $manifest $paths.Count
        $manifest.baseline = [ordered]@{ path = $BaselineReport; tools = $baseline.tools }
        $results = @(Compare-ProfileABaseline $BaselineReport $paths $after $hashes $plugin.levels)
        $report.versusBaseline = Write-ProfileAComparison "$run/versus-baseline" $results $plugin.levels
        foreach ($level in 'error', 'warning', 'hint') {
            if ($report.versusBaseline.before[$level] -ne $baseline.summary.after.$level) {
                throw "Baseline summary mismatch: $level"
            }
        }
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
    Write-Host ($report | ConvertTo-Json -Depth 8 -Compress)
}
exit $code
