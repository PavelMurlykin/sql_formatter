# Load the installed VS 2022 adapter in a fresh pwsh process. The formatter CLI
# runs out of process because the two products ship different ScriptDom builds.
function Import-TeamToolsExtension([string] $Directory) {
    if (!$Directory) {
        $adapters = @(Get-ChildItem "$env:LOCALAPPDATA\Microsoft\VisualStudio\17.*\Extensions\*\TeamTools.Linter.VsExtension2022.dll")
        if ($adapters.Count -ne 1) { throw 'Specify -VsExtension with the directory of the VS 2022 TeamTools adapter.' }
        $Directory = $adapters[0].DirectoryName
    }
    foreach ($name in 'Humanizer', 'Microsoft.SqlServer.TransactSql.ScriptDom', 'TeamTools.Common.Linting',
            'TeamTools.TSQL.ExpressionEvaluator', 'Microsoft.VisualStudio.Threading') {
        $assembly = [Reflection.Assembly]::LoadFrom((Join-Path $Directory "$name.dll"))
        $manifest.tools["VS/$name"] = Get-FileIdentity $assembly.Location
    }
    $adapter = [Reflection.Assembly]::LoadFrom((Join-Path $Directory 'TeamTools.Linter.VsExtension2022.dll'))
    $manifest.tools.adapter = Get-FileIdentity $adapter.Location
    $reporterType = $adapter.GetType('TeamTools.VisualStudio.SqlExtension.Linting.LintingCachedReporter', $true)
    $loader = [TeamTools.Common.Linting.AppConfigLoader]::new(
        [TeamTools.Common.Linting.Infrastructure.FileSystemWrapper]::new(),
        [TeamTools.Common.Linting.Infrastructure.AssemblyWrapper]::new())
    $appConfig = Join-Path $Directory 'Resources/DefaultConfig.json'
    $manifest.tools.adapterConfig = Get-FileIdentity $appConfig
    $loader.LoadFromFile($appConfig)
    $plugin = $loader.Plugins['TSQL']
    if (!$plugin) { throw 'The TSQL plugin is disabled or missing.' }
    $library = [Reflection.Assembly]::LoadFrom($plugin.AssemblyPath)
    $manifest.tools.linter = Get-FileIdentity $library.Location
    $manifest.tools.config = Get-FileIdentity $plugin.ConfigPath
    # Freeze options, whitelist and deprecation as well as the rule levels.
    if ($manifest.tools.config.sha256 -ne '2386CFC3F5B1558F3084A33683373043140FE1A8D6648A59145A81CA82754F6D') {
        throw 'Unexpected TeamTools configuration. Review the SQL 150 baseline before updating its fingerprint.'
    }
    $config = Get-Content -LiteralPath $plugin.ConfigPath -Raw | ConvertFrom-Json -AsHashtable
    $excluded = 'FA0451', 'DE0409', 'RD0452', 'PF0874', 'SI0453'
    $levels = @{}
    $expected = foreach ($rule in $config.rules.GetEnumerator()) {
        $id = $rule.Key.Split(':')[0]
        if ($rule.Value -ne 'off' -and $id -notin $excluded) {
            $levels[$id] = $rule.Value
            $rule.Key
        }
    }
    return @{ reporterType = $reporterType; config = $plugin.ConfigPath; expected = $expected; levels = $levels }
}

function Invoke-TeamToolsPass($Plugin, [string] $Root, [string[]] $Paths) {
    $reporter = [Activator]::CreateInstance($Plugin.reporterType, $true)
    $engine = [TeamTools.TSQL.Linter.TransactSqlLinter]::new()
    $engine.Init($Plugin.config, $reporter, 'ru-ru')
    $manifest.loadedRules = @($engine.Rules['SQL'].RuleFullName | Sort-Object)
    $difference = Compare-Object $Plugin.expected $manifest.loadedRules -CaseSensitive
    if ($reporter.Violations.Count -or $engine.GetRulesCount() -ne 530 -or $difference -or
        $engine.Config.CompatibilityLevel -ne 150 -or '.sql' -notin $engine.GetSupportedFiles()) {
        throw "Incomplete SQL 150 plugin initialization. Rule differences: $($difference -join ', ')"
    }

    $files = @{}
    foreach ($relative in $Paths) {
        $file = Join-Path $Root $relative
        $reporter.Reset()
        $reader = [IO.File]::OpenText($file)
        try {
            $engine.PerformAction([TeamTools.Common.Linting.LintingContext]::new($file, $reader, $reporter))
            if ($reader.Peek() -ne -1) { throw "TeamTools skipped $file" }
        } finally {
            $reader.Dispose()
        }
        $issues = foreach ($issue in $reporter.Violations) {
            $id = [string]$issue.RuleId
            # Parsing failures and exceptions reported as violations have no active short ID.
            if (!$Plugin.levels.ContainsKey($id) -or $issue.Text -like 'Failed checking rule *') {
                throw "$file ($($issue.Line),$($issue.Column)) $id $($issue.Text)"
            }
            [pscustomobject]@{
                id = $id
                level = $Plugin.levels[$id]
                line = $issue.Line
                column = $issue.Column
                message = $issue.Text
            }
        }
        $files[$relative] = @($issues | Sort-Object id, line, column, message)
    }
    return $files
}

function Get-VerifiedDiagnostics($Plugin, [string] $Root, [string[]] $Paths) {
    $forward = Invoke-TeamToolsPass $Plugin $Root $Paths
    $reverse = $Paths.Clone()
    [array]::Reverse($reverse)
    $backward = Invoke-TeamToolsPass $Plugin $Root $reverse
    foreach ($relative in $Paths) {
        if (!$forward.ContainsKey($relative) -or !$backward.ContainsKey($relative) -or
            (ConvertTo-Json -InputObject $forward[$relative] -Compress) -cne
            (ConvertTo-Json -InputObject $backward[$relative] -Compress)) {
            throw "Missing or order-dependent TeamTools results for $Root/$relative"
        }
    }
    return $forward
}
