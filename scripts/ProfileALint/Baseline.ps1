# Reuse a completed report, including one that failed the absolute lint gate.
# Only the formatter and the supplied root profile may differ between runs.
function Read-ProfileABaseline([string] $Directory, $Current, [int] $Count) {
    $previous = Get-Content -LiteralPath "$Directory/manifest.json" -Raw | ConvertFrom-Json -AsHashtable
    $summary = Get-Content -LiteralPath "$Directory/summary.json" -Raw | ConvertFrom-Json
    if (!$summary.complete -or $summary.files -ne $Count -or $previous.inputs.Count -ne $Current.inputs.Count) {
        throw 'Incomplete baseline or different input inventory.'
    }
    foreach ($key in $Current.inputs.Keys) {
        if (!$previous.inputs.Contains($key) -or
            ($key -cne '.tsqlformatter.json' -and $previous.inputs[$key] -ne $Current.inputs[$key])) {
            throw "Baseline input mismatch: $key"
        }
    }
    if ($previous.inputs['.tsqlformatter.json'] -ne $previous.tools.profile.sha256 -or
        $Current.inputs['.tsqlformatter.json'] -ne $Current.tools.profile.sha256) {
        throw 'Root profile does not match the recorded profile.'
    }
    foreach ($key in $Current.tools.Keys) {
        if ($key -in 'cli', 'profile', 'TSqlFormatter.Core', 'TSqlFormatter.Configuration', 'Microsoft.SqlServer.TransactSql.ScriptDom') { continue }
        if ($previous.tools[$key].sha256 -ne $Current.tools[$key].sha256) {
            throw "Baseline lint dependency mismatch: $key"
        }
    }
    if (Compare-Object $previous.loadedRules $Current.loadedRules -CaseSensitive) {
        throw 'Baseline rule inventory mismatch.'
    }
    [pscustomobject]@{ tools = $previous.tools; summary = $summary }
}

function Compare-ProfileABaseline([string] $Directory, [string[]] $Paths, $After, $Hashes, $Levels) {
    $pending = [Collections.Generic.HashSet[string]]::new($Paths, [StringComparer]::Ordinal)
    $stream = [IO.File]::OpenRead("$Directory/files.json")
    try {
        $json = [System.Text.Json.JsonDocument]::Parse($stream)
        try {
            foreach ($element in $json.RootElement.EnumerateArray()) {
                $file = $element.GetProperty('file').GetString()
                if (!$pending.Remove($file)) { throw "Duplicate or unknown baseline file: $file" }
                $hash = $element.GetProperty('sha256').GetString()
                if ((Get-FileHash -LiteralPath "$Directory/after/$file").Hash -ne $hash) {
                    throw "Baseline output changed: $file"
                }
                # Only keep the previous formatter's output diagnostics. Its
                # input diagnostics are not a second set of output findings.
                $prior = @(foreach ($pair in $element.GetProperty('issues').EnumerateArray()) {
                    $item = $pair.GetProperty('after')
                    if ($item.ValueKind -eq 'Null') { continue }
                    $issue = ConvertFrom-Json -InputObject $item.GetRawText()
                    if (!$Levels.ContainsKey($issue.id) -or $issue.level -ne $Levels[$issue.id]) {
                        throw "Unknown or inconsistent baseline rule in $file"
                    }
                    $issue.fragment = [string[]]$issue.fragment
                    $issue
                })
                $result = New-ProfileAFileComparison $file $hash $Hashes[$file] $prior $After[$file]
                foreach ($level in 'error', 'warning', 'hint') {
                    if ($element.GetProperty('after').GetProperty($level).GetInt32() -ne $result.before[$level]) {
                        throw "Incomplete baseline diagnostics: $file ($level)"
                    }
                }
                $result
            }
        } finally { $json.Dispose() }
    } finally { $stream.Dispose() }
    if ($pending.Count) { throw "Missing $($pending.Count) baseline files." }
}
