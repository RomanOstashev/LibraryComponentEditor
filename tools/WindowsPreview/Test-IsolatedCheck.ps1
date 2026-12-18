#requires -Version 5.1
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/IsolatedCheck.ps1"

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
exit 7
'@ | Set-Content -LiteralPath $script -Encoding UTF8
    $check = @{ Name = 'SyntheticFailure'; Script = $script; Seconds = 30 }
    $result = Invoke-IsolatedCheck $check $plugin $tools $reports
    $log = Get-Content -LiteralPath (Join-Path $reports 'SyntheticFailure.txt') -Raw
    if ($result.Status -ne 'Failed' -or $result.Diagnostic -ne 'synthetic error in <plugin>' -or
        -not $log.Contains('synthetic output in <fixture>') -or $log.Contains($plugin)) {
        throw 'An isolated failure lost its diagnostic or exposed an absolute fixture path.'
    }

    'param([string]$PluginDirectory); exit 0' | Set-Content -LiteralPath $script -Encoding UTF8
    $check.Name = 'SyntheticSuccess'
    $result = Invoke-IsolatedCheck $check $plugin $tools $reports
    if ($result.Status -ne 'Passed' -or (Test-Path -LiteralPath (Join-Path $reports 'SyntheticSuccess.txt'))) {
        throw 'A passing isolated check was reported as a failure.'
    }
    Write-Output 'Isolated Windows check reporting passed.'
} finally {
    Remove-Item -LiteralPath $work -Recurse -Force
}
