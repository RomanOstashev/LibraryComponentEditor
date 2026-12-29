#requires -Version 5.1
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/IsolatedCheck.ps1"
. "$PSScriptRoot/LogicCheckGate.ps1"

$work = Join-Path ([IO.Path]::GetTempPath()) ("LCE-report-test-" + [guid]::NewGuid().ToString('N'))
$plugin = Join-Path $work 'plugin'
$reports = Join-Path $work 'reports'
$tools = Split-Path -Parent $PSScriptRoot
[IO.Directory]::CreateDirectory($plugin) | Out-Null
[IO.Directory]::CreateDirectory($reports) | Out-Null
try {
    $script = Join-Path $work 'synthetic.ps1'
    @'
param([string]$PluginDirectory)
[Console]::Error.WriteLine("synthetic error in $PluginDirectory")
Write-Output "synthetic output in $env:TEMP"
Write-Output "LCE_TIMING|Failing step|Failed|1.234"
exit 7
'@ | Set-Content -LiteralPath $script -Encoding UTF8
    $check = @{ Name = 'SyntheticFailure'; Script = $script; Seconds = 30 }
    $result = Invoke-IsolatedCheck $check $plugin $tools $reports
    $log = Get-Content -LiteralPath (Join-Path $reports 'SyntheticFailure.txt') -Raw
    if ($result.Status -ne 'Failed' -or $result.Diagnostic -ne 'synthetic error in <plugin>' -or
        -not $log.Contains('synthetic output in <fixture>') -or $log.Contains($plugin) -or
        $result.Timings.Count -ne 1 -or $result.Timings[0].Status -ne 'Failed') {
        throw 'An isolated failure lost its diagnostic or exposed an absolute fixture path.'
    }

    @'
param([string]$PluginDirectory)
Write-Output 'LCE_TIMING|Passing step|Passed|0.125'
Write-Output "LCE_TIMING|$PluginDirectory|Passed|9.999"
exit 0
'@ | Set-Content -LiteralPath $script -Encoding UTF8
    $check.Name = 'SyntheticSuccess'
    $result = Invoke-IsolatedCheck $check $plugin $tools $reports
    if ($result.Status -ne 'Passed' -or (Test-Path -LiteralPath (Join-Path $reports 'SyntheticSuccess.txt')) -or
        $result.Timings.Count -ne 1 -or $result.Timings[0].Name -ne 'Passing step' -or $result.Timings[0].Seconds -ne 0.125) {
        throw 'A passing isolated check was reported as a failure.'
    }
    # Verify the publication gate ignores other runs and never treats failure,
    # cancellation, missing status or an unfinished logic job as success.
    $logic = [pscustomobject]@{ name = 'Headless logic checks'; run_id = 123; status = 'completed'; conclusion = 'success' }
    if ((Get-LogicCheckGateState @($logic) 123) -ne 'Passed' -or
        (Get-LogicCheckGateState @($logic) 124) -ne 'Waiting' -or
        (Get-LogicCheckGateState @() 123) -ne 'Waiting') {
        throw 'Logic publication gate accepted the wrong workflow run or rejected successful checks.'
    }
    foreach ($conclusion in 'failure', 'cancelled', 'skipped', 'timed_out') {
        $logic.conclusion = $conclusion
        if ((Get-LogicCheckGateState @($logic) 123) -ne 'Failed') {
            throw "Logic publication gate accepted $conclusion."
        }
    }
    $logic.status = 'in_progress'
    $logic.conclusion = $null
    if ((Get-LogicCheckGateState @($logic) 123) -ne 'Waiting') {
        throw 'Logic publication gate accepted unfinished checks.'
    }
    Write-Output 'Isolated Windows check reporting and publication gate passed.'
} finally {
    Remove-Item -LiteralPath $work -Recurse -Force
}
