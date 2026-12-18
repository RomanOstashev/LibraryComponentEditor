#requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet('Formulas', 'Modeling', 'Placement', 'Transforms')]
    [string]$Scenario,
    [string]$SdkDirectory
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -ne 'Desktop' -or -not [Environment]::Is64BitProcess) {
    throw 'Run this script with 64-bit Windows PowerShell 5.1 (powershell.exe).'
}

$dotnet = (Get-Command dotnet.exe -CommandType Application).Source
$sdks = & $dotnet --list-sdks
if ($LASTEXITCODE -ne 0 -or -not $sdks) { throw 'A .NET SDK is required; see CONTRIBUTING.md.' }
$repo = Split-Path -Parent $PSScriptRoot
$deps = Join-Path $repo '.deps'
$project = Join-Path $repo 'src/LibraryComponentEditor'
[IO.Directory]::CreateDirectory($deps) | Out-Null
try {
    $lock = [IO.File]::Open((Join-Path $deps 'quick-check.lock'), 'OpenOrCreate', 'ReadWrite', 'None')
} catch [IO.IOException] {
    throw 'Cannot lock this checkout for a quick check. Wait for the other quick check to finish.'
}

$clock = [Diagnostics.Stopwatch]::StartNew()
try {
    & "$PSScriptRoot/Prepare-PluginDependencies.ps1" -Destination $deps -SdkDirectory $SdkDirectory -Reuse
    Write-Output ("Dependency preparation: {0:N1}s." -f $clock.Elapsed.TotalSeconds)

    $clock.Restart()
    & $dotnet build "$project/LibraryComponentEditor.csproj" -c Release
    if ($LASTEXITCODE -ne 0) { throw "Plugin build failed ($LASTEXITCODE); tests were not run." }
    Write-Output ("Incremental build (including restore): {0:N1}s." -f $clock.Elapsed.TotalSeconds)

    # Never stage or run an older artifact after a failed build.
    $package = Join-Path ([IO.Path]::GetTempPath()) ("LCE-check-" + [guid]::NewGuid().ToString('N'))
    $clock.Restart()
    & "$PSScriptRoot/Copy-PluginFiles.ps1" -Output "$project/bin/Release/net48" -Package $package -Deps $deps
    # Setup flattens SourceEditor into the installed plug-in directory.
    $sourceEditor = Join-Path $package 'SourceEditor'
    Get-ChildItem -LiteralPath $sourceEditor -File | Copy-Item -Destination $package
    Remove-Item -LiteralPath $sourceEditor -Recurse -Force
    foreach ($name in @('Renga.NET.PluginUtility.dll', 'Interop.Renga.dll')) {
        Copy-Item -LiteralPath (Join-Path $deps $name) -Destination $package
    }

    $dll = Join-Path $package 'LibraryComponentEditor.dll'
    $hash = (Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash
    Write-Output "Testing $dll (SHA256 $hash)."
    Write-Output ("Staging: {0:N1}s. Setup build and installation skipped." -f $clock.Elapsed.TotalSeconds)
    $clock.Restart()
    & "$PSHOME/powershell.exe" -NoProfile -STA -File "$PSScriptRoot/Test-EditorWindow.ps1" -PluginDirectory $package -Scenario $Scenario
    if ($LASTEXITCODE -ne 0) { throw "Scenario $Scenario failed ($LASTEXITCODE)." }
    Write-Output ("Scenario {0}: {1:N1}s." -f $Scenario, $clock.Elapsed.TotalSeconds)
} finally {
    try {
        if ($package -and (Test-Path -LiteralPath $package)) {
            Remove-Item -LiteralPath $package -Recurse -Force
        }
    } finally {
        $lock.Dispose()
    }
}
