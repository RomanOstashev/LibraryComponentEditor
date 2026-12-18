#requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Output,
    [Parameter(Mandatory)][string]$Package,
    [Parameter(Mandatory)][string]$Deps
)

$ErrorActionPreference = 'Stop'
$tools = Split-Path -Parent $PSScriptRoot
$repo = Split-Path -Parent $tools
[IO.Directory]::CreateDirectory($package) | Out-Null
$retiredNotice = Join-Path $package 'Renga.Icons.LICENSE.txt'
if (Test-Path -LiteralPath $retiredNotice) { Remove-Item -LiteralPath $retiredNotice -Force }
$sourceDirectories = @{ output = $output; repo = $repo }
$packageFiles = Get-Content -LiteralPath "$tools/Setup/PackageFiles.txt"
foreach ($entry in $packageFiles) {
    $source, $file = $entry -split '/', 2
    Copy-Item -LiteralPath (Join-Path $sourceDirectories[$source] $file) -Destination $package -Force
}
$runtimeFiles = $packageFiles | Where-Object { $_ -like 'output/*' } | ForEach-Object { [IO.Path]::GetFileName($_) }
$sourceEditor = Join-Path $package 'SourceEditor'
if (Test-Path -LiteralPath $sourceEditor) { Remove-Item -LiteralPath $sourceEditor -Recurse -Force }
[IO.Directory]::CreateDirectory($sourceEditor) | Out-Null
Get-ChildItem -LiteralPath $output -Filter '*.dll' -File |
    Where-Object { $_.Name -notin $runtimeFiles -and -not (Test-Path -LiteralPath (Join-Path $deps $_.Name)) } |
    Copy-Item -Destination $sourceEditor
Copy-Item -LiteralPath "$repo/third-party/SourceEditor.NOTICES.txt" -Destination $sourceEditor
$luaParser = Join-Path $package 'LuaParser'
if (Test-Path -LiteralPath $luaParser) { Remove-Item -LiteralPath $luaParser -Recurse -Force }
Copy-Item -LiteralPath "$output/LuaParser" -Destination $luaParser -Recurse
