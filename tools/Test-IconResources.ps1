#requires -Version 5.1
param([Parameter(Mandatory)][string]$PluginDirectory)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework
[Reflection.Assembly]::LoadFrom((Join-Path $PluginDirectory 'LibraryComponentEditor.dll')) | Out-Null

$notice = 'Obra.Icons.LICENSE.txt'
$expectedLicense = Get-FileHash -LiteralPath (Join-Path $PSScriptRoot "../third-party/$notice")
$installedLicense = Get-FileHash -LiteralPath (Join-Path $PluginDirectory $notice)
if ($expectedLicense.Hash -ne $installedLicense.Hash) { throw "Installed license differs from $notice." }

$resourceRoot = '/LibraryComponentEditor;component/Resources/Icons'
$uri = [Uri]::new("$resourceRoot/ActionIcons.xaml", [UriKind]::Relative)
$icons = [Windows.Application]::LoadComponent($uri)
$actionIcons = 'Add', 'Copy', 'Edit', 'Delete', 'Save', 'Open', 'Fit', 'Block', 'Apply', 'Cancel' |
    ForEach-Object { "${_}ActionIcon" }
$treeIcons = 'ConstructionPlacementIcon', 'ConstructionCodeIcon', 'ConstructionParameterDeclarationIcon', 'ConstructionParameterUseIcon'
foreach ($key in ($actionIcons + $treeIcons + 'CollapseTreeIcon' + 'ExpandTreeIcon' + 'VisibleObjectIcon' + 'HiddenObjectIcon' + 'MixedObjectIcon' + 'UndoModelingIcon' + 'RedoModelingIcon' + 'SettingsIcon' + 'ExportActionIcon')) {
    $icon = $icons[$key]
    if ($icon -isnot [Windows.Media.DrawingImage] -or $icon.Width -ne 24 -or $icon.Height -ne 24) {
        throw "Missing or incorrectly sized installed drawing: $key."
    }
}

$logo = [Windows.Application]::GetResourceStream([Uri]::new("$resourceRoot/LceLogo.png", [UriKind]::Relative))
if ($null -eq $logo) { throw 'Missing LceLogo.png.' }
try {
    $embedded = Get-FileHash -InputStream $logo.Stream
    $original = Get-FileHash -LiteralPath (Join-Path $PSScriptRoot '../src/LibraryComponentEditor/Resources/Icons/LceLogo.png')
    if ($embedded.Hash -ne $original.Hash) { throw 'Embedded logo differs from LceLogo.png.' }
} finally {
    $logo.Stream.Dispose()
}
Write-Output 'Verified the vector icons, LCE logo, and Obra license in the installed plugin.'
