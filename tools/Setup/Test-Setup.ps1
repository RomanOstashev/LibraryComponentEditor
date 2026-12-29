#requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$SetupPath,
    [Parameter(Mandatory)][string]$SdkZip,
    [Parameter(Mandatory)][string]$RengaRoot
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -ne 'Desktop' -or -not [Environment]::Is64BitProcess) {
    throw 'Run this script with 64-bit Windows PowerShell 5.1.'
}
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$setup = (Resolve-Path -LiteralPath $SetupPath).ProviderPath
$sdk = (Resolve-Path -LiteralPath $SdkZip).ProviderPath
$package = Split-Path -Parent $setup
$root = [IO.Path]::GetFullPath($RengaRoot)
if (Test-Path -LiteralPath $root) { throw "Expected a new test directory: $root" }
$probe = Join-Path ([IO.Path]::GetTempPath()) ('lce-setup-' + [guid]::NewGuid().ToString('N'))
$offlineRoot = Join-Path $probe 'offline Renga'
$localSdk = Join-Path $probe 'official SDK 2.51.zip'
$ruleName = 'LCE setup offline test ' + [guid]::NewGuid().ToString('N')
$pluginName = 'LibraryComponentEditor'
$utility = 'Net/Renga.NET.PluginUtility.dll'
$tlb = 'tlb/RengaCOMAPI.tlb'
$pins = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../Build/RengaSdkPins.txt')
$utilityHash = (($pins | Where-Object { $_ -like "$utility *" }) -split ' ', 2)[1]

function New-TestRenga([string]$Directory) {
    [IO.Directory]::CreateDirectory($Directory) | Out-Null
    New-Item -ItemType File -Path (Join-Path $Directory 'Renga.exe') | Out-Null
    if (Test-Path -LiteralPath (Join-Path $Directory 'Plugins')) { throw 'Unexpected Plugins directory.' }
}

function Run-Setup([string]$Directory, [string[]]$Mode, [bool]$Success, [string]$Scenario) {
    $out = Join-Path $probe 'stdout.txt'
    $err = Join-Path $probe 'stderr.txt'
    $arguments = @('--install', ('"{0}"' -f $Directory)) + $Mode
    $process = Start-Process -FilePath $setup -ArgumentList $arguments -Wait -PassThru -RedirectStandardOutput $out -RedirectStandardError $err
    try {
        $exit = $process.ExitCode
        if (($exit -eq 0) -ne $Success) {
            throw "$Scenario failed, unexpected exit code $exit. $(Get-Content -LiteralPath $err -Raw)"
        }
        Write-Output ("Setup: {0}; exit {1}; PASS" -f $Scenario, $exit)
    } finally { $process.Dispose() }
}

