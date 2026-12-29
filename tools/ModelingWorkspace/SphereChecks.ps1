function Test-Sphere($editor, [string]$json, [string]$lua) {
    $originalLua = [IO.File]::ReadAllText($lua)
    $source = '-- Sphere fixture: keep neighbor' + [Environment]::NewLine
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $folder = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $palette = $editor.FindName('ModelingTools')
    $button = $palette.FindName('CreateSphereButton')
    $card = $editor.FindName('ModelingDraft')
    $tree = $editor.FindName('Constructions')
    $scene = $editor.FindName('Scene')
    $preview = $scene.FindName('DraftGeometry')
    $accepted = $scene.FindName('AcceptedGeometry')

    try {
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not open the sphere fixture.'
        Assert ($button.IsEnabled -and $button.ToolTip -ceq 'Сфера (Ctrl+Shift+S)') 'Sphere tool unavailable.'
        Assert-ActionIcon $button 'SphereActionIcon' 22
        Invoke-LceShortcut $editor $editor.FindName('Constructions') S "Control, Shift"
        $radius = Get-ModelingField $editor $card 0
        Assert ($radius.DataContext.Label -ceq 'Радиус' -and $radius.Text -ceq '100' -and
            $card.FindName('Fields').Items.Count -eq 1) "Sphere default fields: label=$($radius.DataContext.Label), text=$($radius.Text), count=$($card.FindName('Fields').Items.Count)."
        Assert ($scene.FindName('DraftEdges').Points.Count -gt 0) 'New sphere draft has no selection contour.'
        Assert ($null -ne $preview.Content) "No sphere preview: $($card.FindName('DraftError').Text)."
        $bounds = $preview.Content.Bounds
        Assert ([Math]::Abs($bounds.Z + 100) -lt 1e-8 -and [Math]::Abs($bounds.SizeZ - 200) -lt 1e-8) "The default sphere is not centered: $bounds."
        $radius.Text = '0'
        Assert (-not $preview.Content -and [IO.File]::ReadAllText($lua) -ceq $source) 'Zero-radius sphere changed the model.'
        $radius.Text = '50'
        $center = Get-ModelingField $editor $card 3
        Assert ($card.SelectedItem.Header -ceq 'Центр' -and
            ($card.FindName('Fields').Items.Label -join '|') -ceq 'X центра|Y центра|Z центра') 'Sphere reused base-point labels.'
        $center.Text = '80'
        $bounds = $preview.Content.Bounds
        Assert ([Math]::Abs($bounds.Z - 30) -lt 1e-8 -and [Math]::Abs($bounds.SizeZ - 100) -lt 1e-8) 'Sphere draft bounds do not match R50 and center Z80.'
        Invoke-ModelingKey $center Enter
        $saved = [IO.File]::ReadAllText($lua)
        Assert ($saved.Contains('CreateSphere(50, Point3D(0, 0, 80))') -and $saved.Contains('AddSolid(sphere_1)') -and
            $saved.Contains('-- Sphere fixture: keep neighbor') -and $accepted.Content.Children.Count -eq 1) 'Sphere did not publish the correct STDL call.'
        $bounds = $accepted.Content.Bounds
        Assert ([Math]::Abs($bounds.Z - 30) -lt 1e-8 -and [Math]::Abs($bounds.Z + $bounds.SizeZ - 130) -lt 1e-8) 'Saved sphere bounds are incorrect.'
        Assert ($tree.Items[0].Caption -ceq 'Сфера' -and $scene.FindName('SelectedEdges').Points.Count -gt 0 -and
            $scene.FindName('AcceptedEdges').Points.Count -eq 0) 'Sphere selection guide or tree caption missing.'
        $editor.UpdateLayout()
        $item = $tree.ItemContainerGenerator.ContainerFromIndex(0)
        $icon = Find-ModelingVisual $item {
            param($element)
            $element -is [Windows.Controls.Image] -and $element.Name -eq 'ToolIcon'
        }
        Assert ($icon.Source -eq $button.Content.Source) 'Sphere tree and toolbar do not share the icon.'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $source) 'Undo did not remove the entire sphere.'
        Click-ModelingButton $editor.FindName('RedoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $saved) 'Redo did not restore the sphere.'
        Assert ($open.Invoke($editor, $folder)) 'Could not reopen the saved sphere.'
        $row = $tree.Items | Where-Object Caption -ceq 'Сфера'
        $selectScene = $editor.GetType().GetMethod('SelectSceneBody', $flags)
        $draftEdges = $scene.FindName('DraftEdges')
        $selectedEdges = $scene.FindName('SelectedEdges')
        $regularEdges = $scene.FindName('AcceptedEdges')
        [void]$selectScene.Invoke($editor, @($row.Node.Id))
        Assert ($card.IsVisible -and $null -ne $preview.Content -and
            $draftEdges.Points.Count -gt 0 -and $selectedEdges.Points.Count -eq 0 -and
            $draftEdges.Color -eq $selectedEdges.Color -and $accepted.Content.Children.Count -eq 0) 'Selecting a saved sphere in 3D lost its highlighted draft contour.'
        [void]$selectScene.Invoke($editor, [object[]]@(,$null))
        Assert (-not $preview.Content -and $draftEdges.Points.Count -eq 0 -and
            $selectedEdges.Points.Count -eq 0 -and $regularEdges.Points.Count -eq 0 -and
            $accepted.Content.Children.Count -eq 1 -and [IO.File]::ReadAllText($lua) -ceq $saved) 'Deselecting the sphere left guides or changed Lua.'
        [void]$editor.GetType().GetMethod('EditPrimitive', $flags).Invoke($editor, @($row.Node.Id))
        Assert ($draftEdges.Points.Count -gt 0) 'Opening the sphere card lost its contour.'
        Assert ((Get-ModelingField $editor $card 0).Text -ceq '50' -and
            (Get-ModelingField $editor $card 3).Text -ceq '80') 'Reopening lost the sphere dimensions.'
        Close-ModelingCard $editor $card

        # Intersect/subtract use a closed, indexed mesh; the curved surface also has
        # a radial port normal, not a box face or a fictitious planar center.
        $src = $editor.FindName('SourcesPane')
        $shape = $src.GetType().GetMethod('GetWorkingBody', $flags).Invoke($src, @($row.Node.Id))
        $previewType = $editor.GetType().Assembly.GetType('LibraryComponentEditor.ModelingWorkspace.PrimitivePreview')
        $method = $previewType.GetMethod('PortSurfaceAt', [Reflection.BindingFlags]'Static, NonPublic')
        $hit = [Windows.Media.Media3D.Point3D]::new(50, 0, 80)
        $surface = $method.Invoke($null, @($shape, $hit, $true))
        Assert ($null -ne $surface -and $surface.Item1 -eq $hit -and
            $surface.Item2 -eq [Windows.Media.Media3D.Vector3D]::new(1, 0, 0)) 'Sphere port surface did not retain the curved hit and radial normal.'
        $transformed = $saved.Replace('CreateSphere(50, Point3D(0, 0, 80))', 'CreateSphere(50, Point3D(0, 0, 80)):Shift(20, 0, 0)')
        [IO.File]::WriteAllText($lua, $transformed)
        Assert ($open.Invoke($editor, $folder)) 'Could not reopen the transformed sphere.'
        $row = $tree.Items | Where-Object Caption -ceq 'Сфера'
        $shiftRow = $row.Inputs | Where-Object Caption -ceq 'Перемещение'
        [void]$editor.GetType().GetMethod('EditPrimitive', $flags).Invoke($editor, @($shiftRow.Node.Id))
        Assert (($card.Items.Header -join '|') -ceq 'Параметры тела|Центр|Перемещение') 'The sphere center tab changed identity during a transform.'
        $card.SelectedIndex = 1
        Assert ($card.SelectedItem.Header -ceq 'Центр' -and (Get-ModelingField $editor $card 3).Text -ceq '80' -and
            [IO.File]::ReadAllText($lua) -ceq $transformed) 'Switching to the sphere center lost its value or changed Lua.'
        Close-ModelingCard $editor $card
        $boolean = @'
local a = CreateBlock(200, 200, 200)
local b = CreateSphere(50, Point3D(0, 0, 100))
local cut = Subtract(a, b)
local g = ModelGeometry()
g:AddSolid(cut)
Style.SetDetailedGeometry(g)
'@
        [IO.File]::WriteAllText($lua, $boolean)
        Assert ($open.Invoke($editor, $folder) -and $accepted.Content.Children.Count -eq 1) 'Native sphere subtraction did not produce a result.'
        $volume = Get-BooleanMeshVolume $accepted.Content.Children[0]
        $removed = 8000000 - $volume
        $expected = 4 * [Math]::PI * 50 * 50 * 50 / 3
        Assert ([Math]::Abs($removed - $expected) / $expected -lt 0.01) 'Sphere Boolean cavity has the wrong volume.'
    } finally {
        [IO.File]::WriteAllText($lua, $originalLua)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore the template after sphere checks.'
    }
}
