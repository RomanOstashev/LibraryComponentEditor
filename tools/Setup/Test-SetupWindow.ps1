#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][string]$SetupPath, [Parameter(Mandatory)][string]$SdkZip, [Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()
# The real installer is exercised offline. Even if that mode regresses, the child
# PowerShell cannot contact the vendor through WebClient; it has only a local dead proxy.
[Net.WebRequest]::DefaultWebProxy = [Net.WebProxy]::new('http://127.0.0.1:1', $false)
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class SetupWindowTestNative {
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr window, uint command);
}
'@

$assembly = [Reflection.Assembly]::LoadFile((Resolve-Path -LiteralPath $SetupPath).ProviderPath)
$flags = [Reflection.BindingFlags]'Static, NonPublic'
$icon = $assembly.GetType('LibraryComponentEditor.Setup.SetupBrand').GetMethod('LoadIcon', $flags).Invoke($null, @())
$exeIcon = [Drawing.Icon]::ExtractAssociatedIcon((Resolve-Path -LiteralPath $SetupPath).ProviderPath)
if (-not $icon -or -not $exeIcon) { throw 'Missing Setup logo.' }
[IO.Directory]::CreateDirectory($TestDirectory) | Out-Null
New-Item -ItemType File -Path (Join-Path $TestDirectory 'Renga.exe') | Out-Null
$ctor = $assembly.GetType('LibraryComponentEditor.Setup.SetupWindow').GetConstructor(
    [Reflection.BindingFlags]'Instance, NonPublic', $null, [type[]]@([Drawing.Icon]), $null)
function Invoke-InstallAndObserveNotice($Window, $Install, [string]$ExpectedTitle, [string]$ExpectedMessage) {
    $result = @{ Seen = $false; Error = $null }
    $ownerHandle = $Window.Handle
    $timer = [Windows.Forms.Timer]::new()
    $timer.Interval = 50
    $onTick = {
        foreach ($candidate in @([Windows.Forms.Application]::OpenForms)) {
            if ($candidate.Handle -eq $ownerHandle -or $result.Seen) { continue }
            $result.Seen = $true
            try {
                if ([SetupWindowTestNative]::GetWindow($candidate.Handle, 4) -ne $ownerHandle -or
                    -not $candidate.TopMost -or $candidate.ShowInTaskbar -or -not $candidate.Icon -or
                    $candidate.StartPosition -ne [Windows.Forms.FormStartPosition]::CenterParent) {
                    throw 'Installer notice is not an owned, branded TopMost modal.'
                }
                $contents = @($candidate.Controls | ForEach-Object { $_.Controls })
                if (-not ($contents | Where-Object { $_ -is [Windows.Forms.PictureBox] -and $_.Image }) -or
                    -not ($contents | Where-Object { $_ -is [Windows.Forms.Label] -and $_.Text.Contains($ExpectedMessage) }) -or
                    $candidate.Text -cne $ExpectedTitle) {
                    throw 'Unexpected installer notice title, message or visual branding.'
                }
                if ($Install.Enabled) { throw 'Install button enabled while its notice is open.' }
            } catch {
                $result.Error = $_.Exception.Message
            } finally {
                $candidate.DialogResult = [Windows.Forms.DialogResult]::OK
                $candidate.Close()
            }
        }
    }.GetNewClosure()
    $timer.add_Tick($onTick)
    $elapsed = [Diagnostics.Stopwatch]::StartNew()
    try {
        $timer.Start()
        $Install.PerformClick()
        do {
            [Windows.Forms.Application]::DoEvents()
            if ($elapsed.Elapsed.TotalSeconds -ge 35) { throw 'Installer notice was not completed in time.' }
            Start-Sleep -Milliseconds 15
        } until ($result.Seen -and ($Window.IsDisposed -or $Install.Enabled))
        if ($result.Error) { throw $result.Error }
    } finally {
        $timer.Stop()
        $timer.Dispose()
    }
}

