param([string]$RestoreSource = '', [switch]$SkipRestore, [switch]$Headless)

$ErrorActionPreference = 'Stop'
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$release = Join-Path $repository 'release'
$localProfiles = Join-Path $repository 'local/profiles/source'
function Invoke-Dotnet {
    param([string[]]$Arguments)
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($Arguments -join ' ') failed: $LASTEXITCODE" }
}
Push-Location $repository
try {
    New-Item -ItemType Directory -Path $release -Force | Out-Null
    if (-not $SkipRestore) {
        foreach ($project in @('TSqlFormatter.sln', 'tests\TSqlFormatter.ReleaseSmoke\TSqlFormatter.ReleaseSmoke.csproj', 'tests\TSqlFormatter.SettingsUiSmoke\TSqlFormatter.SettingsUiSmoke.csproj')) {
            $arguments = @('restore', $project)
            if ($RestoreSource) { $arguments += @('--source', [IO.Path]::GetFullPath($RestoreSource)) }
            Invoke-Dotnet $arguments
        }
    }
    Invoke-Dotnet @('build', 'TSqlFormatter.sln', '-c', 'Release', '--no-restore', '--disable-build-servers', '-m:1', '-p:UseSharedCompilation=false')
    Invoke-Dotnet @('test', 'TSqlFormatter.sln', '-c', 'Release', '--no-build', '--no-restore', '--disable-build-servers', '-m:1', '--logger', 'trx;LogFilePrefix=release', '--results-directory', 'artifacts\release-tests')
    & (Join-Path $repository 'tests\TSqlFormatter.InstallerSmoke\Verify-SSMS20Backup.ps1')

    $packages = @(
        @{ Host = 'VS2022'; Assembly = 'TSqlFormatter.VisualStudio2022'; Id = 'TSqlFormatter.VisualStudio'; Target = 'Microsoft.VisualStudio.Community'; Range = '[17.14,18.0)'; Architecture = 'amd64' },
        @{ Host = 'VS2026'; Assembly = 'TSqlFormatter.VisualStudio'; Id = 'TSqlFormatter.VisualStudio'; Target = 'Microsoft.VisualStudio.Community'; Range = '[18.0,19.0)'; Architecture = 'amd64' },
        @{ Host = 'SSMS20'; Assembly = 'TSqlFormatter.Ssms20'; Id = 'TSqlFormatter.Ssms20'; Target = 'ssms'; Range = '[1.0,2.0)'; Architecture = '' },
        @{ Host = 'SSMS22'; Assembly = 'TSqlFormatter.Ssms'; Id = 'TSqlFormatter.Ssms'; Target = 'Microsoft.VisualStudio.Ssms'; Range = '[22.0,23.0)'; Architecture = 'amd64' }
    )
    $deliverables = @()
    [xml]$buildProperties = Get-Content -LiteralPath 'Directory.Build.props'
    $version = [string]$buildProperties.Project.PropertyGroup.Version
    foreach ($package in $packages) {
        $path = Join-Path $release ("TSqlFormatter." + $package.Host + '.vsix')
        Copy-Item -LiteralPath ("src\" + $package.Assembly + '\bin\Release\net472\' + $package.Assembly + '.vsix') -Destination $path
        & (Join-Path $PSScriptRoot 'Verify-Vsix.ps1') -VsixPath $path -ExpectedId $package.Id -ExpectedAssembly $package.Assembly -ExpectedTarget $package.Target -ExpectedRange $package.Range -ExpectedArchitecture $package.Architecture
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $archive = [IO.Compression.ZipFile]::OpenRead($path)
        try {
            $reader = [IO.StreamReader]::new($archive.GetEntry('extension.vsixmanifest').Open())
            try { [xml]$manifest = $reader.ReadToEnd() } finally { $reader.Dispose() }
            $extensionVersion = [string]$manifest.PackageManifest.Metadata.Identity.Version
            $title = [string]$manifest.PackageManifest.Metadata.DisplayName
            if ($extensionVersion -ne $version -or !$title -or $title -match '\bpreview\b') {
                throw "Unexpected version or title in $($package.Host) package: $extensionVersion, $title"
            }
        } finally { $archive.Dispose() }
        $deliverables += [ordered]@{ file = [IO.Path]::GetFileName($path); host = $package.Host; version = $version }
    }
    Copy-Item -LiteralPath 'scripts\Install-SSMS20.ps1' -Destination $release
    $deliverables += [ordered]@{ file = 'Install-SSMS20.ps1'; kind = 'SSMS20-installer' }
    & (Join-Path $PSScriptRoot 'Verify-SettingsUi.ps1') -SkipRestore -Headless:$Headless
    if ($LASTEXITCODE -ne 0) { throw 'Settings UI verification failed.' }

    $cliOutput = Join-Path $repository ('artifacts\release-cli-' + [Guid]::NewGuid().ToString('N'))
    Invoke-Dotnet @('pack', 'src\TSqlFormatter.Cli\TSqlFormatter.Cli.csproj', '-c', 'Release', '--no-build', '--no-restore', '-o', $cliOutput)
    $cliPackages = @(Get-ChildItem -LiteralPath $cliOutput -Filter '*.nupkg')
    if ($cliPackages.Count -ne 1) { throw 'Expected exactly one CLI package.' }
    $cliPackage = $cliPackages[0]
    Copy-Item -LiteralPath $cliPackage.FullName -Destination $release
    $deliverables += [ordered]@{ file = $cliPackage.Name; kind = 'CLI'; version = $version }
    $unpacked = Join-Path $cliOutput 'unpacked'
    [IO.Compression.ZipFile]::ExtractToDirectory((Join-Path $release $cliPackage.Name), $unpacked)
    $packagedCli = Join-Path $unpacked 'tools/net10.0/any/TSqlFormatter.Cli.dll'
    $profileFiles = @('ProfileA.json', 'ProfileB.json', 'ProfileC.json')
    $availableProfiles = @($profileFiles | Where-Object { Test-Path -LiteralPath (Join-Path $localProfiles $_) -PathType Leaf })
    if ($availableProfiles.Count -eq $profileFiles.Count) {
        & (Join-Path $PSScriptRoot 'Verify-ReleaseProfiles.ps1') -ReleaseDirectory $release -ProfileDirectory $localProfiles -Cli $packagedCli
        $profileCheck = 'Local reference-profile checks passed.'
    } elseif ($availableProfiles.Count -eq 0) {
        $profileCheck = 'Local reference-profile checks skipped (inputs unavailable).'
        [ordered]@{ date = (Get-Date).ToString('yyyy-MM-dd'); scope = $profileCheck; result = 'skipped'; profiles = @(); packages = @() } |
            ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $release 'profile-verification.json') -Encoding UTF8
        Write-Output $profileCheck
    } else {
        throw 'Incomplete local reference-profile set. See examples/profiles/README.md.'
    }
    $toolDirectory = Join-Path $cliOutput 'tool'
    Invoke-Dotnet @('tool', 'install', 'TSqlFormatter.Tool', '--tool-path', $toolDirectory, '--source', $cliOutput, '--version', $version)
    $text = 'select 1;' | & (Join-Path $toolDirectory 'tsqlformat.exe') -
    if ($LASTEXITCODE -ne 0 -or ($text | Out-String).Trim() -ne 'SELECT 1;') { throw 'Packaged CLI smoke failed.' }
    $analysis = 'SELECT * FROM dbo.ReleaseSmoke;' | & (Join-Path $toolDirectory 'tsqlformat.exe') --analyze -
    if ($LASTEXITCODE -ne 1 -or ($analysis | Out-String) -notmatch 'TSQL001') { throw 'Packaged CLI analysis smoke failed.' }
    foreach ($file in $deliverables) {
        $file.sha256 = (Get-FileHash -LiteralPath (Join-Path $release $file.file) -Algorithm SHA256).Hash.ToLowerInvariant()
    }
    [ordered]@{ schemaVersion = 1; label = 'local-release'; files = $deliverables; note = "Package checks passed. $profileCheck Installed-host checks are recorded separately in VALIDATION.md. No publication." } |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $release 'release-manifest.json') -Encoding UTF8
    Write-Output "Release installers saved to $release; reference profiles are local only."
} finally { Pop-Location }
