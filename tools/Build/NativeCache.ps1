# The CI cache contains only LCE's public native DLL and its manifest.
# Never add SDK files, .deps, installed plugins, or an entire build directory.
function Get-NativeRecipeHash([string]$Repository, [string]$Toolchain) {
    $inputs = @(
        'tools/Build/ManifoldPin.txt'
        'tools/Build/Build-ManifoldNative.ps1'
        'tools/Build/Get-NativeBuildKey.ps1'
        'tools/Build/NativeCache.ps1'
        'third-party/Manifold.LICENSE.txt'
        'third-party/Manifold.THIRD-PARTY-NOTICES.txt'
    )
    $prefix = [IO.Path]::GetFullPath($Repository).TrimEnd([char[]]@('\', '/')) + [IO.Path]::DirectorySeparatorChar
    $inputs += Get-ChildItem -LiteralPath (Join-Path $Repository 'src/LibraryComponentEditor.Native') -Recurse -File |
        ForEach-Object { $_.FullName.Substring($prefix.Length).Replace('\', '/') }
    $recipe = @("toolchain:$Toolchain")
    foreach ($path in ($inputs | Sort-Object -Unique)) {
        $hash = (Get-FileHash -LiteralPath (Join-Path $Repository $path) -Algorithm SHA256).Hash
        $recipe += "${path}:$hash"
    }
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $bytes = [Text.Encoding]::UTF8.GetBytes(($recipe -join "`n"))
        return ([BitConverter]::ToString($sha.ComputeHash($bytes))).Replace('-', '').ToLowerInvariant()
    } finally { $sha.Dispose() }
}

function Get-NativeToolchainId {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
    $vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -format json
    if ($LASTEXITCODE -ne 0) { throw 'Cannot identify the Visual Studio C++ toolchain.' }
    $installations = ConvertFrom-Json -InputObject ($vs -join "`n")
    $installation = @($installations)[0]
    if (-not $installation.installationPath) { throw 'Visual Studio C++ tools were not found.' }
    $vc = (Get-Content -LiteralPath (Join-Path $installation.installationPath 'VC/Auxiliary/Build/Microsoft.VCToolsVersion.default.txt') -Raw).Trim()
    $cl = Join-Path $installation.installationPath "VC/Tools/MSVC/$vc/bin/Hostx64/x64/cl.exe"
    $compiler = (Get-Item -LiteralPath $cl).VersionInfo.FileVersion
    $cmake = & cmake --version
    if ($LASTEXITCODE -ne 0 -or -not $cmake) { throw 'Cannot identify CMake.' }
    $sdkRoots = Get-ChildItem -LiteralPath (Join-Path ${env:ProgramFiles(x86)} 'Windows Kits/10/Include') -Directory |
        Select-Object -ExpandProperty Name | Sort-Object
    return (@(
        'Windows-x64-Release-VisualStudio17'
        $env:ImageOS
        $env:ImageVersion
        $installation.installationVersion
        $vc
        $compiler
        $cmake[0]
        ($sdkRoots -join ',')
    ) -join '|')
}

function Test-NativeCache([string]$Directory, [string]$Key) {
    $dll = Join-Path $Directory 'LceBooleanNative.dll'
    $manifestPath = Join-Path $Directory 'manifest.json'
    if (-not (Test-Path -LiteralPath $dll -PathType Leaf) -or
        -not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) { return $false }
    try {
        $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
        return $manifest.key -is [string] -and $manifest.sha256 -is [string] -and
            $manifest.key -ceq $Key -and
            $manifest.sha256 -ceq (Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash
    } catch { return $false }
}

function Save-NativeCache([string]$Directory, [string]$Key, [string]$Dll) {
    [IO.Directory]::CreateDirectory($Directory) | Out-Null
    $cachedDll = Join-Path $Directory 'LceBooleanNative.dll'
    Copy-Item -LiteralPath $Dll -Destination $cachedDll -Force
    @{ key = $Key; sha256 = (Get-FileHash -LiteralPath $cachedDll -Algorithm SHA256).Hash } |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Directory 'manifest.json') -Encoding UTF8
}
