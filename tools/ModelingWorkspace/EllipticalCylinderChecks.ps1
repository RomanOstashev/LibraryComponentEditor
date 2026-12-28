function Get-CylinderBaseChoice($editor, $card, [string]$stage = '') {
    $editor.UpdateLayout()
    $table = $card.FindName('Fields')
    $row = $table.Items[0]
    Assert ($row.IsBaseSelector -and $row.Label -ceq 'Основание') "Base choice is not the first table parameter ($stage): card=$($card.IsVisible); tab=$($card.SelectedItem.Header); rows=$($table.Items.Label -join '|'); error=$($card.FindName('DraftError').Text)."
    $column = $table.Columns[1]
    $table.ScrollIntoView($row, $column)
    $editor.UpdateLayout()
    $cell = $column.GetCellContent($row)
    $choice = $cell.ContentTemplate.FindName('CylinderBaseChoice', $cell)
    Assert ($null -ne $choice -and $choice.IsVisible) 'The cylinder base selector is missing.'
    $valueCell = $choice
    while ($null -ne $valueCell -and $valueCell -isnot [Windows.Controls.DataGridCell]) {
        $valueCell = [Windows.Media.VisualTreeHelper]::GetParent($valueCell)
    }
    Assert ($choice.Style -eq $choice.FindResource('EntryTableComboBox') -and
        $choice.BorderThickness -eq [Windows.Thickness]::new(0) -and $choice.Margin -eq [Windows.Thickness]::new(0) -and
        $null -ne $valueCell -and $valueCell.BorderThickness -eq [Windows.Thickness]::new(0) -and
        [Math]::Abs($choice.ActualWidth - $valueCell.ActualWidth) -le 1 -and
        [Math]::Abs($choice.ActualHeight - $valueCell.ActualHeight) -le 1) 'The base selector is boxed inside the value cell.'

    return $choice
}

