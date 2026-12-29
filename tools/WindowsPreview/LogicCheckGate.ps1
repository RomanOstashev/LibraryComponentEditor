# The exact workflow run ID must match; never infer success from a branch name.
function Get-LogicCheckGateState($Jobs, [long]$RunId) {
    $logic = @($Jobs | Where-Object { $_.name -ceq 'Headless logic checks' -and $_.run_id -eq $RunId })
    if ($logic.Count -ne 1 -or $logic[0].status -ne 'completed') { return 'Waiting' }
    if ($logic[0].conclusion -eq 'success') { return 'Passed' }
    return 'Failed'
}
