# The official SDK is a test dependency, never installed, cached or included in artifacts.
function Get-StdlTestSdkPin([ValidateSet('4.3','4.4')][string]$Version) {
    switch ($Version) {
        '4.3' { return '139c1bc1dd15923c0052ed1adf6777e7dfdf4051befc22d8ef7d682a29737726' }
        '4.4' { return '8841a312e713a006f17a09a379f9768bd20a88d9d44740ed3ed971aa5ca7faef' }
    }
}

function Test-StdlTestSdkArchive([string]$Path, [ValidateSet('4.3','4.4')][string]$Version) {
    try {
        if (-not (Test-Path -LiteralPath $Path -PathType Leaf -ErrorAction Stop)) { return $false }
        return (Get-FileHash -LiteralPath $Path -Algorithm SHA256 -ErrorAction Stop).Hash -eq (Get-StdlTestSdkPin $Version)
    } catch { return $false }
}

function Save-StdlTestSdkArchive([string]$Directory, [ValidateSet('4.3','4.4')][string]$Version) {
    [IO.Directory]::CreateDirectory($Directory) | Out-Null
    $archive = Join-Path $Directory "RengaSTDLSDK-$Version.zip"
    if (Test-StdlTestSdkArchive $archive $Version) { return $archive }
    $staging = "$archive.$([guid]::NewGuid().ToString('N')).download"
    $ProgressPreference = 'SilentlyContinue'
    try {
        Invoke-WebRequest "https://dl.rengabim.com/previous_versions/sdk/RengaSTDLSDK-$Version.zip" -UseBasicParsing -OutFile $staging
        if (-not (Test-StdlTestSdkArchive $staging $Version)) {
            throw "Unexpected Renga STDL SDK $Version archive."
        }
        Move-Item -LiteralPath $staging -Destination $archive -Force
        return $archive
    } finally {
        if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Force }
    }
}

function Get-TestRstBuilder([string]$folder, [ValidateSet('4.3','4.4')][string]$version = '4.4') {
    $archive = $null
    if ($env:LCE_STDL_TEST_SDK_DIRECTORY) {
        $prefetched = Join-Path $env:LCE_STDL_TEST_SDK_DIRECTORY "RengaSTDLSDK-$version.zip"
        if (Test-StdlTestSdkArchive $prefetched $version) {
            $archive = $prefetched
            Write-Host "STDL SDK ${version}: verified prefetched archive."
        } else {
            Write-Host "STDL SDK ${version}: no valid prefetched archive; downloading from the official source."
        }
    }
    if (-not $archive) { $archive = Save-StdlTestSdkArchive $folder $version }
    # Recheck the archive immediately before extraction, including the fallback path.
    if (-not (Test-StdlTestSdkArchive $archive $version)) { throw "Unexpected Renga STDL SDK $version archive." }
    $sdk = Join-Path $folder "STDL SDK $version"
    # Extract the entire pinned SDK, without Expand-Archive's per-entry
    # PowerShell overhead. No overwrite of an existing extracted SDK.
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory($archive, $sdk)
    return [IO.Path]::GetFullPath((Join-Path $sdk 'RstBuilder/RstBuilder.exe'))
}
