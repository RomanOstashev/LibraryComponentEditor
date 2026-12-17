function Test-SolidActionsAndSnap($editor, [string]$json, [string]$lua) {
    $originalJson = [IO.File]::ReadAllText($json)
    $originalLua = [IO.File]::ReadAllText($lua)
    $parameters = $originalJson | ConvertFrom-Json
    $parameters | Add-Member NoteProperty styleParameters @(@{ name = 'Dimensions'; text = 'Габариты'; params = @(
        @{ name = 'Width'; text = 'Ширина'; type = 'Length'; default = 800 },
        @{ name = 'Radius'; text = 'Радиус'; type = 'Length'; default = 20 },
        @{ name = 'Turn'; text = 'Поворот'; type = 'Angle'; default = 180 }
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
    $scene = $editor.FindName('Scene')
    $accepted = $scene.FindName('AcceptedGeometry')
    $previewBody = $scene.FindName('DraftGeometry')
    $viewport = $scene.FindName('Viewport')
    $snap = $scene.FindName('SnapMarker')
    $guide = $scene.FindName('RotationGuide')
    $camera = $viewport.Camera
    $oldPosition = $camera.Position
    $oldDirection = $camera.LookDirection
    $oldUp = $camera.UpDirection

    try {
        [IO.File]::WriteAllText($json, ($parameters | ConvertTo-Json -Depth 8))
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not load the transform fixture.'
        $hash = (Get-FileHash $json).Hash
        Assert (-not $shift.IsEnabled -and -not $rotate.IsEnabled -and -not $clone.IsEnabled -and $snap.Visibility -eq 'Collapsed') 'Actions were enabled with no selection.'

        Select-ModelingNode $editor $root 'block'
        Assert ($shift.IsEnabled -and $rotate.IsEnabled -and $clone.IsEnabled) 'Selected solid did not enable the actions.'
        Click-ModelingButton $shift
        $field = Get-ModelingField $editor $card 0
        Set-ModelingInput $field '=Габариты.Ширина/2'
        Invoke-ModelingKey $field Enter
        Assert ($previewBody.Content.Bounds.X -eq 360 -and [IO.File]::ReadAllText($lua) -ceq $source) 'Shift did not preview the formula before committing.'
        Click-ModelingButton $apply
        $committed = [IO.File]::ReadAllText($lua)
        Assert ($committed.Contains('local block = CreateBlock(80, 80, 100):Shift((Dimensions_Width/2), 0, 0) -- keep') -and
            $committed.Contains('geometry:AddSolid(block) -- original publication') -and -not $committed.Contains(':Clone()')) 'Shift did not extend the original solid or preserve its publication.'

        $rootBlock = $root.Items | Where-Object { $_.Node.Name -ceq 'block' }
        $shiftRow = $rootBlock.Inputs | Where-Object Caption -ceq 'Перемещение'
        Assert (($shiftRow.Inputs.Caption -join '|') -ceq 'dx|dy|dz' -and $root.Items.Caption -notcontains 'Перемещение' -and
            $card.Items.Count -eq 2 -and $card.Items[0].Header -ceq 'Параметры тела' -and
            $card.Items[1].Header -ceq 'Перемещение') 'Shift was not nested below the body or shown after the body tab.'
        $card.SelectedIndex = 0
        Assert ($editor.FindName('Constructions').SelectedItem.Node.Name -ceq 'block') 'The body tab did not select the original construction.'
        $card.SelectedIndex = 1
        Assert ($editor.FindName('Constructions').SelectedItem.Node.Operation -ceq 'Shift') 'The action tab did not select the corresponding tree row.'
        Set-ModelingInput (Get-ModelingField $editor $card 1) '10'
        Click-ModelingButton $apply
        $updated = [IO.File]::ReadAllText($lua)
        Assert ($updated -ceq $committed.Replace('Shift((Dimensions_Width/2), 0, 0)', 'Shift((Dimensions_Width/2), 10, 0)')) 'Editing accumulated a second shift or rewrote other code.'

        Click-ModelingButton $rotate
        $zeroAngle = Get-ModelingField $editor $card 0
        Set-ModelingInput $zeroAngle '=180-180'
        Invoke-ModelingKey $zeroAngle Enter
        Click-ModelingButton $apply
        $chained = [IO.File]::ReadAllText($lua)
        Assert ($chained.Contains('CreateBlock(80, 80, 100):Shift((Dimensions_Width/2), 10, 0):Rotate(Axis3D(Point3D(0, 0, 0), Vector3D(0, 0, 1)), math.rad((180-180))) -- keep') -and
            $chained.Contains('geometry:AddSolid(block)') -and -not $chained.Contains(':Clone()')) 'Rotate should extend the inline shift, with the angle formula inside math.rad.'
        $nested = ($root.Items | Where-Object { $_.Node.Name -ceq 'block' }).Inputs | Where-Object Caption -ceq 'Перемещение'
        Assert ($nested.Inputs.Caption -contains 'Поворот') 'Rotate is not shown as a dependency of the preceding shift.'
        Invoke-ModelingKey $editor.FindName('Constructions') Delete
        Assert ([IO.File]::ReadAllText($lua) -ceq $updated) 'Delete did not restore the original publication after removing an inline rotation.'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $chained) 'Undo did not restore the inline rotation.'

        Select-ModelingNode $editor $root 'cylinder'
        Click-ModelingButton $clone
        Assert ([IO.File]::ReadAllText($lua).Contains('local clone_1 = cylinder:Clone()')) 'Copy did not persist as a dependent clone.'
        Assert ($card.SelectedItem.Header -ceq 'Копия тела') 'Copy did not activate its own tab.'
        $card.SelectedIndex = 0
        Assert ($card.SelectedItem.Header -ceq 'Параметры тела' -and
            $editor.FindName('Constructions').SelectedItem.Node.Name -ceq 'cylinder') 'The body tab is inaccessible from the copy tab.'
        $card.SelectedIndex = 2
        Assert ($card.SelectedItem.Header -ceq 'Копия тела') 'Switching back to the copy did not activate its tab.'
        Click-ModelingButton $shift
        Set-ModelingInput (Get-ModelingField $editor $card 0) '75'
        Click-ModelingButton $apply
        Click-ModelingButton $rotate
        $axes = $card.FindName('AxisPreset')
        $fields = $card.FindName('Fields')
        $axes.SelectedIndex = 3
        $clip = $scene.GetType().GetMethod('ClipRotationAxis', [Reflection.BindingFlags]'Static, NonPublic')
        $alongX = [Windows.Media.Media3D.Vector3D]::new(1, 0, 0)
        $segment = $clip.Invoke($null, @([Windows.Media.Media3D.Point3D]::new(50, 0, 0), $alongX))
        Assert ($segment.Item1.X -eq -3000 -and $segment.Item2.X -eq 3000 -and
            $null -eq $clip.Invoke($null, @([Windows.Media.Media3D.Point3D]::new(0, 3500, 0), $alongX))) 'The axis extends beyond the grid-sized cube.'
        Assert ($fields.Items.Count -eq 7 -and $guide.Visibility -eq 'Visible' -and $guide.StrokeDashArray.Count -eq 2) 'The custom axis fields or dashed guide are missing.'
        $axes.SelectedIndex = 1
        Assert ($fields.Items.Count -eq 1 -and $fields.Items[0].Label -ceq 'Угол' -and
            $guide.Visibility -eq 'Collapsed') 'A preset axis should show only the angle.'
        $angle = Get-ModelingField $editor $card 0
        Set-ModelingInput $angle '=Габариты.Поворот/2'
        Invoke-ModelingKey $angle Enter
        Assert ((Get-ModelingField $editor $card 0 'ValueUnit').Text -ceq '90 °') 'The rotation formula does not show its result in degrees.'
        Assert ([Math]::Abs($previewBody.Content.Bounds.SizeX - 60) -lt 1e-7 -and
            [Math]::Abs($previewBody.Content.Bounds.Z + 95) -lt 1e-7) 'The +Z cylinder was not rotated towards +X around Y.'
        Click-ModelingButton $apply
        $transformed = [IO.File]::ReadAllText($lua)
        Assert ($transformed.Contains('local shift_1 = clone_1:Shift(75, 0, 0)') -and $transformed.Contains('local rotate_1 = shift_1:Rotate(Axis3D(Point3D(0, 0, 0), Vector3D(0, 1, 0)), math.rad((Dimensions_Turn/2)))') -and
            $transformed.Contains('geometry:AddSolid(cylinder)') -and $transformed.Contains('geometry:AddSolid(rotate_1)') -and
            $transformed.Split([string[]]@('Style.SetDetailedGeometry('), [StringSplitOptions]::None).Count -eq 2) 'Rotate did not preserve the transformation order, source body or single publication.'

        Assert (($card.Items.Header -join '|') -ceq 'Параметры тела|Система координат|Копия тела|Перемещение|Поворот') 'Action tabs no longer follow the body in creation order.'
        $card.SelectedIndex = 0
        Assert ($editor.FindName('Constructions').SelectedItem.Node.Name -ceq 'cylinder') 'Switching to body parameters selected a different primitive.'
        $card.SelectedIndex = 4
        Assert ($editor.FindName('Constructions').SelectedItem.Node.Name -ceq 'rotate_1') 'Switching to the last action did not select the rotation.'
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
        $pick = $scene.GetType().GetMethod('PickWorkPlanePoint', $flags)
        $marker = $scene.GetType().GetMethod('UpdateSnapMarker', $flags)
        $center = [Windows.Point]::new($viewport.Viewport.ActualWidth / 2, $viewport.Viewport.ActualHeight / 2)
        Click-ModelingButton $blockTool
        Click-ModelingButton $pickButton
        [void]$marker.Invoke($scene, @($center, $true))
        Assert ($snap.Visibility -eq 'Visible' -and $snap.Fill.Color.ToString() -ceq '#FF000000') 'Holding Shift did not show a black marker.'
        [void]$marker.Invoke($scene, @($center, $false))
        Assert ($snap.Visibility -eq 'Collapsed' -and [IO.File]::ReadAllText($lua) -ceq $transformed) 'Releasing Shift left a marker or saved Lua.'
        [void]$pick.Invoke($scene, @($center, $true))
        Assert ([IO.File]::ReadAllText($lua).Contains('Point3D(200, -100, 0)') -and $snap.Visibility -eq 'Collapsed') 'Snap did not round to the nearest grid intersection.'

        Click-ModelingButton $blockTool
        Click-ModelingButton $pickButton
        [void]$pick.Invoke($scene, @($center, $false))
        Assert ([IO.File]::ReadAllText($lua).Contains('Point3D(198, -103, 0)')) 'Disabling snap did not preserve the picked coordinates.'
    } finally {
        $camera.Position = $oldPosition
        $camera.LookDirection = $oldDirection
        $camera.UpDirection = $oldUp
        [IO.File]::WriteAllText($json, $originalJson)
        [IO.File]::WriteAllText($lua, $originalLua)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore the template after the solid action checks.'
    }
}
