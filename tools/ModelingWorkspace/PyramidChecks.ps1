function Test-Pyramid($editor, [string]$json, [string]$lua) {
    $originalLua = [IO.File]::ReadAllText($lua)
    $source = '-- Pyramid fixture: keep neighbor' + [Environment]::NewLine + 'local placement_1 = Placement3D(Point3D(0, 0, 20), Vector3D(0, 0, 1), Vector3D(1, 0, 0))' + [Environment]::NewLine
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $folder = [IO.Path]::GetDirectoryName($json)
    $palette = $editor.FindName('ModelingTools')
    $button = $palette.FindName('CreatePyramidButton')
    $card = $editor.FindName('ModelingDraft')
    $tree = $editor.FindName('Constructions')
    $scene = $editor.FindName('Scene')
    $draft = $scene.FindName('DraftGeometry')
    $accepted = $scene.FindName('AcceptedGeometry')
    $draftEdges = $scene.FindName('DraftEdges')
    $selectedEdges = $scene.FindName('SelectedEdges')
    $selectScene = $editor.GetType().GetMethod('SelectSceneBody', $flags)

    try {
        [IO.File]::WriteAllText($lua, $source)
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not open pyramid fixture.'
        Assert ($button.IsEnabled -and $button.ToolTip -ceq 'Пирамида (Ctrl+Shift+P)') 'Pyramid tool unavailable.'
        Assert-ActionIcon $button 'PyramidActionIcon' 22
        Invoke-LceShortcut $editor $editor.FindName('Constructions') P "Control, Shift"
        Assert (($card.FindName('Fields').Items.Label -join '|') -ceq 'Ширина|Глубина|Высота|Система координат') 'Pyramid fields incorrect.'
        $width = Get-ModelingField $editor $card 0
        $depth = Get-ModelingField $editor $card 1
        $height = Get-ModelingField $editor $card 2
        Assert ($width.Text -ceq '100' -and $depth.Text -ceq '100' -and $height.Text -ceq '100') 'Pyramid default values incorrect.'
        Assert ($draftEdges.Points.Count -eq 16) 'Pyramid must show its eight construction edges.'
        $width.Text = '120'
        $depth.Text = '80'
        $height.Text = '0'
        Assert (-not $draft.Content -and $draftEdges.Points.Count -eq 0 -and
            [IO.File]::ReadAllText($lua) -ceq $source) 'Zero height changed Lua or left invalid geometry.'
        $height.Text = '120'
        Select-ModelingPlacement $editor $card 'placement_1'
        $bounds = $draft.Content.Bounds
        Assert ($bounds.X -eq -60 -and $bounds.Y -eq -40 -and $bounds.Z -eq 20 -and
            $bounds.SizeX -eq 120 -and $bounds.SizeY -eq 80 -and $bounds.SizeZ -eq 120) 'Pyramid base or apex misplaced.'
        $corners = @(
            [Windows.Media.Media3D.Point3D]::new(-60, -40, 20),
            [Windows.Media.Media3D.Point3D]::new(60, -40, 20),
            [Windows.Media.Media3D.Point3D]::new(60, 40, 20),
            [Windows.Media.Media3D.Point3D]::new(-60, 40, 20))
        $tip = [Windows.Media.Media3D.Point3D]::new(0, 0, 140)
        $positions = $draft.Content.Geometry.Positions
        foreach ($corner in $corners) { Assert ($positions.Contains($corner)) 'Pyramid base vertex wrong.' }
        Assert ($positions.Contains($tip)) 'Pyramid apex wrong.'
        Invoke-ModelingKey (Get-ModelingField $editor $card 2) Enter
        $saved = [IO.File]::ReadAllText($lua)
        Assert ($saved.Contains('CreateRectangularPyramid(120, 80, 120, placement_1)') -and
            $saved.Contains('AddSolid(pyramid_1)') -and $saved.Contains('-- Pyramid fixture: keep neighbor') -and
            $accepted.Content.Children.Count -eq 1) 'Pyramid was not published through the correct STDL call.'
        Assert (($tree.Items | Where-Object Caption -ceq 'Пирамида').Caption -ceq 'Пирамида' -and $selectedEdges.Points.Count -eq 16) 'Pyramid tree row or selected outline missing.'
        $editor.UpdateLayout()
        $item = $tree.ItemContainerGenerator.ContainerFromItem(($tree.Items | Where-Object Caption -ceq 'Пирамида'))
        $icon = Find-ModelingVisual $item {
            param($element)
            $element -is [Windows.Controls.Image] -and $element.Name -eq 'ToolIcon'
        }
        Assert ($icon.Source -eq $button.Content.Source) 'Pyramid tree and palette do not share the icon.'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $source) 'Undo did not remove the pyramid.'
        Click-ModelingButton $editor.FindName('RedoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $saved) 'Redo did not restore the pyramid.'
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not reopen the pyramid.'
        $row = $tree.Items | Where-Object Caption -ceq 'Пирамида'
        [void]$selectScene.Invoke($editor, @($row.Node.Id))
        $height = Get-ModelingField $editor $card 2
        Assert ($card.IsVisible -and $height.Text -ceq '120' -and $draftEdges.Points.Count -eq 16) 'Pyramid did not reopen.'
        $height.Text = '180'
        $positions = $draft.Content.Geometry.Positions
        foreach ($corner in $corners) { Assert ($positions.Contains($corner)) 'Height edit moved the base.' }
        Assert ($positions.Contains([Windows.Media.Media3D.Point3D]::new(0, 0, 200))) 'Height edit did not move the apex.'
        Invoke-ModelingKey $height Enter
        $edited = [IO.File]::ReadAllText($lua)
        Assert ($edited.Contains('CreateRectangularPyramid(120, 80, 180, placement_1)')) 'Height edit changed unrelated arguments.'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $saved) 'Height change was not one undo step.'
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not reopen restored pyramid.'
        $row = $tree.Items | Where-Object Caption -ceq 'Пирамида'

        # Four planar faces and base use real face normals and centers, never the bounding box.
        $src = $editor.FindName('SourcesPane')
        $shape = $src.GetType().GetMethod('GetWorkingBody', $flags).Invoke($src, @($row.Node.Id))
        $previewType = $editor.GetType().Assembly.GetType('LibraryComponentEditor.ModelingWorkspace.PrimitivePreview')
        $surfaceAt = $previewType.GetMethod('PortSurfaceAt', [Reflection.BindingFlags]'Static, NonPublic')
        $base = $surfaceAt.Invoke($null, @($shape, [Windows.Media.Media3D.Point3D]::new(10, 0, 20), $true))
        Assert ($base.Item1 -eq [Windows.Media.Media3D.Point3D]::new(0, 0, 20) -and
            $base.Item2 -eq [Windows.Media.Media3D.Vector3D]::new(0, 0, -1)) 'Pyramid base snap incorrect.'
        $sideHit = [Windows.Media.Media3D.Point3D]::new(30, 0, 80)
        $surface = $surfaceAt.Invoke($null, @($shape, $sideHit, $false))
        $normal = [Windows.Media.Media3D.Vector3D]::new(120, 0, 60)
        $normal.Normalize()
        Assert ($surface.Item1 -eq $sideHit -and ($surface.Item2 - $normal).Length -lt 1e-8) 'Pyramid sloped-face normal incorrect.'
        $surface = $surfaceAt.Invoke($null, @($shape, $sideHit, $true))
        Assert (($surface.Item1 - [Windows.Media.Media3D.Point3D]::new(40, 0, 60)).Length -lt 1e-8) 'Pyramid side snap wrong.'
        Assert ($null -eq $surfaceAt.Invoke($null, @($shape, $tip, $true))) 'Pyramid apex treated as a face.'

        # Compare rotated asymmetric geometry against the same local dimensions.
        $rotated = @'
local p = CreateRectangularPyramid(120, 80, 120, Placement3D(Point3D(0, 0, 20), Vector3D(0, 0, 1), Vector3D(1, 0, 0))):Rotate(Axis3D(Point3D(0, 0, 0), Vector3D(0, 1, 0)), math.rad(90))
local g = ModelGeometry()
g:AddSolid(p)
Style.SetDetailedGeometry(g)
'@
        [IO.File]::WriteAllText($lua, $rotated)
        Assert ((Invoke-TestStyleTemplateOpen $editor $folder) -and $accepted.Content.Children.Count -eq 1) 'Rotated pyramid lost its preview.'
        $rotatedBounds = $accepted.Content.Children[0].Geometry.Bounds
        Assert ($rotatedBounds.X -eq 20 -and $rotatedBounds.SizeX -eq 120 -and
            $rotatedBounds.SizeY -eq 80 -and $rotatedBounds.Z -eq -60 -and $rotatedBounds.SizeZ -eq 120) 'Rotated pyramid bounds incorrect.'
        $row = $tree.Items | Where-Object Caption -ceq 'Пирамида'
        $rotation = $row.Inputs | Where-Object Caption -ceq 'Поворот'
        $shape = $src.GetType().GetMethod('GetWorkingBody', $flags).Invoke($src, @($rotation.Node.Id))
        $rotatedHit = [Windows.Media.Media3D.Point3D]::new(80, 0, -30)
        $surface = $surfaceAt.Invoke($null, @($shape, $rotatedHit, $false))
        $rotatedNormal = [Windows.Media.Media3D.Vector3D]::new(60, 0, -120)
        $rotatedNormal.Normalize()
        Assert ($surface.Item1 -eq $rotatedHit -and ($surface.Item2 - $rotatedNormal).Length -lt 1e-8) 'Rotated pyramid side normal incorrect.'


        # The closed indexed topology must survive a Boolean cavity.
        $boolean = @'
local a = CreateBlock(200, 200, 200)
local b = CreateRectangularPyramid(120, 80, 120, Placement3D(Point3D(0, 0, 20), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))
local cut = Subtract(a, b)
local g = ModelGeometry()
g:AddSolid(cut)
Style.SetDetailedGeometry(g)
'@
        [IO.File]::WriteAllText($lua, $boolean)
        Assert ((Invoke-TestStyleTemplateOpen $editor $folder) -and $accepted.Content.Children.Count -eq 1) 'Native pyramid subtraction failed.'
        $removed = 8000000 - (Get-BooleanMeshVolume $accepted.Content.Children[0])
        $expected = 120 * 80 * 120 / 3
        Assert ([Math]::Abs($removed - $expected) / $expected -lt 0.0001) 'Pyramid Boolean cavity has incorrect volume.'
    } finally {
        [IO.File]::WriteAllText($lua, $originalLua)
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not restore template after pyramid checks.'
    }
}
