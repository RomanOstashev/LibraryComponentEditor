function Test-SolidActionsAndSnap($editor, [string]$json, [string]$lua) {
    $originalJson = [IO.File]::ReadAllText($json)
    $originalLua = [IO.File]::ReadAllText($lua)
    $parameters = $originalJson | ConvertFrom-Json
    $parameters | Add-Member NoteProperty styleParameters @(@{ name = 'Dimensions'; text = 'Габариты'; params = @(
        @{ name = 'Width'; text = 'Ширина'; type = 'Length'; default = 800 },
        @{ name = 'Radius'; text = 'Радиус'; type = 'Length'; default = 20 }
    ) }) -Force
    $source = @'
local radius = Style.GetParameterValues()["Dimensions"]["Radius"]
local block = CreateBlock(80, 80, 100) -- keep
local cylinder = CreateRightCircularCylinder(radius, 60, Placement3D(Point3D(0, 300, 0), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))
local geometry = ModelGeometry()
geometry:AddSolid(block) -- original publication
geometry:AddSolid(cylinder)
Style.SetDetailedGeometry(geometry)
'@
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $folder = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $root = $editor.FindName('Constructions').FindName('TemplateRoot')
    $palette = $editor.FindName('ModelingTools')
    $shift = $palette.FindName('ShiftButton')
    $rotate = $palette.FindName('RotateButton')
    $clone = $palette.FindName('CloneButton')
    $card = $editor.FindName('ModelingDraft')
    $apply = $card.FindName('ApplyButton')
    $cancel = $card.FindName('CancelButton')
    $scene = $editor.FindName('Scene')
    $accepted = $scene.FindName('AcceptedGeometry')
    $previewBody = $scene.FindName('DraftGeometry')
    $viewport = $scene.FindName('Viewport')
    $snap = $scene.FindName('GridSnap')
    $camera = $viewport.Camera
    $oldPosition = $camera.Position
    $oldDirection = $camera.LookDirection
    $oldUp = $camera.UpDirection

    try {
        [IO.File]::WriteAllText($json, ($parameters | ConvertTo-Json -Depth 8))
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not load the transform fixture.'
        $hash = (Get-FileHash $json).Hash
        Assert (-not $shift.IsEnabled -and -not $rotate.IsEnabled -and -not $clone.IsEnabled -and -not $snap.IsEnabled) 'Actions were enabled with no selection.'

        Select-ModelingNode $editor $root 'block'
        Assert ($shift.IsEnabled -and $rotate.IsEnabled -and $clone.IsEnabled) 'Selected solid did not enable the actions.'
        Click-ModelingButton $shift
        $field = Get-ModelingField $editor $card 0
        Set-ModelingInput $field '=Габариты.Ширина/2'
        Invoke-ModelingKey $field Enter
        Assert ($previewBody.Content.Bounds.X -eq 360 -and [IO.File]::ReadAllText($lua) -ceq $source) 'Shift did not preview the formula before committing.'
        Click-ModelingButton $apply
        $committed = [IO.File]::ReadAllText($lua)
        Assert ($committed.Contains('local shift_1 = block:Clone():Shift((Dimensions_Width/2), 0, 0)') -and
            $committed.Contains('geometry:AddSolid(shift_1) -- original publication') -and $committed.Contains('local block = CreateBlock(80, 80, 100) -- keep')) 'Shift did not preserve the operation, body, or publication comment.'

        $row = $root.Items | Where-Object { $_.Node.Name -ceq 'shift_1' }
        [void]$editor.GetType().GetMethod('EditPrimitive', $flags).Invoke($editor, @($row.Node.Id))
        Set-ModelingInput (Get-ModelingField $editor $card 1) '10'
        Click-ModelingButton $apply
        $updated = [IO.File]::ReadAllText($lua)
        Assert ($updated -ceq $committed.Replace('Shift((Dimensions_Width/2), 0, 0)', 'Shift((Dimensions_Width/2), 10, 0)')) 'Editing accumulated a second shift or rewrote other code.'

        Select-ModelingNode $editor $root 'cylinder'
        Click-ModelingButton $clone
        Assert ([IO.File]::ReadAllText($lua).Contains('local clone_1 = cylinder:Clone()')) 'Copy did not persist as a dependent clone.'
        Click-ModelingButton $shift
        Set-ModelingInput (Get-ModelingField $editor $card 0) '75'
        Click-ModelingButton $apply
        Click-ModelingButton $rotate
        $card.FindName('AxisPreset').SelectedIndex = 1
        Assert ([Math]::Abs($previewBody.Content.Bounds.SizeX - 60) -lt 1e-7 -and
            [Math]::Abs($previewBody.Content.Bounds.Z + 95) -lt 1e-7) 'The +Z cylinder was not rotated towards +X around Y.'
        Click-ModelingButton $apply
        $transformed = [IO.File]::ReadAllText($lua)
        Assert ($transformed.Contains('local rotate_1 = shift_2:Clone():Rotate(Axis3D(Point3D(0, 0, 0), Vector3D(0, 1, 0)), math.rad(90))') -and
            $transformed.Contains('geometry:AddSolid(cylinder)') -and $transformed.Contains('geometry:AddSolid(rotate_1)') -and
            $transformed.Split([string[]]@('Style.SetDetailedGeometry('), [StringSplitOptions]::None).Count -eq 2) 'Rotate did not preserve the transformation order, source body or single publication.'

        Assert ($open.Invoke($editor, $folder)) 'Could not reopen the transformed scene.'
        $trials = $editor.FindName('SizeTrials')
        $editor.FindName('InspectorTabs').SelectedItem = $editor.FindName('SizeTrialTab')
        $trials.FindName('TrialEnabled').IsChecked = $true
        Set-ModelingInput (Get-TrialInput $editor $trials 'Габариты / Ширина') '1000'
        Set-ModelingInput (Get-TrialInput $editor $trials 'Габариты / Радиус') '25'
        $bounds = @($accepted.Content.Children | ForEach-Object Bounds)
        Assert (@($bounds | Where-Object { $_.SizeX -eq 80 -and $_.X -eq 460 }).Count -eq 1 -and
            @($bounds | Where-Object { [Math]::Abs($_.SizeX - 60) -lt 1e-7 -and [Math]::Abs($_.SizeZ - 50) -lt 1e-7 }).Count -eq 1 -and
            @($bounds | Where-Object { [Math]::Abs($_.SizeX - 50) -lt 1e-7 -and $_.SizeZ -eq 60 -and $_.X -eq -25 }).Count -eq 1 -and
            [IO.File]::ReadAllText($lua) -ceq $transformed -and (Get-FileHash $json).Hash -eq $hash) 'Trials did not follow the formulas and shared geometry through the transformations.'
        Click-ModelingButton $trials.FindName('ResetTrialsButton')

        $camera.Position = [Windows.Media.Media3D.Point3D]::new(1398, -903, 900)
        $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(-1200, 800, -900)
        $camera.UpDirection = [Windows.Media.Media3D.Vector3D]::new(0, 0, 1)
        $blockTool = $palette.FindName('CreateBlockButton')
        $pickButton = $card.FindName('PickPointButton')
        $pick = $scene.GetType().GetMethod('PickWorkPlaneAt', $flags)
        $center = [Windows.Point]::new($viewport.Viewport.ActualWidth / 2, $viewport.Viewport.ActualHeight / 2)
        Click-ModelingButton $blockTool
        Click-ModelingButton $pickButton
        Assert ($snap.IsEnabled -and $snap.Content -ceq '100 мм') 'Grid snap is unavailable during point picking.'
        $snap.IsChecked = $true
        Assert ([IO.File]::ReadAllText($lua) -ceq $transformed) 'Turning on snap wrote Lua without a click.'
        [void]$pick.Invoke($scene, @($center))
        Assert ([IO.File]::ReadAllText($lua).Contains('Point3D(200, -100, 0)') -and -not $snap.IsEnabled) 'Snap did not round to the nearest grid intersection.'

        Click-ModelingButton $blockTool
        Click-ModelingButton $pickButton
        $snap.IsChecked = $false
        [void]$pick.Invoke($scene, @($center))
        Assert ([IO.File]::ReadAllText($lua).Contains('Point3D(198, -103, 0)')) 'Disabling snap did not preserve the picked coordinates.'
    } finally {
        $snap.IsChecked = $false
        $camera.Position = $oldPosition
        $camera.LookDirection = $oldDirection
        $camera.UpDirection = $oldUp
        [IO.File]::WriteAllText($json, $originalJson)
        [IO.File]::WriteAllText($lua, $originalLua)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore the template after the solid action checks.'
    }
}
