#requires -Version 5.1
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/IsolatedCheck.ps1"
. "$PSScriptRoot/LogicCheckGate.ps1"
. "$PSScriptRoot/../Build/ProcessCapture.ps1"
. "$PSScriptRoot/../Stdl/Test-StdlSdk.ps1"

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
    # Shared raw process capture: both pipes exceed typical pipe capacity, and
    # non-UTF8 bytes and the real exit code survive unchanged.
    @'
$outBytes = [Text.Encoding]::ASCII.GetBytes(('a' * 70000))
$errBytes = [Text.Encoding]::ASCII.GetBytes(('b' * 70000))
$outBytes[0] = 200
$errBytes[0] = 201
[Console]::OpenStandardOutput().Write($outBytes, 0, $outBytes.Length)
[Console]::OpenStandardError().Write($errBytes, 0, $errBytes.Length)
exit 7
'@ | Set-Content -LiteralPath $script -Encoding UTF8
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = Join-Path $PSHOME 'powershell.exe'
    $start.Arguments = '-NoProfile -File "{0}"' -f $script
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $outPath = Join-Path $work 'raw.stdout'
    $errPath = Join-Path $work 'raw.stderr'
    $code = Invoke-CapturedProcess $start $outPath $errPath 30000 5000 'Synthetic capture'
    $expectedOut = [Text.Encoding]::ASCII.GetBytes(('a' * 70000))
    $expectedErr = [Text.Encoding]::ASCII.GetBytes(('b' * 70000))
    $expectedOut[0] = 200
    $expectedErr[0] = 201
    if ($code -ne 7 -or
        [Convert]::ToBase64String([IO.File]::ReadAllBytes($outPath)) -cne [Convert]::ToBase64String($expectedOut) -or
        [Convert]::ToBase64String([IO.File]::ReadAllBytes($errPath)) -cne [Convert]::ToBase64String($expectedErr)) {
        throw 'Raw process capture lost output or the real exit code.'
    }

    'Start-Sleep -Seconds 30' | Set-Content -LiteralPath $script -Encoding UTF8
    $timeout = $false
    try { $null = Invoke-CapturedProcess $start $outPath $errPath 1000 5000 'Synthetic capture' }
    catch { $timeout = $_.Exception.Message -like '*timed out*' }
    if (-not $timeout) { throw 'A timed-out process returned a normal exit code.' }

    # Unreadable/invalid prefetch must not be used as an official SDK archive.
    $archive = Join-Path $work 'RengaSTDLSDK-4.4.zip'
    if (Test-StdlTestSdkArchive $archive '4.4') { throw 'Missing SDK archive was accepted.' }
    [IO.File]::WriteAllBytes($archive, [byte[]]@(1, 2, 3))
    if (Test-StdlTestSdkArchive $archive '4.4') { throw 'Invalid SDK archive was accepted.' }
    $locked = [IO.File]::Open($archive, 'Open', 'ReadWrite', 'None')
    try {
        if (Test-StdlTestSdkArchive $archive '4.4') { throw 'Unreadable SDK archive was accepted.' }
    } finally { $locked.Dispose() }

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
