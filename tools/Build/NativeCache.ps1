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

function Get-NativeToolchain {
    # The cache must describe the very same instance/toolset that CMake will use,
    # including on a machine with side-by-side Visual Studio installations.
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
    $vs = & $vswhere -latest -products '*' -version '[17.0,18.0)' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -format json
    if ($LASTEXITCODE -ne 0) { throw 'Cannot identify the Visual Studio 2022 C++ toolchain.' }
    $installations = ConvertFrom-Json -InputObject ($vs -join "`n")
    $installation = @($installations)[0]
    if (-not $installation.installationPath) { throw 'Visual Studio 2022 C++ tools were not found.' }
    $vc = (Get-Content -LiteralPath (Join-Path $installation.installationPath 'VC/Auxiliary/Build/Microsoft.VCToolsVersion.default.txt') -Raw).Trim()
    $compilerRoot = Join-Path $installation.installationPath "VC/Tools/MSVC/$vc/bin/Hostx64/x64"
    $compiler = (Get-Item -LiteralPath (Join-Path $compilerRoot 'cl.exe')).VersionInfo.FileVersion
    $linker = (Get-Item -LiteralPath (Join-Path $compilerRoot 'link.exe')).VersionInfo.FileVersion
    $cmake = & cmake --version
    if ($LASTEXITCODE -ne 0 -or -not $cmake) { throw 'Cannot identify CMake.' }
    $sdkRoot = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits/10'
    $sdk = Get-ChildItem -LiteralPath (Join-Path $sdkRoot 'Include') -Directory |
        Where-Object { $_.Name -match '^10\.0\.\d+\.\d+$' -and
            (Test-Path -LiteralPath (Join-Path $sdkRoot "Lib/$($_.Name)/um/x64/kernel32.lib")) -and
            (Test-Path -LiteralPath (Join-Path $sdkRoot "Lib/$($_.Name)/ucrt/x64/ucrt.lib")) } |
        Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1 -ExpandProperty Name
    if (-not $sdk) { throw 'Complete Windows SDK x64 was not found.' }
    if ($env:CMAKE_TOOLCHAIN_FILE) { throw 'A custom CMake toolchain cannot use the verified native cache.' }
    $identity = (@(
        'Windows-x64-Release-VisualStudio17'
        $env:ImageOS
        $env:ImageVersion
        $installation.installationPath
        $installation.installationVersion
        $vc
        $compiler
        $linker
        $cmake[0]
        $sdk
        # Compiler/linker flags from the environment can change the binary.
        foreach ($name in 'CL', '_CL_', 'LINK', '_LINK_', 'CXXFLAGS', 'LDFLAGS') {
            "$name=$([Environment]::GetEnvironmentVariable($name))"
        }
    ) -join '|')
    return [pscustomobject]@{
        Identity = $identity
        GeneratorArguments = @('-G', 'Visual Studio 17 2022',
            '-A', "x64,version=$sdk", '-T', "v143,host=x64,version=$vc",
            "-DCMAKE_GENERATOR_INSTANCE=$($installation.installationPath)")
    }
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
