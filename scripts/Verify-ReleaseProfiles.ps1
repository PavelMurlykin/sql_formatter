param(
    [string]$ReleaseDirectory = (Join-Path $PSScriptRoot '..\release'),
    [string]$ProfileDirectory = (Join-Path $PSScriptRoot '..\local\profiles\source'),
    [switch]$SkipBuild,
    [string]$Cli
)

$ErrorActionPreference = 'Stop'
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$singleLine = Join-Path $repository 'tests/TSqlFormatter.Core.Tests/SingleLine'
$release = [IO.Path]::GetFullPath($ReleaseDirectory)
$profileRoot = [IO.Path]::GetFullPath($ProfileDirectory)
$profiles = @('ProfileA', 'ProfileB', 'ProfileC')
foreach ($name in $profiles) {
    if (-not (Test-Path -LiteralPath (Join-Path $profileRoot "$name.json") -PathType Leaf)) {
        throw "Local reference profile unavailable: $name. See examples/profiles/README.md."
    }
}
$project = Join-Path $repository 'tests\TSqlFormatter.ReleaseSmoke\TSqlFormatter.ReleaseSmoke.csproj'
if (-not $SkipBuild) {
    foreach ($platform in @('AnyCPU', 'x86')) {
        & dotnet build $project -c Release "-p:Platform=$platform" --no-restore
        if ($LASTEXITCODE -ne 0) { throw "Profile smoke build failed: $platform" }
    }
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
if ($Cli) { $Cli = (Get-Item -LiteralPath $Cli).FullName }
$baseline = @{}
$queryResultBaseline = @{}
$results = @()
foreach ($hostName in @('VS2022', 'VS2026', 'SSMS20', 'SSMS22')) {
    $work = Join-Path $repository ('artifacts\release-profile-smoke\' + $hostName + '-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $work -Force | Out-Null
    [IO.Compression.ZipFile]::ExtractToDirectory((Join-Path $release "TSqlFormatter.$hostName.vsix"), $work)
    $harnessDirectory = if ($hostName -eq 'SSMS20') { 'bin\x86\Release\net472' } else { 'bin\Release\net472' }
    $harness = Join-Path (Split-Path $project) $harnessDirectory
    foreach ($file in @('TSqlFormatter.ReleaseSmoke.exe', 'TSqlFormatter.ReleaseSmoke.exe.config')) {
        Copy-Item -LiteralPath (Join-Path $harness $file) -Destination $work
    }
    $output = Join-Path $work 'output'
    $hostScriptDom = switch ($hostName) {
        'SSMS20' { Join-Path ${env:ProgramFiles(x86)} 'Microsoft SQL Server Management Studio 20\Common7\IDE\Extensions\Application\Microsoft.SqlServer.TransactSql.ScriptDom.dll' }
        'SSMS22' { Join-Path $env:ProgramFiles 'Microsoft SQL Server Management Studio 22\Release\Common7\IDE\Extensions\Application\Microsoft.SqlServer.TransactSql.ScriptDom.dll' }
        default { '' }
    }
    $log = & (Join-Path $work 'TSqlFormatter.ReleaseSmoke.exe') $profileRoot $output $singleLine $hostScriptDom 2>&1
    $exitCode = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $work 'verification.log') -Encoding UTF8
    $log | Write-Output
    if ($exitCode -ne 0) { throw "$hostName bundled profile verification failed. See $work" }
    if ($Cli) {
        # Isolate the CLI fixtures from repository settings. Use the same
        # complete-file request and UTF-8 BOM as the .NET Framework harness.
        Set-Content -LiteralPath "$output/input/.editorconfig" -Value 'root = true'
        foreach ($name in $profiles) {
            Copy-Item -LiteralPath "$profileRoot/$name.json" -Destination "$output/input/$name/.tsqlformatter.json"
        }
        & dotnet $Cli "$output/input" --write *> "$work/cli.log"
        if ($LASTEXITCODE) { throw "$hostName CLI formatting failed. See $work/cli.log" }
        $expectedFiles = @(Get-ChildItem -LiteralPath "$output/files" -Recurse -Filter '*.sql' -File)
        if (!$expectedFiles.Count -or $expectedFiles.Count -ne @(Get-ChildItem -LiteralPath $output -Filter '*.sql' -File).Count) {
            throw "$hostName incomplete file cases."
        }
        foreach ($expected in $expectedFiles) {
            $actual = Join-Path "$output/input/$($expected.Directory.Name)" $expected.Name
            if ((Get-FileHash -LiteralPath $expected.FullName).Hash -ne (Get-FileHash -LiteralPath $actual).Hash) {
                throw "$hostName and CLI differ for $($expected.Directory.Name)/$($expected.Name). See $work"
            }
        }
    }
    foreach ($file in Get-ChildItem -LiteralPath $output -Filter '*.sql') {
        $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
        if ($hostName -eq 'VS2022') { $baseline[$file.Name] = $hash }
        elseif ($baseline[$file.Name] -ne $hash) { throw "$hostName differs from VS2022: $($file.Name)" }
    }
    $queryFiles = @(Get-ChildItem -LiteralPath (Join-Path $output 'query-results') -Filter '*.sql' -File)
    if ($queryFiles.Count -ne 9) { throw "$hostName must produce 9 query-result/profile cases." }
    foreach ($file in $queryFiles) {
        $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
        if ($hostName -eq 'VS2022') { $queryResultBaseline[$file.Name] = $hash }
        elseif ($queryResultBaseline[$file.Name] -ne $hash) { throw "$hostName query-result SQL differs from VS2022: $($file.Name)" }
    }
    $results += [ordered]@{
        host = $hostName
        file = "TSqlFormatter.$hostName.vsix"
        sha256 = (Get-FileHash -LiteralPath (Join-Path $release "TSqlFormatter.$hostName.vsix") -Algorithm SHA256).Hash.ToLowerInvariant()
        cases = @(Get-ChildItem -LiteralPath $output -Filter '*.sql').Count
        architecture = if ($hostName -eq 'SSMS20') { 'x86' } else { 'x64' }
        result = 'passed'
        identicalOutput = $true
        cliFileCases = if ($Cli) { $expectedFiles.Count } else { 0 }
        editorFeatures = 'passed: analysis settings/project overrides; unsaved close buffer; metadata; age/count retention; disabled history'
        profileAFormatting = 'passed: individual comment rules and combined disabled controls; explicit protected REPLACE preview; retained directives; nested width limit'
        environmentSafety = 'passed: DEV/TEST/INT/PREPROD/PROD order and persistence; AND/PROD precedence/UNKNOWN/offline rules; legacy migration; independent DROP/TRUNCATE/unfiltered writes; positions; false positives; parse rejection'
        queryResults = [ordered]@{
            result = 'passed'
            profileCases = $queryFiles.Count
            identicalOutput = $true
            features = 'quoted TSV; limits/rejections; numeric/text IN; INSERT headers/escaping/ISO dates/NULL; 1001-row batching; exact statistics/overflow'
        }
    }
}
$report = [ordered]@{
    date = (Get-Date).ToString('yyyy-MM-dd')
    scope = 'Extracted-installer libraries: analysis/history, environment/safety and TSV/IN/INSERT/statistics; profile reimport, editor/store round trip, ProfileA comment rules and protected REPLACE preview, formatting including 12 ProfileA single-line fixtures, permitted casing/syntax edits, idempotence, identical outputs. Separate from installed-IDE UI validation.'
    profiles = @($profiles | ForEach-Object { [ordered]@{ file = "$_.json"; sha256 = (Get-FileHash -LiteralPath (Join-Path $profileRoot "$_.json") -Algorithm SHA256).Hash.ToLowerInvariant() } })
    packages = $results
}
$report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $release 'profile-verification.json') -Encoding UTF8
Write-Output "All four installer libraries produced identical output for all $($baseline.Count) profile/SQL combinations."
Write-Output "Stage 11 output also matches for all $($queryResultBaseline.Count) query-result/profile combinations across four installers."
