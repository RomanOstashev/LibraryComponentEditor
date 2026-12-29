#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][string]$NativeCacheDirectory)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/NativeCache.ps1"
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$toolchain = Get-NativeToolchain
$key = Get-NativeRecipeHash $repo $toolchain.Identity
if (-not (Test-NativeCache $NativeCacheDirectory $key)) { throw 'Benchmark requires the verified cache from the current native build.' }

# All edits are in a disposable copy of public source files. Never mutate the
# checkout, original cache, installed package or proprietary SDK.
$work = Join-Path ([IO.Path]::GetTempPath()) ('lce-bench-' + [guid]::NewGuid().ToString('N'))
$fixture = Join-Path $work 'r'
$cache = Join-Path $work 'cache'
$buildWork = Join-Path $work 'w'
$output = Join-Path $work 'out'
try {
    foreach ($path in @('tools/Build', 'third-party', 'src/LibraryComponentEditor.Native', 'src/LibraryComponentEditor')) {
        [IO.Directory]::CreateDirectory((Join-Path $fixture $path)) | Out-Null
    }
    foreach ($path in @(
        'tools/Build/ManifoldPin.txt', 'tools/Build/Build-ManifoldNative.ps1',
        'tools/Build/Get-NativeBuildKey.ps1', 'tools/Build/NativeCache.ps1',
        'third-party/Manifold.LICENSE.txt', 'third-party/Manifold.THIRD-PARTY-NOTICES.txt',
        'src/LibraryComponentEditor/Plugin.cs'
    )) { Copy-Item -LiteralPath (Join-Path $repo $path) -Destination (Join-Path $fixture $path) }
    Copy-Item -Path "$repo/src/LibraryComponentEditor.Native/*" -Destination "$fixture/src/LibraryComponentEditor.Native" -Recurse
    [IO.Directory]::CreateDirectory($cache) | Out-Null
    [IO.Directory]::CreateDirectory($buildWork) | Out-Null
    foreach ($name in 'LceBooleanNative.dll', 'manifest.json') {
        Copy-Item -LiteralPath (Join-Path $NativeCacheDirectory $name) -Destination $cache
    }

    $builder = Join-Path $fixture 'tools/Build/Build-ManifoldNative.ps1'
    Add-Content -LiteralPath (Join-Path $fixture 'src/LibraryComponentEditor/Plugin.cs') '// benchmark: editor-only change'
    if ((Get-NativeRecipeHash $fixture $toolchain.Identity) -cne $key) { throw 'C# edit changed the native key.' }
    $clock = [Diagnostics.Stopwatch]::StartNew()
    & $builder -Output $output -WorkDirectory $buildWork -CacheDirectory $cache
    $warm = $clock.Elapsed.TotalSeconds
    $nativeDll = Join-Path $output 'LceBooleanNative.dll'
    if (-not (Test-NativeCache $cache $key) -or
        (Get-FileHash -LiteralPath $nativeDll).Hash -cne (Get-FileHash -LiteralPath (Join-Path $NativeCacheDirectory 'LceBooleanNative.dll')).Hash) {
        throw 'C# edit did not reuse the verified binary.'
    }
    Write-Output ("Benchmark: C# edit, verified warm hit, {0:N2}s." -f $warm)

    Add-Content -LiteralPath (Join-Path $fixture 'src/LibraryComponentEditor.Native/Boolean.cpp') '// benchmark: native source change'
    $changed = Get-NativeRecipeHash $fixture $toolchain.Identity
    if ($changed -ceq $key -or (Test-NativeCache $cache $changed)) { throw 'Native edit did not invalidate cache.' }
    Remove-Item -LiteralPath $nativeDll -Force
    $clock.Restart()
    & $builder -Output $output -WorkDirectory $buildWork -CacheDirectory $cache
    $cold = $clock.Elapsed.TotalSeconds
    if (-not (Test-NativeCache $cache $changed) -or
        (Get-FileHash -LiteralPath $nativeDll).Hash -cne (Get-FileHash -LiteralPath (Join-Path $cache 'LceBooleanNative.dll')).Hash) {
        throw 'Native edit did not produce a verified rebuilt library.'
    }
    Write-Output ("Benchmark: native edit, verified cold rebuild, {0:N2}s." -f $cold)
    if (-not (Test-NativeCache $NativeCacheDirectory $key)) { throw 'Benchmark changed the original cache.' }
} finally {
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
}
