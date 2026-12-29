#requires -Version 5.1
[CmdletBinding()]
param([ValidateRange(1, 180)][int]$TimeoutSeconds = 120)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/LogicCheckGate.ps1"

# Both jobs can start at once. The package is uploaded only after the actual
# logic job of THIS run is successful, not from an earlier PR/commit.
try {
    if (-not $env:GITHUB_TOKEN -or -not $env:GITHUB_RUN_ID -or -not $env:GITHUB_REPOSITORY -or -not $env:GITHUB_API_URL) {
        throw 'Missing workflow-run identity or read-only Actions token.'
    }
    $runId = [long]$env:GITHUB_RUN_ID
    $uri = "$env:GITHUB_API_URL/repos/$env:GITHUB_REPOSITORY/actions/runs/$runId/jobs?filter=latest&per_page=100"
    $headers = @{ Authorization = "Bearer $env:GITHUB_TOKEN"; Accept = 'application/vnd.github+json' }
    $clock = [Diagnostics.Stopwatch]::StartNew()
    do {
        $state = 'Waiting'
        try {
            $result = Invoke-RestMethod -Uri $uri -Headers $headers -TimeoutSec 10 -UseBasicParsing
            $state = Get-LogicCheckGateState $result.jobs $runId
        } catch {
            Write-Output 'Waiting for GitHub Actions job status; retrying.'
        }
        if ($state -eq 'Passed') {
            Write-Output 'Headless logic checks passed for this run; package publication allowed.'
            return
        }
        if ($state -eq 'Failed') { throw 'Headless logic checks failed; installer package withheld.' }
        Start-Sleep -Seconds 5
    } while ($clock.Elapsed.TotalSeconds -lt $TimeoutSeconds)
    throw 'Headless logic checks could not be verified before timeout; installer package withheld.'
} catch {
    "Package publication blocked: $($_.Exception.Message)" | Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Encoding UTF8
    throw
}
