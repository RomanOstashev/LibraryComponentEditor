#requires -Version 5.1
param([Parameter(Mandatory)][string]$PluginDirectory)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework
[Reflection.Assembly]::LoadFrom((Join-Path $PluginDirectory 'LibraryComponentEditor.dll')) | Out-Null

$notice = 'Renga.Icons.LICENSE.txt'
$expectedLicense = Get-FileHash -LiteralPath (Join-Path $PSScriptRoot "../third-party/$notice")
$installedLicense = Get-FileHash -LiteralPath (Join-Path $PluginDirectory $notice)
if ($expectedLicense.Hash -ne $installedLicense.Hash) { throw "Installed license differs from $notice." }

$iconRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../src/LibraryComponentEditor/Resources/Icons')).ProviderPath
$icons = @(Get-ChildItem -LiteralPath $iconRoot -Recurse -Filter '*.png' -File)
if ($icons.Count -eq 0) { throw 'No source icons found.' }
foreach ($icon in $icons) {
    $name = $icon.FullName.Substring($iconRoot.Length + 1).Replace('\', '/')
    $uri = [Uri]::new("/LibraryComponentEditor;component/Resources/Icons/$name", [UriKind]::Relative)
    $resource = [Windows.Application]::GetResourceStream($uri)
    if ($null -eq $resource) { throw "Missing WPF resource: $name" }
    $stream = $resource.Stream
    try {
        $embedded = Get-FileHash -InputStream $stream
        $original = Get-FileHash -LiteralPath $icon.FullName
        if ($embedded.Hash -ne $original.Hash) { throw "Embedded icon differs from $name." }
    } finally {
        $stream.Dispose()
    }
}
Write-Output "Verified $($icons.Count) installed WPF icon resources and their license."
