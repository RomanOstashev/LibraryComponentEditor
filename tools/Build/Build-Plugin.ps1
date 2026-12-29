#requires -Version 5.1
[CmdletBinding()]
param([string]$Dotnet = 'dotnet', [string]$NativeCacheDirectory)

$ErrorActionPreference = 'Stop'
$project = Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'src/LibraryComponentEditor/LibraryComponentEditor.csproj'
& $Dotnet build $project -c Release
if ($LASTEXITCODE -ne 0) { throw "Plugin build failed ($LASTEXITCODE); tests were not run." }
& "$PSScriptRoot/Build-ManifoldNative.ps1" -Output (Join-Path (Split-Path -Parent $project) "bin/Release/net48") -CacheDirectory $NativeCacheDirectory
