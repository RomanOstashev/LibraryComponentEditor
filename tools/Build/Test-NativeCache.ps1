#requires -Version 5.1
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/NativeCache.ps1"

function Assert($condition, [string]$message) {
    if (-not $condition) { throw $message }
}

$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$work = Join-Path ([IO.Path]::GetTempPath()) ('lce-native-cache-test-' + [guid]::NewGuid().ToString('N'))
$fixture = Join-Path $work 'repo'
$cache = Join-Path $work 'cache'
try {
    foreach ($path in @('tools/Build', 'third-party', 'src/LibraryComponentEditor.Native')) {
        [IO.Directory]::CreateDirectory((Join-Path $fixture $path)) | Out-Null
    }
    foreach ($path in @(
        'tools/Build/ManifoldPin.txt', 'tools/Build/Build-ManifoldNative.ps1',
        'tools/Build/Get-NativeBuildKey.ps1', 'tools/Build/NativeCache.ps1',
        'third-party/Manifold.LICENSE.txt', 'third-party/Manifold.THIRD-PARTY-NOTICES.txt'
    )) { Copy-Item -LiteralPath (Join-Path $repo $path) -Destination (Join-Path $fixture $path) }
    Copy-Item -Path "$repo/src/LibraryComponentEditor.Native/*" -Destination "$fixture/src/LibraryComponentEditor.Native" -Recurse
    $key = Get-NativeRecipeHash $fixture 'toolchain-A'
    Assert ($key -ceq (Get-NativeRecipeHash $fixture 'toolchain-A')) 'An identical recipe yielded a different cache key.'
    Assert ($key -cne (Get-NativeRecipeHash $fixture 'toolchain-B')) 'Toolchain change did not invalidate the cache key.'
    $csharp = Join-Path $fixture 'src/EditorOnly.cs'
    Set-Content -LiteralPath $csharp 'editor-only change'
    Assert ($key -ceq (Get-NativeRecipeHash $fixture 'toolchain-A')) 'Unrelated C# code invalidated the native cache key.'
    $native = Join-Path $fixture 'src/LibraryComponentEditor.Native/Boolean.cpp'
    Add-Content -LiteralPath $native '// changed implementation'
    $changed = Get-NativeRecipeHash $fixture 'toolchain-A'
    Assert ($changed -cne $key) 'Native source change did not invalidate cache key.'
    Copy-Item -LiteralPath "$repo/src/LibraryComponentEditor.Native/Boolean.cpp" -Destination $native -Force
    Assert ($key -ceq (Get-NativeRecipeHash $fixture 'toolchain-A')) 'Restoring the source did not restore the key.'
    Add-Content -LiteralPath (Join-Path $fixture 'tools/Build/ManifoldPin.txt') 'changed-pin'
    Assert ($key -cne (Get-NativeRecipeHash $fixture 'toolchain-A')) 'Manifold pin change did not invalidate cache key.'

    $dll = Join-Path $work 'dummy.dll'
    [IO.File]::WriteAllBytes($dll, [byte[]]@(1, 2, 3, 4))
    Assert (-not (Test-NativeCache $cache $key)) 'Empty cache reported a hit.'
    Save-NativeCache $cache $key $dll
    Assert (Test-NativeCache $cache $key) 'Verified result did not produce a cache hit.'
    Assert (-not (Test-NativeCache $cache $changed)) 'Stale cache was accepted after changing native sources.'
    [IO.File]::WriteAllBytes((Join-Path $cache 'LceBooleanNative.dll'), [byte[]]@(1, 2, 3, 5))
    Assert (-not (Test-NativeCache $cache $key)) 'Corrupted DLL was accepted.'
    Save-NativeCache $cache $key $dll
    Set-Content -LiteralPath (Join-Path $cache 'manifest.json') 'not-json'
    Assert (-not (Test-NativeCache $cache $key)) 'Corrupt manifest was accepted.'
    @{ key = @($key, 'unexpected'); sha256 = (Get-FileHash -LiteralPath (Join-Path $cache 'LceBooleanNative.dll')).Hash } |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $cache 'manifest.json') -Encoding UTF8
    Assert (-not (Test-NativeCache $cache $key)) 'Invalid array-valued manifest key was accepted.'
    Assert ((Get-ChildItem -LiteralPath $cache -File).Count -eq 2) 'The cache must contain only native DLL and manifest.'
    Write-Output 'Native cache checks: key, source pin, compiler, C# hit, corrupt DLL/manifest passed.'
} finally {
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
}
