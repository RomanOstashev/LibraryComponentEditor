#requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Output,
    [string]$WorkDirectory
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$pin = (Get-Content -LiteralPath "$PSScriptRoot/ManifoldPin.txt" -Raw).Trim() # Manifold v3.3.2
# Preserve both the normal incremental cache and the diagnostic probe's isolated,
# short paths (Windows build tools can have limited path lengths).
if ($WorkDirectory) {
    $source = Join-Path $WorkDirectory 'manifold'
    $build = Join-Path $WorkDirectory 'build'
} else {
    $WorkDirectory = Join-Path $repo '.deps'
    $source = Join-Path $WorkDirectory "manifold-$pin"
    $build = Join-Path $WorkDirectory 'manifold-native-build'
}
function Invoke-Checked([string]$Exe, [string[]]$Arguments) {
    & $Exe @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Exe failed ($LASTEXITCODE)." }
}
if (-not (Test-Path -LiteralPath "$source/.git")) {
    $staging = Join-Path $WorkDirectory ('manifold-' + [guid]::NewGuid().ToString('N'))
    try {
        Invoke-Checked git @('init', '--quiet', $staging)
        Invoke-Checked git @('-C', $staging, 'fetch', '--depth=1', 'https://github.com/elalish/manifold.git', $pin)
        Invoke-Checked git @('-C', $staging, 'checkout', '--quiet', '--detach', 'FETCH_HEAD')
        [IO.Directory]::Move($staging, $source)
    } finally { if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force } }
}
$actual = & git -C $source rev-parse HEAD
if ($LASTEXITCODE -ne 0 -or $actual -ne $pin) { throw 'Manifold source pin mismatch.' }
$changed = & git -C $source status --porcelain --untracked-files=all
if ($LASTEXITCODE -ne 0 -or $changed) { throw 'Manifold pinned source is not clean. Restore the verified checkout.' }
Invoke-Checked cmake @('-S', "$repo/src/LibraryComponentEditor.Native", '-B', $build, '-G', 'Visual Studio 17 2022', '-A', 'x64', "-DMANIFOLD_SOURCE_DIR=$source")
Invoke-Checked cmake @('--build', $build, '--config', 'Release', '--parallel', '2', '--target', 'LceBooleanNative')
[IO.Directory]::CreateDirectory($Output) | Out-Null
Copy-Item -LiteralPath "$build/Release/LceBooleanNative.dll" -Destination "$Output/LceBooleanNative.dll" -Force
if (((Get-Content -LiteralPath "$source/LICENSE" -Raw) -replace "`r`n", "`n") -cne ((Get-Content -LiteralPath "$repo/third-party/Manifold.LICENSE.txt" -Raw) -replace "`r`n", "`n")) {
    throw 'Manifold license differs from the upstream pinned notice.'
}
