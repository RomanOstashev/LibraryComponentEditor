function Test-Cone($editor, [string]$json, [string]$lua) {
    $originalLua = [IO.File]::ReadAllText($lua)
    $source = '-- Cone fixture: keep neighbor' + [Environment]::NewLine + 'local placement_1 = Placement3D(Point3D(0, 0, 20), Vector3D(0, 0, 1), Vector3D(1, 0, 0))' + [Environment]::NewLine
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $folder = [IO.Path]::GetDirectoryName($json)
    $palette = $editor.FindName('ModelingTools')
    $button = $palette.FindName('CreateConeButton')
    $card = $editor.FindName('ModelingDraft')
    $tree = $editor.FindName('Constructions')
    $scene = $editor.FindName('Scene')
    $draft = $scene.FindName('DraftGeometry')
    $accepted = $scene.FindName('AcceptedGeometry')
    $draftEdges = $scene.FindName('DraftEdges')
    $selectedEdges = $scene.FindName('SelectedEdges')
    $regularEdges = $scene.FindName('AcceptedEdges')
    $selectScene = $editor.GetType().GetMethod('SelectSceneBody', $flags)

    try {
        [IO.File]::WriteAllText($lua, $source)
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not open cone fixture.'
        Assert ($button.IsEnabled -and $button.ToolTip -ceq 'Конус (Ctrl+Shift+N)') 'Cone tool unavailable.'
        Assert-ActionIcon $button 'ConeActionIcon' 22
        Invoke-LceShortcut $editor $editor.FindName('Constructions') N "Control, Shift"
        $radius = Get-ModelingField $editor $card 0
        $height = Get-ModelingField $editor $card 1
        Assert ($radius.DataContext.Label -ceq 'Радиус' -and $height.DataContext.Label -ceq 'Высота' -and
            $radius.Text -ceq '100' -and $height.Text -ceq '100' -and
            $card.FindName('Fields').Items.Count -eq 3 -and (Get-ModelingPlacementChoice $editor $card).SelectedItem.Name -ceq 'Глобальные координаты') 'Cone has wrong default fields.'
        Assert ($null -ne $draft.Content -and $draftEdges.Points.Count -eq 136) 'Cone draft has no rim and apex selection guides.'
        $height.Text = '0'
        Assert (-not $draft.Content -and $draftEdges.Points.Count -eq 0 -and
            [IO.File]::ReadAllText($lua) -ceq $source) 'Zero cone height changed the model or left guides.'
        $height.Text = '120'
        $radius.Text = '30'
        Select-ModelingPlacement $editor $card 'placement_1'
        $bounds = $draft.Content.Bounds
        Assert ([Math]::Abs($bounds.Z - 20) -lt 1e-8 -and [Math]::Abs($bounds.SizeZ - 120) -lt 1e-8) 'Cone base or height incorrect.'
        $positions = $draft.Content.Geometry.Positions
        $base = [Windows.Media.Media3D.Point3D]::new(0, 0, 20)
        $tip = [Windows.Media.Media3D.Point3D]::new(0, 0, 140)
        Assert ($positions.Contains($base) -and $positions.Contains($tip)) 'Cone has no base center or apex at the expected points.'
        Invoke-ModelingKey (Get-ModelingField $editor $card 1) Enter
        $saved = [IO.File]::ReadAllText($lua)
        Assert ($saved.Contains('CreateRightCircularCone(30, 120, placement_1)') -and
            $saved.Contains('AddSolid(cone_1)') -and $saved.Contains('-- Cone fixture: keep neighbor') -and
            $accepted.Content.Children.Count -eq 1) 'Cone did not publish the correct STDL call.'
        Assert (($tree.Items | Where-Object Caption -ceq 'Конус').Caption -ceq 'Конус' -and $selectedEdges.Points.Count -eq 136) 'Cone tree row or selected outline missing.'
        $editor.UpdateLayout()
        $item = $tree.ItemContainerGenerator.ContainerFromItem(($tree.Items | Where-Object Caption -ceq 'Конус'))
        $icon = Find-ModelingVisual $item {
            param($element)
            $element -is [Windows.Controls.Image] -and $element.Name -eq 'ToolIcon'
        }
        Assert ($icon.Source -eq $button.Content.Source) 'Cone tree and toolbar do not share the icon.'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $source) 'Undo did not remove the cone.'
        Click-ModelingButton $editor.FindName('RedoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $saved) 'Redo did not restore cone.'
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not reopen the cone.'
        $row = $tree.Items | Where-Object Caption -ceq 'Конус'
        [void]$selectScene.Invoke($editor, @($row.Node.Id))
        Assert ($card.IsVisible -and $draftEdges.Points.Count -eq 136 -and
            (Get-ModelingField $editor $card 1).Text -ceq '120' -and (Get-ModelingPlacementChoice $editor $card).SelectedItem.Name -ceq 'placement_1') 'Cone selection or reopening lost its height, placement or outline.'
        [void]$selectScene.Invoke($editor, [object[]]@(,$null))
        Assert ($draftEdges.Points.Count -eq 0 -and $selectedEdges.Points.Count -eq 0 -and $regularEdges.Points.Count -eq 128 -and
            [IO.File]::ReadAllText($lua) -ceq $saved) 'Unselected cone shows fictitious meridians or selection changed Lua.'

        # Correct port normals: base center snap and sloped surface, no top face.
        $src = $editor.FindName('SourcesPane')
        $shape = $src.GetType().GetMethod('GetWorkingBody', $flags).Invoke($src, @($row.Node.Id))
        $previewType = $editor.GetType().Assembly.GetType('LibraryComponentEditor.ModelingWorkspace.PrimitivePreview')
        $surfaceAt = $previewType.GetMethod('PortSurfaceAt', [Reflection.BindingFlags]'Static, NonPublic')
        $baseHit = [Windows.Media.Media3D.Point3D]::new(10, 0, 20)
        $surface = $surfaceAt.Invoke($null, @($shape, $baseHit, $true))
        Assert ($surface.Item1 -eq $base -and $surface.Item2 -eq [Windows.Media.Media3D.Vector3D]::new(0, 0, -1)) 'Cone base snap or outward normal incorrect.'
        $sideHit = [Windows.Media.Media3D.Point3D]::new(15, 0, 80)
        $surface = $surfaceAt.Invoke($null, @($shape, $sideHit, $true))
        $expectedNormal = [Windows.Media.Media3D.Vector3D]::new(120, 0, 30)
        $expectedNormal.Normalize()
        Assert ($surface.Item1 -eq $sideHit -and ($surface.Item2 - $expectedNormal).Length -lt 1e-8) 'Cone side incorrectly treated as a planar or cylindrical face.'
        Assert ($null -eq $surfaceAt.Invoke($null, @($shape, $tip, $true))) 'Apex was incorrectly treated as a top face.'

        # The same cone remains 120 mm high after a real STDL rotation.
        Select-ModelingNode $editor $tree 'cone_1'
        Click-ModelingButton $palette.FindName('RotateButton')
        $card.FindName('AxisPreset').SelectedIndex = 1
        $angle = Get-ModelingField $editor $card 0
        Set-ModelingInput $angle '90'
        Click-ModelingButton $card.FindName('ApplyButton')
        $rotated = [IO.File]::ReadAllText($lua)
        Assert ($rotated.Contains(':Rotate(Axis3D(Point3D(0, 0, 0), Vector3D(0, 1, 0)), math.rad(90))')) 'Cone rotation uses wrong STDL call.'
        Assert ((Invoke-TestStyleTemplateOpen $editor $folder) -and $accepted.Content.Children.Count -eq 1) 'Could not reopen rotated cone.'
        $positions = $accepted.Content.Children[0].Geometry.Positions
        $rotatedBase = [Windows.Media.Media3D.Point3D]::new(20, 0, 0)
        $rotatedTip = [Windows.Media.Media3D.Point3D]::new(140, 0, 0)
        Assert ($positions.Contains($rotatedBase) -and $positions.Contains($rotatedTip) -and
            [Math]::Abs(($rotatedTip - $rotatedBase).Length - 120) -lt 1e-8) 'Rotating cone changed its axis length or base.'
        # A non-axial rotation introduces floating-point noise in the inverse
        # transform; it must not fabricate a normal at the rendered apex.
        $arbitrary = @'
local cone_1 = CreateRightCircularCone(30, 120, Placement3D(Point3D(22, 0, 20), Vector3D(0, 0, 1), Vector3D(1, 0, 0))):Rotate(Axis3D(Point3D(0, 0, 0), Vector3D(0, 1, 0)), math.rad(30))
local g = ModelGeometry()
g:AddSolid(cone_1)
Style.SetDetailedGeometry(g)
'@
        [IO.File]::WriteAllText($lua, $arbitrary)
        Assert ((Invoke-TestStyleTemplateOpen $editor $folder) -and $accepted.Content.Children.Count -eq 1) 'Could not load arbitrarily rotated cone.'
        $row = $tree.Items | Where-Object Caption -ceq 'Конус'
        $rotation = $row.Inputs | Where-Object Caption -ceq 'Поворот'
        $shape = $src.GetType().GetMethod('GetWorkingBody', $flags).Invoke($src, @($rotation.Node.Id))
        $positions = $accepted.Content.Children[0].Geometry.Positions
        $rotatedTip = $positions[$positions.Count - 1]
        Assert ($null -eq $surfaceAt.Invoke($null, @($shape, $rotatedTip, $true))) 'Arbitrarily rotated apex acquired a fictitious normal.'
        $rimPoint = $positions[0]
        $rotatedSide = [Windows.Media.Media3D.Point3D]::new(
            ($rimPoint.X + $rotatedTip.X) / 2, ($rimPoint.Y + $rotatedTip.Y) / 2, ($rimPoint.Z + $rotatedTip.Z) / 2)
        $surface = $surfaceAt.Invoke($null, @($shape, $rotatedSide, $true))
        Assert ($null -ne $surface -and $surface.Item1 -eq $rotatedSide) "A valid rotated cone side lost its port surface (surface=$surface, hit=$rotatedSide)."

        $boolean = @'
local a = CreateBlock(200, 200, 200)
local b = CreateRightCircularCone(30, 120, Placement3D(Point3D(0, 0, 20), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))
local cut = Subtract(a, b)
local g = ModelGeometry()
g:AddSolid(cut)
Style.SetDetailedGeometry(g)
'@
        [IO.File]::WriteAllText($lua, $boolean)
        Assert ((Invoke-TestStyleTemplateOpen $editor $folder) -and $accepted.Content.Children.Count -eq 1) 'Native cone subtraction did not produce a result.'
        $volume = Get-BooleanMeshVolume $accepted.Content.Children[0]
        $removed = 8000000 - $volume
        $expected = [Math]::PI * 30 * 30 * 120 / 3
        Assert ([Math]::Abs($removed - $expected) / $expected -lt 0.01) 'Cone Boolean cavity has the wrong volume.'
    } finally {
        [IO.File]::WriteAllText($lua, $originalLua)
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not restore template after cone checks.'
    }
}
