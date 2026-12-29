# The test and benchmark use the same isolated copy of the public native recipe.
# The explicit inventory is independent of the production hash implementation.
function Copy-NativeCacheFixture([string]$Repository, [string]$Destination) {
    foreach ($path in @('tools/Build', 'third-party', 'src/LibraryComponentEditor.Native')) {
        [IO.Directory]::CreateDirectory((Join-Path $Destination $path)) | Out-Null
    }
    foreach ($path in @(
        'tools/Build/ManifoldPin.txt', 'tools/Build/Build-ManifoldNative.ps1',
        'tools/Build/Get-NativeBuildKey.ps1', 'tools/Build/NativeCache.ps1',
        'third-party/Manifold.LICENSE.txt', 'third-party/Manifold.THIRD-PARTY-NOTICES.txt'
    )) { Copy-Item -LiteralPath (Join-Path $Repository $path) -Destination (Join-Path $Destination $path) }
    Copy-Item -Path "$Repository/src/LibraryComponentEditor.Native/*" -Destination "$Destination/src/LibraryComponentEditor.Native" -Recurse
}
