#requires -Version 7.3
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = Split-Path $PSScriptRoot
$script = "$repo/scripts/Test-ProfileAHintReview.ps1"
$dir = "$repo/artifacts/profile-a-lint/test-review-$([guid]::NewGuid())"
[void][IO.Directory]::CreateDirectory("$dir/after")
$sql = "$dir/after/demo.sql"
Set-Content -LiteralPath $sql -Value "CREATE PROCEDURE dbo.demo AS SELECT 1;"
$review = "$dir/review.json"

function Write-Fixture($Data, $Path) {
    ConvertTo-Json -InputObject $Data -Depth 10 | Set-Content -LiteralPath $Path
}

function Assert-Rejected([scriptblock] $Action, [string] $Reason) {
    try { & $Action }
    catch {
        if ($_.Exception.Message -like "*$Reason*") { return }
        throw
    }
    throw "Expected rejection for $Reason"
}

$counts = @{ hint = 2; warning = 0; error = 0 }
$summary = @{ complete = $true; passed = $true; files = 1; after = $counts }
$tools = @{ config = @{ sha256 = 'config' }; linter = @{ sha256 = 'dll' } }
$hint = @{ level = 'hint'; id = 'MA0817'; line = 1; column = 1; token = 0; message = 'No parameters' }
$file = @{
    file = 'demo.sql'; sha256 = (Get-FileHash $sql).Hash; after = $counts
    issues = @(@{ after = $hint }, @{ after = $hint }, @{ after = $null })
}
Write-Fixture $summary "$dir/summary.json"
Write-Fixture @{ tools = $tools } "$dir/manifest.json"
Write-Fixture @($file) "$dir/files.json"
$verify = { & $script -Report $dir -Review $review }
$null = & $script -Report $dir -Review $review -Create
Assert-Rejected $verify 'Missing decision'
$data = Get-Content $review -Raw | ConvertFrom-Json
$first, $second = $data.rows
$first.decision = 'keep'
$first.reason = 'Uses only the current session.'
$second.decision = 'follow-up'
$second.reason = 'Check external callers.'
Write-Fixture $data $review
Assert-Rejected $verify 'Missing follow-up'
$second.task = 'Verify the call in the job definition.'
$data.rows = @($second, $first)
Write-Fixture $data $review
$result = & $verify
if ($result.hints -ne 2 -or $result.kept -ne 1 -or $result.followUp -ne 1) { throw 'Incorrect totals' }
$reviewHash = (Get-FileHash $review).Hash
$rejected = $false
try { $null = & $script -Report $dir -Review $review -Create }
catch { $rejected = $true }
if (!$rejected -or (Get-FileHash $review).Hash -ne $reviewHash) { throw 'Existing review not protected' }
$first.reason = ' '
Write-Fixture $data $review
Assert-Rejected $verify 'Missing decision'
$first.reason = 'Uses only the current session.'
$data.rows = @($first)
Write-Fixture $data $review
Assert-Rejected $verify 'Unreviewed'
$data.rows = @($first, $first)
Write-Fixture $data $review
Assert-Rejected $verify 'duplicate'
$data.rows = @($first, $second)
Write-Fixture $data $review
$hint.level = 'warning'
Write-Fixture @($file) "$dir/files.json"
Assert-Rejected $verify 'Non-hint'
$hint.level = 'hint'
Write-Fixture @($file) "$dir/files.json"
Add-Content -LiteralPath $sql -Value '-- changed context'
Assert-Rejected $verify 'changed snapshot'
$file.sha256 = (Get-FileHash $sql).Hash
Write-Fixture @($file) "$dir/files.json"
Assert-Rejected $verify 'Stale'
$first.sha256 = $second.sha256 = $file.sha256
Write-Fixture $data $review
$hint.message = 'Different diagnostic'
Write-Fixture @($file) "$dir/files.json"
Assert-Rejected $verify 'Stale'
$tools.config.sha256 = 'other'
Write-Fixture @{ tools = $tools } "$dir/manifest.json"
Assert-Rejected $verify 'configuration'
$summary.complete = $false
Write-Fixture $summary "$dir/summary.json"
Assert-Rejected $verify 'complete'
$summary.complete = $true
$counts.warning = 1
Write-Fixture $summary "$dir/summary.json"
Assert-Rejected $verify 'passing'
$counts.warning = 0
$counts.hint = 0
$file.issues = @()
Write-Fixture $summary "$dir/summary.json"
Write-Fixture @($file) "$dir/files.json"
$review = "$dir/empty.json"
$null = & $script -Report $dir -Review $review -Create
if ((& $verify).hints -ne 0) { throw 'Incorrect empty review' }
Write-Output 'ProfileA hint review tests passed.'
