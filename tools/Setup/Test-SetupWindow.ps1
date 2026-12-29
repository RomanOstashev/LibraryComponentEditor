#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][string]$SetupPath, [Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()

$assembly = [Reflection.Assembly]::LoadFile((Resolve-Path -LiteralPath $SetupPath).ProviderPath)
$flags = [Reflection.BindingFlags]'Static, NonPublic'
$icon = $assembly.GetType('LibraryComponentEditor.Setup.SetupBrand').GetMethod('LoadIcon', $flags).Invoke($null, @())
$exeIcon = [Drawing.Icon]::ExtractAssociatedIcon((Resolve-Path -LiteralPath $SetupPath).ProviderPath)
if (-not $icon -or -not $exeIcon) { throw 'Missing Setup logo.' }
[IO.Directory]::CreateDirectory($TestDirectory) | Out-Null
New-Item -ItemType File -Path (Join-Path $TestDirectory 'Renga.exe') | Out-Null
$ctor = $assembly.GetType('LibraryComponentEditor.Setup.SetupWindow').GetConstructor(
    [Reflection.BindingFlags]'Instance, NonPublic', $null, [type[]]@([Drawing.Icon]), $null)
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
} finally {
    $window.Dispose()
    $icon.Dispose()
    $exeIcon.Dispose()
}