function OfflineMode([string]$Path) { @('--sdk-zip', ('"{0}"' -f $Path)) }
function Target([string]$Directory) { Join-Path (Join-Path $Directory 'Plugins') $pluginName }
function Snapshot([string]$Directory) {
    $target = Target $Directory
    if (-not (Test-Path -LiteralPath $target -PathType Container)) { throw "Plugin not installed: $target" }
    @(Get-ChildItem -LiteralPath $target -Recurse -File | Sort-Object FullName | ForEach-Object {
        $_.FullName.Substring($target.Length) + ':' + (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
    }) -join ';'
}
function Assert-Installed([string]$Directory) {
    $target = Target $Directory
    if ((Get-FileHash -LiteralPath (Join-Path $target 'Renga.NET.PluginUtility.dll')).Hash -ne $utilityHash) {
        throw 'Installed SDK utility does not match the manifest.'
    }
    foreach ($name in @('LibraryComponentEditor.dll', 'Interop.Renga.dll', 'LceBooleanNative.dll', 'LibraryComponentEditor.rndesc')) {
        if (-not (Test-Path -LiteralPath (Join-Path $target $name) -PathType Leaf)) { throw "Missing installed file $name." }
    }
    Assert-NoTemporaryFiles $Directory
}
function Assert-NoTemporaryFiles([string]$Directory) {
    $entries = @(Get-ChildItem -LiteralPath (Join-Path $Directory 'Plugins') -Force)
    if ($entries.Count -ne 1 -or $entries[0].Name -ne $pluginName) { throw 'Unexpected staging, backup or lock left in Plugins.' }
}
function Assert-Unchanged([string]$Directory, [string]$Expected) {
    if ((Snapshot $Directory) -cne $Expected) { throw 'Existing plugin changed after rejected installation.' }
    Assert-NoTemporaryFiles $Directory
}
function New-TestZip([string]$Path, [string[]]$Entries, [switch]$ValidTlb) {
    $archive = [IO.Compression.ZipFile]::Open($Path, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($name in $Entries) {
            $entry = $archive.CreateEntry($name)
            $stream = $entry.Open()
            try {
                if ($ValidTlb -and $name -eq $tlb) {
                    $official = [IO.Compression.ZipFile]::OpenRead($sdk)
                    try {
                        $sourceStream = $official.GetEntry($tlb).Open()
                        try { $sourceStream.CopyTo($stream) } finally { $sourceStream.Dispose() }
                    } finally { $official.Dispose() }
                } else { $stream.WriteByte(42) }
            } finally { $stream.Dispose() }
        }
    } finally { $archive.Dispose() }
}

[IO.Directory]::CreateDirectory($probe) | Out-Null
try {
    # Never distribute the SDK or its generated COM wrapper in the preview package.
    $forbidden = @(Get-ChildItem -LiteralPath $package -Recurse -File | Where-Object {
        $_.Name -in @('Renga.NET.PluginUtility.dll', 'RengaCOMAPI.tlb', 'Interop.Renga.dll') -or $_.Name -like 'RengaSDK*.zip'
    })
    if ($forbidden.Count) { throw "The preview package contains SDK files: $($forbidden.FullName)" }

    if (-not (Test-Path -LiteralPath (Join-Path $package "GitHub.Logo.NOTICE.txt") -PathType Leaf)) { throw "GitHub logo notice missing from Setup package." }

    New-TestRenga $root
    Run-Setup $root @('--online') $true 'online clean install'
    Assert-Installed $root

    New-TestRenga $offlineRoot
    Copy-Item -LiteralPath $sdk -Destination $localSdk
    $sdkFingerprint = (Get-FileHash -LiteralPath $localSdk).Hash
    $corrupt = Join-Path $probe 'corrupt.zip'
    [IO.File]::WriteAllText($corrupt, 'not a ZIP file')
    $missing = Join-Path $probe 'missing.zip'
    New-TestZip $missing @($utility)
    $wrong = Join-Path $probe 'wrong.zip'
    New-TestZip $wrong @($tlb, $utility)
    $missingUtility = Join-Path $probe 'missing-utility.zip'
    New-TestZip $missingUtility @($tlb) -ValidTlb
    $wrongUtility = Join-Path $probe 'wrong-utility.zip'
    New-TestZip $wrongUtility @($tlb, $utility) -ValidTlb
    $duplicate = Join-Path $probe 'duplicate.zip'
    New-TestZip $duplicate @($tlb, $tlb, $utility)

    # Scope the block to this exact Setup.exe on the temporary CI machine.
    # Prove the block with a rejected online attempt before exercising offline installation.
    New-NetFirewallRule -DisplayName $ruleName -Direction Outbound -Action Block -Program $setup -Profile Any -Enabled True | Out-Null
    try {
        $before = Snapshot $root
        Run-Setup $root @('--online') $false 'online with outbound traffic blocked'
        Assert-Unchanged $root $before

        Run-Setup $offlineRoot (OfflineMode $localSdk) $true 'offline clean install with outbound traffic blocked'
        Assert-Installed $offlineRoot

        $sentinel = Join-Path (Target $root) 'obsolete.txt'
        [IO.File]::WriteAllText($sentinel, 'previous installation')
        $before = Snapshot $root
        Run-Setup $root @() $false 'no explicit installation mode'
        Assert-Unchanged $root $before
        Run-Setup $root (OfflineMode '\\invalid-sdk-host\share\SDK.zip') $false 'reject network archive path'
        Assert-Unchanged $root $before
        foreach ($fixture in @($corrupt, $missing, $wrong, $missingUtility, $wrongUtility, $duplicate, (Join-Path $probe 'does-not-exist.zip'))) {
            Run-Setup $root (OfflineMode $fixture) $false ('reject ' + [IO.Path]::GetFileName($fixture))
            Assert-Unchanged $root $before
        }
        # An archive stored inside the old installation must not disappear as part of replacing it.
        $inside = Join-Path (Target $root) 'selected SDK.zip'
        Copy-Item -LiteralPath $localSdk -Destination $inside
        $withArchive = Snapshot $root
        Run-Setup $root (OfflineMode $inside) $false 'reject archive inside the installed plugin'
        Assert-Unchanged $root $withArchive
        Remove-Item -LiteralPath $inside

        # A concurrent installer holding the exclusive publication lock must not be overwritten.
        $lockPath = Join-Path (Join-Path $root 'Plugins') ($pluginName + '.install.lock')
        $lock = [IO.File]::Open($lockPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
        try {
            Run-Setup $root (OfflineMode $localSdk) $false 'reject occupied installation lock'
            if ((Snapshot $root) -cne $before) { throw 'Existing plugin changed while publication was locked.' }
        } finally {
            $lock.Dispose()
            Remove-Item -LiteralPath $lockPath -Force
        }
        Assert-Unchanged $root $before

        Run-Setup $root (OfflineMode $localSdk) $true 'offline update with outbound traffic blocked'
        Assert-Installed $root
        if (Test-Path -LiteralPath $sentinel) { throw 'Offline update did not replace obsolete installation.' }
        if ((Get-FileHash -LiteralPath $localSdk).Hash -cne $sdkFingerprint) { throw 'Offline installer modified the local SDK archive.' }
        # TypeLibConverter may generate platform timestamps/MVIDs on each install.
        foreach ($name in @('LibraryComponentEditor.dll', 'Renga.NET.PluginUtility.dll', 'LceBooleanNative.dll')) {
            $first = (Get-FileHash -LiteralPath (Join-Path (Target $root) $name)).Hash
            $second = (Get-FileHash -LiteralPath (Join-Path (Target $offlineRoot) $name)).Hash
            if ($first -cne $second) { throw "Offline installations differ in $name." }
        }
    } finally {
        Remove-NetFirewallRule -DisplayName $ruleName
    }

    $uiScript = Join-Path $PSScriptRoot 'Test-SetupWindow.ps1'
    & "$PSHOME/powershell.exe" -NoProfile -STA -File $uiScript -SetupPath $setup -TestDirectory (Join-Path $probe 'cancel Renga')
    if ($LASTEXITCODE -ne 0) { throw 'Setup window checks failed.' }
} finally {
    Remove-Item -LiteralPath $probe -Recurse -Force -ErrorAction SilentlyContinue
}