function Test-EllipticalCylinder($editor, [string]$json, [string]$lua) {
    $originalLua = [IO.File]::ReadAllText($lua)
    $originalJson = [IO.File]::ReadAllText($json)
    $source = '-- Elliptical cylinder fixture: keep neighbor' + [Environment]::NewLine + 'local placement_1 = Placement3D(Point3D(0, 0, 10), Vector3D(0, 0, 1), Vector3D(1, 0, 0))' + [Environment]::NewLine
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $folder = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $palette = $editor.FindName('ModelingTools')
    $button = $palette.FindName('CreateCylinderButton')
    $tree = $editor.FindName('Constructions')
    $card = $editor.FindName('ModelingDraft')
    $scene = $editor.FindName('Scene')
    $draft = $scene.FindName('DraftGeometry')
    $accepted = $scene.FindName('AcceptedGeometry')

    try {
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not open ellipse fixture.'
        $cylinderTools = @($palette.FindName('Tools').Children | Where-Object { $_.Tag -in @('CreateRightCircularCylinder', 'CreateRightEllipticalCylinder') })
        Assert ($cylinderTools.Count -eq 1 -and $cylinderTools[0] -eq $button -and $button.IsEnabled) 'A separate ellipse command was introduced.'
        Click-ModelingButton $button
        $choice = Get-CylinderBaseChoice $editor $card 'initial circle'
        Assert ($choice.SelectedIndex -eq 0 -and ($choice.Items.Content -join '|') -ceq 'Круг|Эллипс') 'Base selector does not default to circle.'
        $radius = Get-ModelingField $editor $card 0
        $radius.Text = '40'
        (Get-ModelingField $editor $card 1).Text = '120'
        $circleBounds = $draft.Content.Bounds
        $circleMesh = $draft.Content.Geometry
        $choice.SelectedIndex = 1
        $choice = Get-CylinderBaseChoice $editor $card 'new ellipse'
        Assert ($choice.SelectedIndex -eq 1 -and ($card.FindName('Fields').Items.Label -join '|') -ceq 'Основание|Полуось X|Полуось Y|Высота|Система координат') 'Ellipse did not replace radius with two semi-axes in the same card.'
        Assert ((Get-ModelingField $editor $card 0).Text -ceq '40' -and (Get-ModelingField $editor $card 1).Text -ceq '40' -and
            (Get-ModelingField $editor $card 2).Text -ceq '120') 'Switching to ellipse lost the prior radius or height.'
        $equal = $draft.Content.Geometry
        Assert ($draft.Content.Bounds -eq $circleBounds -and $equal.Positions.Count -eq $circleMesh.Positions.Count -and
            ($equal.Positions -join '|') -ceq ($circleMesh.Positions -join '|') -and
            ($equal.TriangleIndices -join '|') -ceq ($circleMesh.TriangleIndices -join '|')) 'Equal semi-axes differ from a circular cylinder.'
        $radiusY = Get-ModelingField $editor $card 1
        $radiusY.Text = '0'
        Assert (-not $draft.Content -and [IO.File]::ReadAllText($lua) -ceq $source) 'Zero semi-axis changed the source or produced geometry.'
        $radiusY.Text = '20'
        $bounds = $draft.Content.Bounds
        Assert ([Math]::Abs($bounds.SizeX - 80) -lt 1e-8 -and [Math]::Abs($bounds.SizeY - 40) -lt 1e-8 -and
            [Math]::Abs($bounds.SizeZ - 120) -lt 1e-8) 'Ellipse base is not 80 by 40 or height changed.'
        Select-ModelingPlacement $editor $card 'placement_1'
        Invoke-ModelingKey (Get-ModelingField $editor $card 2) Enter
        $saved = [IO.File]::ReadAllText($lua)
        Assert ($saved.Contains('CreateRightEllipticalCylinder(40, 20, 120, placement_1)') -and
            $saved.Contains('AddSolid(cylinder_1)') -and $saved.Contains('-- Elliptical cylinder fixture: keep neighbor') -and
            $accepted.Content.Children.Count -eq 1 -and ($tree.Items | Where-Object Caption -ceq 'Цилиндр').Caption -ceq 'Цилиндр') 'Ellipse generated wrong STDL or a different command.'
        $editor.UpdateLayout()
        $row = ($tree.Items | Where-Object Caption -ceq 'Цилиндр')
        $item = $tree.ItemContainerGenerator.ContainerFromItem($row)
        $icon = Find-ModelingVisual $item {
            param($element)
            $element -is [Windows.Controls.Image] -and $element.Name -eq 'ToolIcon'
        }
        Assert ($icon.Source -eq $button.Content.Source) 'Ellipse failed to reuse the cylinder icon.'
        $jsonBefore = [IO.File]::ReadAllText($json)
        $id = $row.Node.Id
        [void]$editor.GetType().GetMethod('SelectSceneBody', $flags).Invoke($editor, @($id))
        $choice = Get-CylinderBaseChoice $editor $card 'select saved ellipse'
        Assert ($choice.SelectedIndex -eq 1) 'Reopened ellipse incorrectly displays a circular base.'
        $choice.SelectedIndex = 0
        $round = [IO.File]::ReadAllText($lua)
        Assert ($round.Contains('CreateRightCircularCylinder(40, 120, placement_1)') -and
            ($tree.Items | Where-Object Caption -ceq 'Цилиндр').Node.Id -eq $id -and $tree.Items.Count -eq 2 -and
            [IO.File]::ReadAllText($json) -ceq $jsonBefore) 'Saved base conversion lost X radius, identity or changed the JSON.'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $saved) 'Undo did not restore the unequal ellipse in one step.'
        Click-ModelingButton $editor.FindName('RedoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $round) 'Redo did not restore circle.'
        Assert ($open.Invoke($editor, $folder)) 'Could not reopen circular cylinder.'
        [void]$editor.GetType().GetMethod('SelectSceneBody', $flags).Invoke($editor, @(($tree.Items | Where-Object Caption -ceq 'Цилиндр').Node.Id))
        (Get-CylinderBaseChoice $editor $card 'reopened circle').SelectedIndex = 1
        $equalSource = [IO.File]::ReadAllText($lua)
        Assert ($equalSource.Contains('CreateRightEllipticalCylinder(40, 40, 120') -and
            [IO.File]::ReadAllText($json) -ceq $jsonBefore) 'Saved circle to ellipse conversion did not inherit both radii.'

        # The curved wall has the gradient of the ellipse, not a circular normal.
        [IO.File]::WriteAllText($lua, $saved)
        Assert ($open.Invoke($editor, $folder)) 'Could not reopen unequal ellipse.'
        $row = ($tree.Items | Where-Object Caption -ceq 'Цилиндр')
        $src = $editor.FindName('SourcesPane')
        $shape = $src.GetType().GetMethod('GetWorkingBody', $flags).Invoke($src, @($row.Node.Id))
        $previewType = $editor.GetType().Assembly.GetType('LibraryComponentEditor.ModelingWorkspace.PrimitivePreview')
        $surfaceAt = $previewType.GetMethod('PortSurfaceAt', [Reflection.BindingFlags]'Static, NonPublic')
        $side = [Windows.Media.Media3D.Point3D]::new(40 / [Math]::Sqrt(2), 20 / [Math]::Sqrt(2), 70)
        $surface = $surfaceAt.Invoke($null, @($shape, $side, $true))
        $normal = [Windows.Media.Media3D.Vector3D]::new(1, 2, 0)
        $normal.Normalize()
        Assert ($null -ne $surface -and $surface.Item1 -eq $side -and ($surface.Item2 - $normal).Length -lt 1e-8) 'Elliptical side normal or snap incorrect.'

        $boolean = @'
local a = CreateBlock(200, 200, 200)
local b = CreateRightEllipticalCylinder(40, 20, 120, Placement3D(Point3D(0, 0, 10), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))
local cut = Subtract(a, b)
local g = ModelGeometry()
g:AddSolid(cut)
Style.SetDetailedGeometry(g)
'@
        [IO.File]::WriteAllText($lua, $boolean)
        Assert ($open.Invoke($editor, $folder) -and $accepted.Content.Children.Count -eq 1) 'Ellipse Boolean result missing.'
        $removed = 8000000 - (Get-BooleanMeshVolume $accepted.Content.Children[0])
        $expected = [Math]::PI * 40 * 20 * 120
        Assert ([Math]::Abs($removed - $expected) / $expected -lt 0.01) 'Ellipse Boolean cavity has incorrect volume.'
    } finally {
        [IO.File]::WriteAllText($lua, $originalLua)
        [IO.File]::WriteAllText($json, $originalJson)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore template after ellipse checks.'
    }
}