$window = $ctor.Invoke(@($icon))
try {
    $window.Show()
    [Windows.Forms.Application]::DoEvents()
    function Control([string]$Name) {
        $matches = $window.Controls.Find($Name, $true)
        if ($matches.Count -ne 1) { throw "Missing or duplicate Setup control $Name." }
        $matches[0]
    }

    $location = Control 'RengaLocation'
    $archive = Control 'SdkArchive'
    $online = Control 'OnlineMode'
    $offline = Control 'OfflineMode'
    $install = Control 'Install'
    $url = Control 'SdkDownloadUrl'
    $location.Text = $TestDirectory
    if (-not $window.Icon -or $offline.Checked -or -not $online.Checked -or $archive.Enabled -or -not $install.Enabled) {
        throw 'Initial online selection or install guard is incorrect.'
    }
    foreach ($caption in @($window.Text, $online.Text, $offline.Text)) {
        if (-not $caption.Contains(' - ') -or $caption.Contains([string][char]0x2014)) {
            throw 'Setup captions must use the approved ordinary hyphen.'
        }
    }
    $github = Control 'RepositoryLink'
    if (-not $github.Enabled -or -not $github.Image -or $github.Tag -cne 'https://github.com/RomanOstashev/LibraryComponentEditor') {
        throw 'GitHub repository link or logo is missing.'
    }
    $expectedUrl = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../Build/RengaSdkPins.txt') -TotalCount 1
    if (-not $url.ReadOnly -or $url.Text -cne $expectedUrl) { throw 'Online destination differs from the SDK manifest.' }
    $offline.Checked = $true
    if ($online.Checked -or -not $archive.Enabled -or $install.Enabled) { throw 'Offline selection did not restore the archive requirement.' }
    $online.Checked = $true
    if ($offline.Checked -or $archive.Enabled -or -not $install.Enabled) { throw 'Online selection did not update controls.' }
    $offline.Checked = $true
    if ($online.Checked -or -not $archive.Enabled -or $install.Enabled) { throw 'Offline selection did not restore the archive requirement.' }
    $archive.Text = Join-Path $TestDirectory 'local SDK.zip'
    if (-not $install.Enabled) { throw 'Offline mode with a selected archive did not enable installation.' }
    (Control 'Cancel').PerformClick()
    [Windows.Forms.Application]::DoEvents()
    if (Test-Path -LiteralPath (Join-Path $TestDirectory 'Plugins')) { throw 'Closing the setup altered the installation directory.' }
    Write-Output 'Setup: mode selection, SDK URL, GitHub link, branding and cancellation; PASS'

    # Reopen the same installation after Cancel. Exercise actual buttons, worker and notices,
    # first in the invalid archive branch, then using a real local SDK and successful publication.
    $window.Dispose()
    $window = $ctor.Invoke(@($icon))
    $window.Show()
    [Windows.Forms.Application]::DoEvents()
    $location = Control 'RengaLocation'
    $archive = Control 'SdkArchive'
    $offline = Control 'OfflineMode'
    $install = Control 'Install'
    $location.Text = $TestDirectory
    $offline.Checked = $true
    $archive.Text = Join-Path $TestDirectory 'missing.zip'
    $exitCode = $window.GetType().GetProperty('ExitCode', [Reflection.BindingFlags]'Instance, NonPublic')
    Invoke-InstallAndObserveNotice $window $install 'Ошибка установки' 'архив Renga SDK не найден'
    if ($exitCode.GetValue($window, $null) -ne 1 -or $window.IsDisposed -or
        (Test-Path -LiteralPath (Join-Path $TestDirectory 'Plugins'))) {
        throw 'Error notice did not preserve the old state and reopen the controls.'
    }
    Write-Output 'Setup: actual GUI offline installation error and owned notice; PASS'

    $archive.Text = $SdkZip
    Invoke-InstallAndObserveNotice $window $install 'Установка завершена' 'Плагин установлен. Перезапустите Renga. Откройте проект и запустите LCE.'
    if ($exitCode.GetValue($window, $null) -ne 0 -or -not $window.IsDisposed -or
        -not (Test-Path -LiteralPath (Join-Path $TestDirectory 'Plugins/LibraryComponentEditor/LibraryComponentEditor.dll'))) {
        throw 'Actual GUI install did not publish the plugin and close the window.'
    }
    Write-Output 'Setup: actual GUI offline installation and owned success notice; PASS'
} finally {
    $window.Dispose()
    $icon.Dispose()
    $exeIcon.Dispose()
}
