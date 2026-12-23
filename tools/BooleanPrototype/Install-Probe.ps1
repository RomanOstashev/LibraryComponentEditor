#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][string]$RengaDirectory)
$ErrorActionPreference = 'Stop'
if (Get-Process -Name Renga -ErrorAction SilentlyContinue) { throw 'Close Renga before installing the diagnostic plug-in.' }
$root = (Resolve-Path -LiteralPath $RengaDirectory).Path
if (-not (Test-Path -LiteralPath (Join-Path $root 'Renga.exe') -PathType Leaf)) { throw 'Renga.exe not found.' }
$plugins = Join-Path $root 'Plugins'
$lce = Join-Path $plugins 'LibraryComponentEditor'
$target = Join-Path $plugins 'LceBooleanPrototype'
if (Test-Path -LiteralPath $target) { throw "Remove the earlier diagnostic plug-in explicitly: $target" }
$descriptor = [xml](Get-Content -LiteralPath (Join-Path $lce 'LibraryComponentEditor.rndesc') -Raw)
if ($descriptor.RengaPlugin.RequiredAPIVersion -ne '2.51') { throw 'Install LCE for API 2.51 first.' }
$utility = Join-Path $lce 'Renga.NET.PluginUtility.dll'
$pin = ((Get-Content -LiteralPath "$PSScriptRoot/RengaSdkPins.txt" | Where-Object { $_ -like 'Net/Renga.NET.PluginUtility.dll *' }) -split ' ')[1]
if ($pin -notmatch '^[a-f0-9]{64}$' -or (Get-FileHash -LiteralPath $utility -Algorithm SHA256).Hash -ne $pin) { throw 'Local Renga SDK pin mismatch.' }
$staging = Join-Path $plugins ([guid]::NewGuid().ToString('N'))
try {
    New-Item -ItemType Directory -Path $staging | Out-Null
    foreach ($name in @('LceBooleanPrototype.dll','LceBooleanPrototype.rndesc','LceBooleanProbeNative.dll','HelixToolkit.Wpf.dll','Manifold.LICENSE.txt','Manifold.THIRD-PARTY-NOTICES.txt','HelixToolkit.Wpf.LICENSE.txt','LICENSE')) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $staging
    }
    foreach ($name in @('Renga.NET.PluginUtility.dll','Interop.Renga.dll')) { Copy-Item -LiteralPath (Join-Path $lce $name) -Destination $staging }
    if (Get-Process -Name Renga -ErrorAction SilentlyContinue) { throw 'Renga started while staging. Close and retry.' }
    [IO.Directory]::Move($staging, $target)
} finally {
    if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
}
Write-Output "Installed experimental probe separately: $target"
Write-Output 'Start Renga; after startup open the newest folder under %LOCALAPPDATA%/LibraryComponentEditor/BooleanPrototype/report.html. Remove the diagnostic folder from Plugins after the test with Renga closed.'
