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
    # Keep a process handle and drain both pipes concurrently. Start-Process
    # -Wait introduces roughly a second of overhead even for immediate failures.
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $setup
    $start.Arguments = $arguments -join ' '
    $start.WorkingDirectory = (Get-Location).ProviderPath
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $outputFile = $null
    $errorFile = $null
    $process = $null
    $clock = [Diagnostics.Stopwatch]::StartNew()
    try {
        # Capture the original bytes: subsequent scenarios inspect stderr for
        # the exact inactive backup warning, not just the exit code.
        $outputFile = [IO.File]::Create($out)
        $errorFile = [IO.File]::Create($err)
        $process = [Diagnostics.Process]::Start($start)
        $stdout = $process.StandardOutput.BaseStream.CopyToAsync($outputFile)
        $stderr = $process.StandardError.BaseStream.CopyToAsync($errorFile)
        $timedOut = -not $process.WaitForExit(120000)
        if ($timedOut) {
            if (-not $process.HasExited) { $process.Kill() }
            if (-not $process.WaitForExit(5000)) { throw "$Scenario timed out and Setup did not stop." }
        }
        if (-not [Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]@($stdout, $stderr), 5000)) {
            throw "$Scenario did not finish writing its output."
        }
        $exit = $process.ExitCode
    } finally {
        try {
            if ($process) {
                try {
                    if (-not $process.HasExited) { $process.Kill(); [void]$process.WaitForExit(5000) }
                } finally { $process.Dispose() }
            }
        } finally {
            if ($outputFile) { $outputFile.Dispose() }
            if ($errorFile) { $errorFile.Dispose() }
        }
    }

    if ($timedOut) { throw "$Scenario timed out. $(Get-Content -LiteralPath $err -Raw)" }
    # Program.Main returns 1 on a handled installation error, never a crash or timeout.
    $expected = if ($Success) { 0 } else { 1 }
    if ($exit -ne $expected) {
        throw "$Scenario failed, unexpected exit code $exit (expected $expected). $(Get-Content -LiteralPath $err -Raw)"
    }
    Write-Output ("Setup: {0}; exit {1}; PASS; {2:N2}s" -f $Scenario, $exit, $clock.Elapsed.TotalSeconds)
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
        $alias = Join-Path $probe 'archive alias'
        New-Item -ItemType Junction -Path $alias -Target (Target $root) | Out-Null
        try {
            Run-Setup $root (OfflineMode (Join-Path $alias 'selected SDK.zip')) $false 'reject archive through junction'
            Assert-Unchanged $root $withArchive
        } finally {
            [IO.Directory]::Delete($alias)
        }
        Remove-Item -LiteralPath $inside

        $targetAlias = Join-Path $probe 'Renga target alias'
        New-Item -ItemType Junction -Path $targetAlias -Target $root | Out-Null
        try {
            Run-Setup $targetAlias (OfflineMode $localSdk) $false 'reject installation target through junction'
            Assert-Unchanged $root $before
        } finally {
            [IO.Directory]::Delete($targetAlias)
        }

        $tempTarget = Join-Path $probe 'real temp'
        $tempAlias = Join-Path $probe 'temp alias'
        [IO.Directory]::CreateDirectory($tempTarget) | Out-Null
        New-Item -ItemType Junction -Path $tempAlias -Target $tempTarget | Out-Null
        $savedTemp = $env:TEMP
        $savedTmp = $env:TMP
        try {
            $env:TEMP = $tempAlias
            $env:TMP = $tempAlias
            Run-Setup $root (OfflineMode $localSdk) $false 'reject redirected temporary directory'
            Assert-Unchanged $root $before
        } finally {
            $env:TEMP = $savedTemp
            $env:TMP = $savedTmp
            [IO.Directory]::Delete($tempAlias)
        }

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

        # An existing unlocked file is not ours to delete, even when selected as the SDK.
        Copy-Item -LiteralPath $localSdk -Destination $lockPath
        try {
            Run-Setup $root (OfflineMode $lockPath) $false 'preserve existing SDK at installation lock path'
            if ((Snapshot $root) -cne $before) { throw 'Existing plugin changed while lock path was occupied.' }
            if ((Get-FileHash -LiteralPath $lockPath).Hash -cne $sdkFingerprint) {
                throw 'Installer changed the existing file at its lock path.'
            }
        } finally {
            Remove-Item -LiteralPath $lockPath -Force -ErrorAction SilentlyContinue
        }
        Assert-Unchanged $root $before

        [IO.File]::SetAttributes($sentinel, [IO.FileAttributes]::ReadOnly)
        $packageFile = Join-Path $package 'LibraryComponentEditor.dll'
        $originalAttributes = [IO.File]::GetAttributes($packageFile)
        $packageHash = (Get-FileHash -LiteralPath $packageFile).Hash
        $installTemp = Join-Path $probe 'readonly package temp'
        [IO.Directory]::CreateDirectory($installTemp) | Out-Null
        $savedTemp = $env:TEMP
        $savedTmp = $env:TMP
        try {
            $env:TEMP = $installTemp
            $env:TMP = $installTemp
            [IO.File]::SetAttributes($packageFile, ($originalAttributes -bor [IO.FileAttributes]::ReadOnly))
            Run-Setup $root (OfflineMode $localSdk) $true 'offline update with read-only package and obsolete file'
            $installedFile = Join-Path (Target $root) 'LibraryComponentEditor.dll'
            if (([IO.File]::GetAttributes($installedFile) -band [IO.FileAttributes]::ReadOnly) -ne 0) {
                throw 'Installed copy retained the source package read-only attribute.'
            }
            if (([IO.File]::GetAttributes($packageFile) -band [IO.FileAttributes]::ReadOnly) -eq 0 -or
                (Get-FileHash -LiteralPath $packageFile).Hash -cne $packageHash) {
                throw 'Installer modified the source package file.'
            }
            if (@(Get-ChildItem -LiteralPath $installTemp -Force -Directory).Count -ne 0) {
                throw 'Setup left a temporary directory after copying a read-only package.'
            }
        } finally {
            [IO.File]::SetAttributes($packageFile, $originalAttributes)
            $env:TEMP = $savedTemp
            $env:TMP = $savedTmp
        }
        Assert-Installed $root
        if (Test-Path -LiteralPath $sentinel) { throw 'Offline update did not replace obsolete installation.' }
        if ((Get-FileHash -LiteralPath $localSdk).Hash -cne $sdkFingerprint) { throw 'Offline installer modified the local SDK archive.' }
        # TypeLibConverter may generate platform timestamps/MVIDs on each install.
        foreach ($name in @('LibraryComponentEditor.dll', 'Renga.NET.PluginUtility.dll', 'LceBooleanNative.dll')) {
            $first = (Get-FileHash -LiteralPath (Join-Path (Target $root) $name)).Hash
            $second = (Get-FileHash -LiteralPath (Join-Path (Target $offlineRoot) $name)).Hash
            if ($first -cne $second) { throw "Offline installations differ in $name." }
        }
        # Refuse to traverse an obsolete backup's reparse point. Report the inactive GUID backup,
        # preserve the new installation and leave the directory outside Plugins unchanged.
        $external = Join-Path $probe 'external'
        [IO.Directory]::CreateDirectory($external) | Out-Null
        $externalFile = Join-Path $external 'outside.txt'
        [IO.File]::WriteAllText($externalFile, 'outside plugin')
        $externalHash = (Get-FileHash -LiteralPath $externalFile).Hash
        $junctionName = 'linked external'
        New-Item -ItemType Junction -Path (Join-Path (Target $root) $junctionName) -Target $external | Out-Null
        $plugins = Join-Path $root 'Plugins'
        try {
            Run-Setup $root (OfflineMode $localSdk) $true 'warn about backup that cannot be safely removed'
            if (-not (Test-Path -LiteralPath (Join-Path (Target $root) 'LibraryComponentEditor.dll'))) { throw 'New plugin not published.' }
            $leftovers = @(Get-ChildItem -LiteralPath $plugins -Force | Where-Object { $_.Name -ne $pluginName })
            if ($leftovers.Count -ne 1 -or $leftovers[0].Name -notmatch '^[a-f0-9]{32}$') { throw 'Expected an inactive GUID backup.' }
            $warning = Get-Content -LiteralPath (Join-Path $probe 'stderr.txt') -Raw
            if (-not $warning -or -not $warning.Contains($leftovers[0].FullName)) { throw 'Backup path missing from warning.' }
            if ((Get-FileHash -LiteralPath $externalFile).Hash -cne $externalHash) { throw 'Backup cleanup followed the junction.' }
        } finally {
            # Remove only the test link itself, in whichever directory it ended up.
            foreach ($directory in @(Get-ChildItem -LiteralPath $plugins -Directory)) {
                $link = Join-Path $directory.FullName $junctionName
                if ([IO.Directory]::Exists($link)) { [IO.Directory]::Delete($link) }
            }
            foreach ($backup in @(Get-ChildItem -LiteralPath $plugins -Directory | Where-Object { $_.Name -match '^[a-f0-9]{32}$' })) {
                Remove-Item -LiteralPath $backup.FullName -Recurse -Force
            }
        }
        Assert-Installed $root

        # Clearing ReadOnly through a hardlink would alter the same file outside the backup.
        # This fixture is in the fake Renga root (same volume as Plugins).
        $linkedOutside = Join-Path $root 'outside-hardlink.txt'
        [IO.File]::WriteAllText($linkedOutside, 'outside hardlink')
        $linkedHash = (Get-FileHash -LiteralPath $linkedOutside).Hash
        $linkedName = 'linked-readonly.txt'
        New-Item -ItemType HardLink -Path (Join-Path (Target $root) $linkedName) -Target $linkedOutside | Out-Null
        [IO.File]::SetAttributes($linkedOutside, [IO.FileAttributes]::ReadOnly)
        try {
            Run-Setup $root (OfflineMode $localSdk) $true 'warn without clearing read-only on an external hardlink'
            $leftovers = @(Get-ChildItem -LiteralPath $plugins -Force | Where-Object { $_.Name -ne $pluginName })
            if ($leftovers.Count -ne 1 -or $leftovers[0].Name -notmatch '^[a-f0-9]{32}$' -or
                -not ((Get-Content -LiteralPath (Join-Path $probe 'stderr.txt') -Raw).Contains($leftovers[0].FullName))) {
                throw 'Expected an inactive backup and actionable warning for a read-only hardlink.'
            }
            if (([IO.File]::GetAttributes($linkedOutside) -band [IO.FileAttributes]::ReadOnly) -eq 0 -or
                (Get-FileHash -LiteralPath $linkedOutside).Hash -cne $linkedHash) {
                throw 'Backup cleanup altered the external hardlink.'
            }
        } finally {
            # These are our two fixture links; changing the attribute here is intentional.
            [IO.File]::SetAttributes($linkedOutside, [IO.FileAttributes]::Normal)
            foreach ($backup in @(Get-ChildItem -LiteralPath $plugins -Directory | Where-Object { $_.Name -match '^[a-f0-9]{32}$' })) {
                Remove-Item -LiteralPath $backup.FullName -Recurse -Force
            }
            $leftLink = Join-Path (Target $root) $linkedName
            if (Test-Path -LiteralPath $leftLink) { Remove-Item -LiteralPath $leftLink -Force }
            Remove-Item -LiteralPath $linkedOutside -Force
        }
        Assert-Installed $root
    } finally {
        Remove-NetFirewallRule -DisplayName $ruleName
    }

    $uiScript = Join-Path $PSScriptRoot 'Test-SetupWindow.ps1'
    $uiRenga = Join-Path $probe 'GUI Renga'
    $uiArguments = @('-NoProfile', '-STA', '-File', ('"{0}"' -f $uiScript), '-SetupPath', ('"{0}"' -f $setup),
        '-SdkZip', ('"{0}"' -f $localSdk), '-TestDirectory', ('"{0}"' -f $uiRenga))
    # Keep the actual process handle until exit and drain both redirected pipes concurrently.
    # Start-Process -PassThru without -Wait may lose the handle needed for ExitCode.
    $startInfo = [Diagnostics.ProcessStartInfo]::new()
    $startInfo.FileName = Join-Path $PSHOME 'powershell.exe'
    $startInfo.Arguments = $uiArguments -join ' '
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $ui = [Diagnostics.Process]::Start($startInfo)
    try {
        $stdout = $ui.StandardOutput.ReadToEndAsync()
        $stderr = $ui.StandardError.ReadToEndAsync()
        $timedOut = -not $ui.WaitForExit(90000)
        if ($timedOut) {
            $ui.Kill()
            $ui.WaitForExit()
        }
        $output = $stdout.GetAwaiter().GetResult()
        $errors = $stderr.GetAwaiter().GetResult()
        if ($output) { Write-Output $output.TrimEnd() }
        if ($timedOut) { throw "Setup window check timed out. $errors" }
        $exit = $ui.ExitCode
        if ($exit -ne 0) { throw "Setup window checks failed (exit $exit). $errors" }
    } finally { $ui.Dispose() }
    Assert-Installed $uiRenga
} finally {
    Remove-Item -LiteralPath $probe -Recurse -Force -ErrorAction SilentlyContinue
}
