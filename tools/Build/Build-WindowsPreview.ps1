#requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$SdkDirectory,
    [Parameter(Mandatory)][string]$NativeCacheDirectory,
    [Parameter(Mandatory)][string]$StdlArchiveDirectory
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$helper = Join-Path $repository 'tools/Stdl/Test-StdlSdk.ps1'
# The regression SDKs are independent of plugin compilation and each other.
# Their temporary archives are never added to cache or build artifacts.
$jobs = @()
$built = $false
try {
    foreach ($version in '4.3', '4.4') {
        try {
            $jobs += Start-Job -Name "STDL-$version" -ArgumentList $helper, $StdlArchiveDirectory, $version -ScriptBlock {
                param($helper, $directory, $version)
                $ErrorActionPreference = 'Stop'
                . $helper
                $clock = [Diagnostics.Stopwatch]::StartNew()
                $null = Save-StdlTestSdkArchive $directory $version
                Write-Output ("STDL SDK {0} prefetch: {1:N1}s." -f $version, $clock.Elapsed.TotalSeconds)
            }
        } catch { Write-Warning "STDL SDK $version prefetch could not start; regression will download it normally." }
    }
    & "$repository/build.ps1" -SdkDirectory $SdkDirectory -NativeCacheDirectory $NativeCacheDirectory
    $built = $true
} finally {
    try {
        if ($built -and $jobs.Count -gt 0) {
            # If optional downloads fail or do not finish, regression uses its pinned fetch.
            $jobs | Wait-Job -Timeout 5 | Out-Null
            foreach ($job in $jobs) {
                try {
                    if ($job.State -ne 'Completed') { throw 'Prefetch not completed.' }
                    Receive-Job $job -ErrorAction Stop
                } catch { Write-Warning "$($job.Name) prefetch unavailable; regression will download it normally." }
            }
        }
    } finally {
        foreach ($job in $jobs) { Remove-Job $job -Force }
    }
}
