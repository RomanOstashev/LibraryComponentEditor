#requires -Version 5.1
[CmdletBinding()]
param([ValidateRange(1, 180)][int]$TimeoutSeconds = 120)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/LogicCheckGate.ps1"
. "$PSScriptRoot/BooleanGate.ps1"

# The jobs run independently. Publish only after every applicable check of the
# exact checkout has passed; never infer success from a branch or older SHA.
try {
    if (-not $env:GITHUB_TOKEN -or -not $env:GITHUB_RUN_ID -or -not $env:GITHUB_REPOSITORY -or
        -not $env:GITHUB_API_URL -or $env:GITHUB_SHA -notmatch '^[a-f0-9]{40}$' -or -not $env:GITHUB_EVENT_PATH) {
        throw 'Missing workflow-run identity or read-only Actions token.'
    }
    $runId = [long]$env:GITHUB_RUN_ID
    $api = "$env:GITHUB_API_URL/repos/$env:GITHUB_REPOSITORY"
    $headers = @{ Authorization = "Bearer $env:GITHUB_TOKEN"; Accept = 'application/vnd.github+json' }
    function Get-GitHubJson([string]$Path) {
        Invoke-RestMethod -Uri "$api/$Path" -Headers $headers -TimeoutSec 10 -UseBasicParsing
    }

    $event = Get-Content -LiteralPath $env:GITHUB_EVENT_PATH -Raw | ConvertFrom-Json
    $pr = $event.pull_request
    $booleanRequired = $false
    if ($env:GITHUB_EVENT_NAME -eq 'pull_request') {
        if (-not $pr -or $pr.head.sha -notmatch '^[a-f0-9]{40}$' -or $pr.base.sha -notmatch '^[a-f0-9]{40}$') {
            throw 'Missing pull request head/base identity.'
        }
        $booleanRequired = $null
        $patterns = Get-BooleanPathPatterns (Join-Path $env:GITHUB_WORKSPACE '.github/workflows/boolean-prototype.yml')
    }
    $clock = [Diagnostics.Stopwatch]::StartNew()
    do {
        $logicState = 'Waiting'
        $booleanState = 'Waiting'
        try {
            $result = Get-GitHubJson "actions/runs/$runId/jobs?filter=latest&per_page=100"
            $logicState = Get-LogicCheckGateState $result.jobs $runId
            if ($null -eq $booleanRequired) {
                # A three-dot compare uses the exact event commits, even if the PR moves.
                # GitHub returns the first 300 changed files, like its path filter.
                $comparison = Get-GitHubJson "compare/$($pr.base.sha)...$($pr.head.sha)"
                if (-not $comparison.PSObject.Properties['files'] -or $null -eq $comparison.files) {
                    throw 'Cannot determine changed paths for D01.'
                }
                $paths = @($comparison.files | ForEach-Object { $_.filename; $_.previous_filename } | Where-Object { $_ })
                $booleanRequired = $comparison.total_commits -gt 1000 -or (Test-BooleanPathRequired $paths $patterns)
            }
            if ($env:GITHUB_EVENT_NAME -ne 'pull_request') {
                $booleanState = 'Passed'
            } else {
                $runs = Get-GitHubJson "actions/workflows/boolean-prototype.yml/runs?event=pull_request&head_sha=$($pr.head.sha)&per_page=100"
                if (-not $runs.PSObject.Properties['workflow_runs'] -or $null -eq $runs.workflow_runs) {
                    throw 'Missing D01 workflow-run list.'
                }
                $candidates = @($runs.workflow_runs | Where-Object {
                    $_.head_sha -ceq $pr.head.sha -and $_.event -ceq 'pull_request' -and
                    $_.head_repository.id -eq $pr.head.repo.id -and $_.head_branch -ceq $pr.head.ref
                } | Sort-Object -Property created_at -Descending)
                if (-not $booleanRequired) { $booleanState = 'Passed' }
                foreach ($candidate in $candidates) {
                    $jobs = Get-GitHubJson "actions/runs/$($candidate.id)/jobs?filter=latest&per_page=100"
                    $state = Get-BooleanCheckGateState $candidate $jobs.jobs $env:GITHUB_SHA
                    if ($state -ne 'Unrelated') {
                        $booleanRequired = $true
                        $booleanState = $state
                        break
                    }
                }
            }
        } catch {
            $booleanState = 'Waiting'
            Write-Output 'Waiting for GitHub Actions check status; retrying.'
        }
        if ($logicState -eq 'Failed' -or $booleanState -eq 'Failed') {
            throw 'A required check failed; installer package withheld.'
        }
        if ($logicState -eq 'Passed' -and $booleanState -eq 'Passed') {
            $scope = if ($booleanRequired) { 'Headless logic and applicable Manifold checks' } else { 'Headless logic checks (Manifold not applicable)' }
            Write-Output "$scope passed for this checkout; package publication allowed."
            return
        }
        Start-Sleep -Seconds 5
    } while ($clock.Elapsed.TotalSeconds -lt $TimeoutSeconds)
    throw 'Required checks could not be verified before timeout; installer package withheld.'
} catch {
    "Package publication blocked: $($_.Exception.Message)" | Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Encoding UTF8
    throw
}
