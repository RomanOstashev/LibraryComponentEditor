#requires -Version 5.1
param([Parameter(Mandatory)][string]$PluginDirectory)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework
[Reflection.Assembly]::LoadFrom((Join-Path $PluginDirectory 'LibraryComponentEditor.dll')) | Out-Null

$notice = 'Obra.Icons.LICENSE.txt'
$expectedLicense = Get-FileHash -LiteralPath (Join-Path $PSScriptRoot "../third-party/$notice")
$installedLicense = Get-FileHash -LiteralPath (Join-Path $PluginDirectory $notice)
if ($expectedLicense.Hash -ne $installedLicense.Hash) { throw "Installed license differs from $notice." }

foreach ($notice in @('Manifold.LICENSE.txt','Manifold.THIRD-PARTY-NOTICES.txt')) {
    if ((Get-FileHash -LiteralPath (Join-Path $PSScriptRoot "../third-party/$notice")).Hash -ne
        (Get-FileHash -LiteralPath (Join-Path $PluginDirectory $notice)).Hash) { throw "Installed license differs from $notice." }
}
if (-not (Test-Path -LiteralPath (Join-Path $PluginDirectory 'LceBooleanNative.dll') -PathType Leaf)) {
    throw 'Missing Manifold native DLL.'
}

$resourceRoot = '/LibraryComponentEditor;component/Resources/Icons'
$uri = [Uri]::new("$resourceRoot/ActionIcons.xaml", [UriKind]::Relative)
$icons = [Windows.Application]::LoadComponent($uri)
$actionIcons = 'Add', 'Copy', 'Edit', 'Delete', 'Save', 'Open', 'Fit', 'Block', 'Sphere', 'Cone', 'Pyramid', 'Prism', 'Subtract', 'Unite', 'Intersect', 'Apply', 'Cancel' |
    ForEach-Object { "${_}ActionIcon" }
$treeIcons = 'ConstructionPlacementIcon', 'ConstructionCodeIcon', 'ConstructionParameterDeclarationIcon', 'ConstructionParameterUseIcon', 'OperandLinkIcon',
    'CollapseTreeIcon', 'ExpandTreeIcon', 'VisibleObjectIcon', 'HiddenObjectIcon', 'MixedObjectIcon'
foreach ($key in ($actionIcons + $treeIcons + 'UndoModelingIcon' + 'RedoModelingIcon' + 'SettingsIcon' + 'ExportActionIcon')) {
    $icon = $icons[$key]
    if ($icon -isnot [Windows.Media.DrawingImage] -or $icon.Width -ne 24 -or $icon.Height -ne 24) {
        throw "Missing or incorrectly sized installed drawing: $key."
    }
}

# Only the visible outer contour: the rear half of the cone base is hidden.
$coneStroke = $icons['ConeActionIcon'].Drawing.Children | Where-Object { $_.Pen -ne $null }
$conePath = $coneStroke.Geometry.GetFlattenedPathGeometry()
if ($conePath.Figures.Count -ne 1 -or -not $conePath.Figures[0].IsClosed) {
    throw 'Cone icon must use one closed visible outline, without a rear base arc.'
}

# The prism extrusion is vertical, matching the cylinder tool.
$prismDrawing = $icons['PrismActionIcon'].Drawing.Children | Where-Object { $_.Pen -ne $null }
$prismPath = $prismDrawing.Geometry.GetFlattenedPathGeometry()
$verticalEdges = 0
foreach ($figure in $prismPath.Figures) {
    $previous = $figure.StartPoint
    foreach ($segment in $figure.Segments) {
        $points = if ($segment -is [Windows.Media.PolyLineSegment]) { $segment.Points } else { @($segment.Point) }
        foreach ($point in $points) {
            if ([Math]::Abs($point.X - $previous.X) -lt 0.001 -and
                [Math]::Abs([Math]::Abs($point.Y - $previous.Y) - 10) -lt 0.001) { $verticalEdges++ }
            $previous = $point
        }
    }
}
if ($verticalEdges -ne 3) { throw 'Prism icon must have three vertical extrusion edges.' }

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
