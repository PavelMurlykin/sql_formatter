# Keep a token position as well as a local fragment. Identical expressions can
# occur more than once in a file. Whitespace, optional brackets and statement
# terminators can change without moving an expression within the token stream.
function Set-SqlAnchors([string] $File, [object[]] $Issues) {
    if (!$Issues.Count) { return }
    $parser = [Microsoft.SqlServer.TransactSql.ScriptDom.TSql150Parser]::new($true)
    $reader = [IO.File]::OpenText($File)
    try {
        $errors = $null
        $tokens = $parser.GetTokenStream($reader, [ref]$errors)
        if ($errors.Count) { throw "Cannot tokenize $File" }
    } finally {
        $reader.Dispose()
    }

    $words = [Collections.Generic.List[string]]::new()
    $positions = [Collections.Generic.List[long]]::new()
    foreach ($token in $tokens) {
        if ($token.TokenType -in 'WhiteSpace', 'Semicolon', 'EndOfFile') { continue }
        $positions.Add(([long]$token.Line -shl 32) + $token.Column)
        $text = $token.Text
        if ($token.TokenType -eq 'QuotedIdentifier' -and $text.StartsWith('[')) {
            $text = $text.Substring(1, $text.Length - 2).Replace(']]', ']')
        }
        if ($token.TokenType -notin 'AsciiStringLiteral', 'UnicodeStringLiteral', 'SingleLineComment', 'MultilineComment') {
            $text = $text.ToUpperInvariant()
        }
        $words.Add($text)
    }
    foreach ($issue in $Issues) {
        $position = ([long]$issue.line -shl 32) + $issue.column
        $index = $positions.BinarySearch($position)
        if ($index -lt 0) { $index = -bnot $index }
        $start = [Math]::Max(0, $index - 2)
        $end = [Math]::Min($words.Count, $index + 3)
        $fragment = $words.GetRange($start, $end - $start).ToArray()
        $issue | Add-Member -NotePropertyMembers @{ token = $index; fragment = $fragment }
    }
}

function Compare-SqlDiagnostics([object[]] $Before, [object[]] $After) {
    $remaining = [Collections.Generic.List[object]]::new($Before)
    foreach ($current in $After) {
        $previous = $null
        foreach ($candidate in $remaining) {
            if ($current.id -eq $candidate.id -and $current.level -eq $candidate.level -and
                $current.message -ceq $candidate.message -and $current.token -eq $candidate.token -and
                [Linq.Enumerable]::SequenceEqual($current.fragment, $candidate.fragment)) {
                $previous = $candidate
                break
            }
        }
        if (!$previous) {
            $status = 'added'
        } else {
            [void]$remaining.Remove($previous)
            $status = if ($previous.line -eq $current.line -and $previous.column -eq $current.column) { 'same' } else { 'moved' }
        }
        [pscustomobject]@{ status = $status; before = $previous; after = $current }
    }
    foreach ($old in $remaining) {
        [pscustomobject]@{ status = 'removed'; before = $old; after = $null }
    }
}

function Get-LevelCounts([object[]] $Issues) {
    $totals = [ordered]@{ error = 0; warning = 0; hint = 0 }
    foreach ($issue in $Issues) { $totals[$issue.level]++ }
    return $totals
}

function Get-RuleSummary([object[]] $Files, $Levels) {
    $rules = @{}
    foreach ($id in $Levels.Keys) {
        $rules[$id] = [pscustomobject]@{
            id = $id; level = $Levels[$id]; before = 0; after = 0
            same = 0; moved = 0; added = 0; removed = 0
        }
    }
    foreach ($file in $Files) {
        foreach ($pair in $file.issues) {
            $issue = $pair.after ?? $pair.before
            $row = $rules[$issue.id]
            if ($pair.before) { $row.before++ }
            if ($pair.after) { $row.after++ }
            $row.($pair.status)++
        }
    }
    $rules.Values | Sort-Object id
}
