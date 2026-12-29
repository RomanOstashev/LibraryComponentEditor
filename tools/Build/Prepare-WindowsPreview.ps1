#requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$SdkZip,
    [Parameter(Mandatory)][string]$SdkDirectory,
    [Parameter(Mandatory)][string]$NativeCacheDirectory
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$url = Get-Content -LiteralPath "$PSScriptRoot/RengaSdkPins.txt" -TotalCount 1
# SDK download and native build are independent. The SDK stays on this runner
# and is never placed in the cache or an intermediate CI artifact.
$download = Start-Job -ArgumentList $url, $SdkZip, $SdkDirectory -ScriptBlock {
    param($url, $zip, $directory)
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue'
    $clock = [Diagnostics.Stopwatch]::StartNew()
    Invoke-WebRequest $url -OutFile $zip -UseBasicParsing
    Expand-Archive -LiteralPath $zip -DestinationPath $directory
    Write-Output ("SDK download and extraction: {0:N1}s." -f $clock.Elapsed.TotalSeconds)
}
try {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $nativeOutput = Join-Path $env:RUNNER_TEMP 'LceNativePrepared'
    & "$PSScriptRoot/Build-ManifoldNative.ps1" -Output $nativeOutput -CacheDirectory $NativeCacheDirectory
    Write-Output ("Native preparation: {0:N1}s." -f $clock.Elapsed.TotalSeconds)
    $download | Wait-Job | Out-Null
    Receive-Job $download -ErrorAction Stop
    if ($download.State -ne 'Completed') { throw 'Official Renga SDK preparation failed.' }
    "LCE_SDK_ZIP=$SdkZip" | Add-Content -LiteralPath $env:GITHUB_ENV -Encoding UTF8
    "LCE_SDK_DIRECTORY=$SdkDirectory" | Add-Content -LiteralPath $env:GITHUB_ENV -Encoding UTF8
} finally {
    if ($download.State -in @('Running', 'NotStarted')) { Stop-Job $download }
    Remove-Job $download -Force
}
