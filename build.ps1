#requires -Version 5.1
[CmdletBinding()]
param([string]$SdkDirectory, [string]$NativeCacheDirectory)

$ErrorActionPreference = 'Stop'
$deps = Join-Path $PSScriptRoot '.deps'
& "$PSScriptRoot/tools/Build/Prepare-PluginDependencies.ps1" -Destination $deps -SdkDirectory $SdkDirectory

$project = Join-Path $PSScriptRoot 'src/LibraryComponentEditor'
& "$PSScriptRoot/tools/Build/Build-Plugin.ps1" -NativeCacheDirectory $NativeCacheDirectory

$output = Join-Path $project 'bin/Release/net48'
$package = Join-Path $PSScriptRoot 'artifacts/LibraryComponentEditor'
& "$PSScriptRoot/tools/Build/Copy-PluginFiles.ps1" -Output $output -Package $package -Deps $deps
dotnet build "$PSScriptRoot/tools/Setup/Setup.csproj" -c Release
if ($LASTEXITCODE -ne 0) { throw "Setup build failed ($LASTEXITCODE)." }
Copy-Item -LiteralPath "$PSScriptRoot/tools/Setup/bin/Release/net48/Setup.exe" -Destination $package -Force
Copy-Item -LiteralPath "$PSScriptRoot/third-party/GitHub.Logo.NOTICE.txt" -Destination $package -Force
Write-Output "Preview package: $package"
