# The existing D01 workflow owns the path filter. Read its positive, single-quoted
# path list instead of keeping a second list that can silently diverge.
function Get-BooleanPathPatterns([string]$Workflow) {
    $lines = @(Get-Content -LiteralPath $Workflow)
    $start = @(for ($i = 0; $i -lt $lines.Count; $i++) { if ($lines[$i] -ceq '    paths:') { $i } })
    if ($start.Count -ne 1) { throw 'Expected one D01 workflow path filter.' }
    $patterns = @()
    for ($i = $start[0] + 1; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if ($line -notmatch '^      ') { break }
        if ($line -cnotmatch "^      - '([A-Za-z0-9._/*-]+)'$") {
            throw 'Unsupported D01 path filter syntax; update the publication gate.'
        }
        $patterns += $Matches[1]
    }
    if ($patterns.Count -eq 0) { throw 'D01 workflow path filter is empty.' }
    return $patterns
}

function Test-BooleanPathRequired($Paths, $Patterns) {
    foreach ($pattern in $Patterns) {
        # GitHub's single '*' does not cross a path separator; '**' does.
        $regex = '^' + [regex]::Escape($pattern).Replace('\*\*', '{recursive}').Replace('\*', '[^/]*').Replace('{recursive}', '.*') + '$'
        foreach ($path in $Paths) {
            if ($path -cmatch $regex) { return $true }
        }
    }
    return $false
}

function Get-BooleanCheckGateState($Run, $Jobs, [string]$MergeSha) {
    $probe = @($Jobs | Where-Object { $_.name -ceq 'Manifold x64 probe' -and $_.run_id -eq $Run.id })
    if ($probe.Count -ne 1) { return 'Waiting' }
    # The step's name records the actual checkout identity, not just the PR head.
    $step = @($probe[0].steps | Where-Object { $_.name -ceq "Compile matching STDL fixtures for $MergeSha" })
    if ($step.Count -ne 1) {
        if ($Run.status -eq 'completed') { return 'Unrelated' }
        return 'Waiting'
    }
    if ($Run.status -ne 'completed' -or $probe[0].status -ne 'completed') { return 'Waiting' }
    if ($Run.conclusion -eq 'success' -and $probe[0].conclusion -eq 'success' -and
        $step[0].status -eq 'completed' -and $step[0].conclusion -eq 'success') { return 'Passed' }
    return 'Failed'
}
