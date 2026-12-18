#requires -Version 5.1
[CmdletBinding()]
param([string]$SdkDirectory)

$ErrorActionPreference = 'Stop'
$deps = Join-Path $PSScriptRoot '.deps'
& "$PSScriptRoot/tools/Prepare-PluginDependencies.ps1" -Destination $deps -SdkDirectory $SdkDirectory

$project = Join-Path $PSScriptRoot 'src/LibraryComponentEditor'
dotnet build "$project/LibraryComponentEditor.csproj" -c Release
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed ($LASTEXITCODE)." }

$output = Join-Path $project 'bin/Release/net48'
$package = Join-Path $PSScriptRoot 'artifacts/LibraryComponentEditor'
& "$PSScriptRoot/tools/Copy-PluginFiles.ps1" -Output $output -Package $package -Deps $deps
dotnet build "$PSScriptRoot/tools/Setup/Setup.csproj" -c Release
if ($LASTEXITCODE -ne 0) { throw "Setup build failed ($LASTEXITCODE)." }
Copy-Item -LiteralPath "$PSScriptRoot/tools/Setup/bin/Release/net48/Setup.exe" -Destination $package -Force
Write-Output "Preview package: $package"
