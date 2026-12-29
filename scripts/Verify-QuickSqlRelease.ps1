# Windows PowerShell, SQL Server LocalDB. Run against the completed release directory.
param([string]$ReleaseDirectory = (Join-Path $PSScriptRoot '..\release'))

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = Join-Path $PSScriptRoot '..'
$smoke = Join-Path $root 'tests\TSqlFormatter.MetadataSmoke\Verify-LocalDb.ps1'
[xml]$props = Get-Content -Raw -LiteralPath (Join-Path $root 'Directory.Build.props')
$version = [string]$props.Project.PropertyGroup.Version
$manifest = Get-Content -Raw -LiteralPath (Join-Path $ReleaseDirectory 'release-manifest.json') | ConvertFrom-Json
$expected = @('TSqlFormatter.SSMS20.vsix', 'TSqlFormatter.SSMS22.vsix',
    'TSqlFormatter.VS2022.vsix', 'TSqlFormatter.VS2026.vsix',
    'Install-SSMS20.ps1', "TSqlFormatter.Tool.$version.nupkg")
if ($manifest.schemaVersion -ne 1 -or $manifest.files.Count -ne $expected.Count) {
    throw 'Unexpected release manifest format or deliverable count.'
}

# Check the complete set before loading any packaged DLL in a child process.
foreach ($file in $expected) {
    $record = @($manifest.files | Where-Object file -CEQ $file)
    if ($record.Count -ne 1 -or ($file -ne 'Install-SSMS20.ps1' -and $record[0].version -ne $version)) {
        throw "Missing or incompatible manifest entry for $file"
    }
    $path = Join-Path $ReleaseDirectory $file
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $record[0].sha256) {
        throw "Checksum mismatch for $file"
    }
    Write-Output "Verified $file"
}

$dependencies = @('TSqlFormatter.Core.dll', 'TSqlFormatter.Configuration.dll',
    'Microsoft.SqlServer.TransactSql.ScriptDom.dll', 'Newtonsoft.Json.dll')
foreach ($hostName in 'SSMS20', 'SSMS22') {
    $package = Join-Path $ReleaseDirectory "TSqlFormatter.$hostName.vsix"
    $folder = Join-Path $root ("artifacts\quick-sql-" + $hostName + '-' + [Guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($folder)
    $archive = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $package).Path)
    try {
        foreach ($name in $dependencies) {
            $entry = $archive.GetEntry($name)
            if (!$entry) { throw "$package is missing $name" }
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $folder $name))
        }
    } finally { $archive.Dispose() }

    # Separate processes keep the CLR from resolving the second package to the first package's assemblies.
    Write-Output "Checking $hostName $version in SQL Server LocalDB"
    & powershell.exe -NoProfile -File $smoke -AssemblyDirectory $folder -LargeCatalog
    if ($LASTEXITCODE -ne 0) { throw "$hostName LocalDB regression failed." }
}
