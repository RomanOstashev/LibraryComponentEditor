#requires -Version 5.1
[CmdletBinding()]
param([string]$SdkDirectory, [string]$NativeCacheDirectory)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -ne 'Desktop' -or -not [Environment]::Is64BitProcess) { throw 'Use x64 Windows PowerShell 5.1.' }
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$deps = Join-Path $repo '.deps'
$package = Join-Path $repo 'artifacts/BooleanPrototype'
$work = Join-Path $deps ('boolean-probe-' + [guid]::NewGuid().ToString('N'))
$nativeOutput = Join-Path $work 'native-output'
$pin = (Get-Content -LiteralPath "$repo/tools/Build/ManifoldPin.txt" -Raw).Trim() # Manifold v3.3.2
function Invoke-Checked([string]$Exe, [string[]]$Arguments) {
    & $Exe @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Exe failed ($LASTEXITCODE)." }
}
try {
    [IO.Directory]::CreateDirectory($work) | Out-Null
    $sdks = & dotnet --list-sdks
    if ($LASTEXITCODE -ne 0 -or -not $sdks) { throw "A .NET SDK is required." }
    & "$repo/tools/Build/Build-ManifoldNative.ps1" -Output $nativeOutput -WorkDirectory $work -CacheDirectory $NativeCacheDirectory
    & "$repo/tools/Prepare-RengaRuntime.ps1" -Destination $deps -SdkDirectory $SdkDirectory
    Invoke-Checked dotnet @('build', "$PSScriptRoot/BooleanPrototype.csproj", '-c', 'Release')
    if (Test-Path -LiteralPath $package) { Remove-Item -LiteralPath $package -Recurse -Force }
    New-Item -ItemType Directory -Path $package | Out-Null
    $output = Join-Path $PSScriptRoot 'bin/Release/net48'
    foreach ($name in @('LceBooleanPrototype.dll','LceBooleanPrototype.rndesc','HelixToolkit.Wpf.dll')) {
        Copy-Item -LiteralPath (Join-Path $output $name) -Destination $package
    }
    Copy-Item -LiteralPath "$nativeOutput/LceBooleanNative.dll" -Destination "$package/LceBooleanProbeNative.dll"
    Copy-Item -LiteralPath "$repo/third-party/Manifold.LICENSE.txt" -Destination $package
    Copy-Item -LiteralPath "$repo/third-party/Manifold.THIRD-PARTY-NOTICES.txt" -Destination $package
    Copy-Item -LiteralPath "$repo/third-party/HelixToolkit.Wpf.LICENSE.txt" -Destination $package
    Copy-Item -LiteralPath "$repo/LICENSE" -Destination $package
    Copy-Item -LiteralPath "$repo/tools/Build/RengaSdkPins.txt" -Destination $package
    foreach ($name in @('Install-Probe.ps1','Run-Probe.ps1','README.md')) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $package }
    Write-Output "Manifold v3.3.2 ($pin); native DLL bytes: $((Get-Item -LiteralPath "$package/LceBooleanProbeNative.dll").Length)."
} finally {
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
}
