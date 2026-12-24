function Test-CylinderAndWorkPlane($editor, [string]$json, [string]$lua) {
    $originalJson = [IO.File]::ReadAllText($json)
    $originalLua = [IO.File]::ReadAllText($lua)
    $parameters = $originalJson | ConvertFrom-Json
    $parameters | Add-Member NoteProperty styleParameters @(@{ name = 'Dimensions'; text = 'Габариты'; params = @(
        @{ name = 'D'; text = 'Диаметр'; type = 'Length'; default = 40; min = 1 }
    ) }) -Force
    $source = @'
local block = CreateBlock(90, 90, 90) -- keep this body
local detailedGeometry = ModelGeometry()
detailedGeometry:AddSolid(block)
Style.SetDetailedGeometry(detailedGeometry)
'@
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $folder = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $card = $editor.FindName('ModelingDraft')
    $scene = $editor.FindName('Scene')
    $viewport = $scene.FindName('Viewport')
    $camera = $viewport.Camera
    $originalPosition = $camera.Position
    $originalDirection = $camera.LookDirection
    $originalUp = $camera.UpDirection
    $accepted = $scene.FindName('AcceptedGeometry')
    $draftVisual = $scene.FindName('DraftGeometry')
    $pick = $scene.GetType().GetMethod('PickWorkPlaneAt', $flags)
    $button = $editor.FindName('ModelingTools').FindName('CreateCylinderButton')
    $pointButton = $card.FindName('PickPointButton')
    $undo = $editor.FindName('UndoModelingButton')
    $redo = $editor.FindName('RedoModelingButton')
    $root = $editor.FindName('Constructions')
    $base = [Windows.Media.Media3D.Point3D]::new(125, -70, 0)

    try {
        [IO.File]::WriteAllText($json, ($parameters | ConvertTo-Json -Depth 8))
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not open the cylinder fixture.'
        $hash = (Get-FileHash $json).Hash
        Click-ModelingButton $button
        $radius = Get-ModelingField $editor $card 0
        Assert ($card.IsVisible -and $radius.DataContext.Label -ceq 'Радиус' -and ($card.FindName('Fields').Items.Label -join '|') -ceq 'Основание|Радиус|Высота' -and $card.Items.Count -eq 1) 'Cylinder did not open in the shared card.'
        Assert ($radius.Text -ceq '100' -and (Get-ModelingField $editor $card 1).Text -ceq '100' -and
            $draftVisual.Content.Bounds.SizeX -eq 200 -and $draftVisual.Content.Bounds.SizeZ -eq 100) 'Cylinder radius and height must default to 100 mm.'
        Assert-ActionIcon $pointButton 'ConstructionPlacementIcon'
        Assert ($pointButton.ToolTip -ceq 'Указать систему координат' -and
            [Windows.Automation.AutomationProperties]::GetName($pointButton) -ceq $pointButton.ToolTip) 'The point icon does not describe coordinate-system placement.'
        Set-ModelingInput $radius '=Габариты.Диаметр/2'
        Invoke-ModelingKey $radius Enter
        Set-ModelingInput (Get-ModelingField $editor $card 1) '60'
        Assert ([Math]::Abs($draftVisual.Content.Bounds.SizeX - 40) -lt 1e-8 -and
            $draftVisual.Content.Bounds.SizeZ -eq 60 -and (Get-ModelingField $editor $card 0 'ValueUnit').Text -ceq '20 мм') 'Cylinder radius formula was not evaluated.'

        Click-ModelingButton $pointButton
        Assert ($card.SelectedItem.Header -ceq 'Система координат' -and
            ($card.FindName('Fields').Items.Label -join '|') -ceq 'X основания|Y основания|Z основания') 'The point tool did not open a separate coordinate tab.'
        $camera.Position = [Windows.Media.Media3D.Point3D]::new(-1200, 500, 300)
        $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(1500, 0, 0)
        $camera.UpDirection = [Windows.Media.Media3D.Vector3D]::new(0, 0, 1)
        $editor.UpdateLayout()
        $center = [Windows.Point]::new($viewport.Viewport.ActualWidth / 2, $viewport.Viewport.ActualHeight / 2)
        [void]$pick.Invoke($scene, @($center))
        Assert ($card.FindName('DraftError').Text -like '*Поверните вид*' -and
            (Get-ModelingField $editor $card 2).Text -ceq '0') 'A parallel camera wrote a point.'
        Invoke-ModelingKey (Get-ModelingField $editor $card 2) Escape
        Assert ($card.IsVisible -and [IO.File]::ReadAllText($lua) -ceq $source) 'Esc left the draft or wrote the point.'

        # The click must create the draft even if it replaces a pending coordinate value.
        Set-ModelingInput (Get-ModelingField $editor $card 2) 'invalid'
        $offset = [Windows.Media.Media3D.Vector3D]::new(1200, -800, 900)
        $camera.Position = [Windows.Media.Media3D.Point3D]::Add($base, $offset)
        $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::Multiply($offset, -1)
        $firstView = $camera.Position
        Click-ModelingButton $pointButton
        [void]$pick.Invoke($scene, @($center))
        $script = [IO.File]::ReadAllText($lua)
        Assert (-not $card.IsVisible -and $camera.Position -eq $firstView -and
            $script.Contains('CreateRightCircularCylinder((Dimensions_D/2), 60, Placement3D(Point3D(125, -70, 0)') -and
            $script.Contains('local block = CreateBlock(90, 90, 90) -- keep this body') -and
            $script.Split([string[]]@('Style.SetDetailedGeometry('), [StringSplitOptions]::None).Count -eq 2 -and
            $script.Contains('detailedGeometry:AddSolid(cylinder_1)') -and $accepted.Content.Children.Count -eq 2) 'The click did not publish the cylinder immediately.'

        Assert ($open.Invoke($editor, $folder)) 'Could not reopen the saved cylinder.'
        $row = $root.Items | Where-Object Caption -ceq 'Цилиндр'
        $assignment = $row.Inputs | Where-Object Caption -ceq 'Назначение параметров'
        Assert ($row.Node.Name -ceq 'cylinder_1' -and $assignment.Inputs.Caption -contains 'Система координат') 'The cylinder lost its literal placement node.'
        [void]$editor.GetType().GetMethod('EditPrimitive', $flags).Invoke($editor, @($row.Node.Id))
        Assert ((Get-ModelingField $editor $card 0).Text -ceq '=Габариты.Диаметр/2' -and (Get-ModelingField $editor $card 2).Text -ceq '125') 'Reopening lost the expression or placement.'

        $offset = [Windows.Media.Media3D.Vector3D]::new(-400, 1400, 700)
        $camera.Position = [Windows.Media.Media3D.Point3D]::Add($base, $offset)
        $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::Multiply($offset, -1)
        Click-ModelingButton $pointButton
        [void]$pick.Invoke($scene, @($center))
        Assert ((Get-ModelingField $editor $card 2).Text -ceq '125' -and
            (Get-ModelingField $editor $card 3).Text -ceq '-70' -and
            [IO.File]::ReadAllText($lua) -ceq $script) 'Picking the same point from another view moved the cylinder.'

        $nextPoint = [Windows.Media.Media3D.Point3D]::new(250, 110, 0)
        $camera.Position = [Windows.Media.Media3D.Point3D]::Add($nextPoint, $offset)
        Set-ModelingInput (Get-ModelingField $editor $card 1) '75'
        Set-ModelingInput (Get-ModelingField $editor $card 3) '99'
        Click-ModelingButton $pointButton
        [void]$pick.Invoke($scene, @($center))
        $moved = $script.Replace('Point3D(125, -70, 0)', 'Point3D(250, 110, 0)')
        Assert ($card.IsVisible -and (Get-ModelingField $editor $card 1).Text -ceq '75' -and
            (Get-ModelingField $editor $card 2).Text -ceq '250' -and (Get-ModelingField $editor $card 3).Text -ceq '110' -and
            [IO.File]::ReadAllText($lua) -ceq $moved) 'The click did not save just the origin and preserve the draft height.'

        Close-ModelingCard $editor $card
        Click-ModelingButton $undo
        Assert ([IO.File]::ReadAllText($lua) -ceq $script) 'One undo did not restore all three coordinates.'
        Click-ModelingButton $redo
        Assert ([IO.File]::ReadAllText($lua) -ceq $moved) 'Redo did not restore the picked origin.'

        $trials = $editor.FindName('SizeTrials')
        $editor.FindName('InspectorTabs').SelectedItem = $editor.FindName('SizeTrialTab')
        $trials.FindName('TrialEnabled').IsChecked = $true
        Set-ModelingInput (Get-TrialInput $editor $trials 'Габариты / Диаметр') '50'
        $bounds = $accepted.Content.Children[1].Bounds
        Assert ([Math]::Abs($bounds.SizeX - 50) -lt 1e-8 -and $bounds.SizeZ -eq 60 -and
            [Math]::Abs($bounds.X + $bounds.SizeX / 2 - 250) -lt 1e-8 -and
            [IO.File]::ReadAllText($lua) -ceq $moved -and (Get-FileHash $json).Hash -eq $hash) 'Trial sizing changed the axis, height or source.'
        Click-ModelingButton $trials.FindName('ResetTrialsButton')
        Assert ([Math]::Abs($accepted.Content.Children[1].Bounds.SizeX - 40) -lt 1e-8) 'Reset did not restore the cylinder radius.'
    } finally {
        $camera.Position = $originalPosition
        $camera.LookDirection = $originalDirection
        $camera.UpDirection = $originalUp
        [IO.File]::WriteAllText($json, $originalJson)
        [IO.File]::WriteAllText($lua, $originalLua)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore the template after cylinder and plane checks.'
    }
}
