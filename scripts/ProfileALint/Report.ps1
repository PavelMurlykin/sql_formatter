# Summarize two snapshots without confusing new token anchors with an increase
# in the number of findings. One file can improve on one rule and regress on another.
function New-ProfileAFileComparison([string] $Path, [string] $OldHash, [string] $Hash,
    [object[]] $Before, [object[]] $After) {
    $issues = @(Compare-SqlDiagnostics $Before $After)
    $deltas = @{}
    foreach ($pair in $issues) {
        $issue = $pair.after ?? $pair.before
        if (!$deltas.ContainsKey($issue.id)) {
            $deltas[$issue.id] = [pscustomobject]@{
                file = $Path; id = $issue.id; level = $issue.level; before = 0; after = 0; increase = 0
            }
        }
        $row = $deltas[$issue.id]
        if ($pair.before) { $row.before++ }
        if ($pair.after) { $row.after++ }
    }
    $growth = @(foreach ($row in $deltas.Values) {
        if ($row.after -gt $row.before) {
            $row.increase = $row.after - $row.before
            $row
        }
    })
    $old = Get-LevelCounts $Before
    $current = Get-LevelCounts $After
    [pscustomobject]@{
        file = $Path
        sha256 = $Hash
        changed = $Hash -ne $OldHash
        before = $old
        after = $current
        newlyFailing = !($old.error + $old.warning) -and ($current.error + $current.warning) -gt 0
        growth = $growth
        added = Get-LevelCounts @($issues.Where({ $_.status -eq 'added' }) | ForEach-Object { $_.after })
        removed = Get-LevelCounts @($issues.Where({ $_.status -eq 'removed' }) | ForEach-Object { $_.before })
        issues = $issues
    }
}

function Write-ProfileAComparison([string] $Directory, [object[]] $Results, $Levels) {
    [void][IO.Directory]::CreateDirectory($Directory)
    $totals = [ordered]@{
        changed = 0; newlyFailing = 0; growthFiles = 0; growth = Get-LevelCounts @()
    }
    foreach ($group in 'before', 'after', 'added', 'removed') {
        $totals[$group] = Get-LevelCounts @()
    }
    # Keep files.json an array even for a single file. Avoid materializing the
    # serialized copy of the entire project at once.
    $writer = [IO.StreamWriter]::new("$Directory/files.json")
    try {
        $writer.Write('[')
        $first = $true
        foreach ($result in $Results) {
            if (!$first) { $writer.WriteLine(',') }
            $first = $false
            $writer.Write((ConvertTo-Json -InputObject $result -Depth 10 -Compress))
            if ($result.changed) { $totals.changed++ }
            if ($result.newlyFailing) { $totals.newlyFailing++ }
            $blockingGrowth = $false
            foreach ($row in $result.growth) {
                $totals.growth[$row.level] += $row.increase
                if ($row.level -ne 'hint') { $blockingGrowth = $true }
            }
            if ($blockingGrowth) { $totals.growthFiles++ }
            foreach ($group in 'before', 'after', 'added', 'removed') {
                foreach ($level in 'error', 'warning', 'hint') {
                    $totals[$group][$level] += $result.$group[$level]
                }
            }
        }
        $writer.WriteLine(']')
    } finally { $writer.Dispose() }

    Get-RuleSummary $Results $Levels | Export-Csv -LiteralPath "$Directory/rules.csv"
    $Results | ForEach-Object { $_.growth } | Sort-Object file, id |
        Export-Csv -LiteralPath "$Directory/growth.csv"
    $Results | Where-Object newlyFailing | ForEach-Object {
        $file = $_.file
        foreach ($pair in $_.issues) {
            if ($pair.after -and $pair.after.level -ne 'hint') {
                $pair.after | Select-Object @{Name='file'; Expression={ $file }}, id, level, line, column, message
            }
        }
    } | Export-Csv -LiteralPath "$Directory/regressions.csv"
    return $totals
}
