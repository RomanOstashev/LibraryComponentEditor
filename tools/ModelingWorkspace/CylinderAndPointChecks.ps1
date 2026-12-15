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
    $base = [Windows.Media.Media3D.Point3D]::new(125, -70, 0)

    try {
        [IO.File]::WriteAllText($json, ($parameters | ConvertTo-Json -Depth 8))
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not open the cylinder fixture.'
        $hash = (Get-FileHash $json).Hash
        Click-ModelingButton $button
        $radius = Get-ModelingField $editor $card 0
        Assert ($card.IsVisible -and $radius.DataContext.Label -ceq 'Радиус' -and $card.FindName('Fields').Items.Count -eq 5) 'Cylinder did not open in the shared card.'
        Set-ModelingInput $radius '=Габариты.Диаметр/2'
        Invoke-ModelingKey $radius Enter
        Set-ModelingInput (Get-ModelingField $editor $card 1) '60'
        Assert ([Math]::Abs($draftVisual.Content.Bounds.SizeX - 40) -lt 1e-8 -and
            $draftVisual.Content.Bounds.SizeZ -eq 60 -and (Get-ModelingField $editor $card 0 'ValueUnit').Text -ceq '20 мм') 'Cylinder radius formula was not evaluated.'

        Click-ModelingButton $pointButton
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

        foreach ($offset in @(
            [Windows.Media.Media3D.Vector3D]::new(1200, -800, 900),
            [Windows.Media.Media3D.Vector3D]::new(-400, 1400, 700))) {
            $camera.Position = [Windows.Media.Media3D.Point3D]::Add($base, $offset)
            $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::Multiply($offset, -1)
            Click-ModelingButton $pointButton
            Assert ((Get-ModelingField $editor $card 2).Text -in @('0', '125')) 'Camera changes wrote an unexpected point.'
            $cameraPosition = $camera.Position
            [void]$pick.Invoke($scene, @($center))
            Assert ((Get-ModelingField $editor $card 2).Text -ceq '125' -and
                (Get-ModelingField $editor $card 3).Text -ceq '-70' -and (Get-ModelingField $editor $card 4).Text -ceq '0' -and
                $camera.Position -eq $cameraPosition -and [IO.File]::ReadAllText($lua) -ceq $source) 'Picking did not project both views onto the same model point.'
        }

        Click-ModelingButton $card.FindName('ApplyButton')
        $script = [IO.File]::ReadAllText($lua)
        Assert ($script.Contains('CreateRightCircularCylinder((Dimensions_D/2), 60, Placement3D(Point3D(125, -70, 0)') -and
            $script.Contains('local block = CreateBlock(90, 90, 90) -- keep this body') -and
            $script.Split([string[]]@('Style.SetDetailedGeometry('), [StringSplitOptions]::None).Count -eq 2 -and
            $script.Contains('detailedGeometry:AddSolid(cylinder_1)') -and $accepted.Content.Children.Count -eq 2) 'Applying did not publish the cylinder alongside the existing block.'

        Assert ($open.Invoke($editor, $folder)) 'Could not reopen the saved cylinder.'
        $root = $editor.FindName('Constructions').FindName('TemplateRoot')
        $row = $root.Items | Where-Object Caption -ceq 'Цилиндр'
        Assert ($row.Node.Name -ceq 'cylinder_1') 'Reopening lost the cylinder tree node.'
        [void]$editor.GetType().GetMethod('EditPrimitive', $flags).Invoke($editor, @($row.Node.Id))
        Assert ((Get-ModelingField $editor $card 0).Text -ceq '=Габариты.Диаметр/2' -and (Get-ModelingField $editor $card 2).Text -ceq '125') 'Reopening lost the expression or placement.'
        Click-ModelingButton $card.FindName('CancelButton')

        $trials = $editor.FindName('SizeTrials')
        $editor.FindName('InspectorTabs').SelectedItem = $editor.FindName('SizeTrialTab')
        $trials.FindName('TrialEnabled').IsChecked = $true
        Set-ModelingInput (Get-TrialInput $editor $trials 'Габариты / Диаметр') '50'
        $bounds = $accepted.Content.Children[1].Bounds
        Assert ([Math]::Abs($bounds.SizeX - 50) -lt 1e-8 -and $bounds.SizeZ -eq 60 -and
            [Math]::Abs($bounds.X + $bounds.SizeX / 2 - 125) -lt 1e-8 -and
            [IO.File]::ReadAllText($lua) -ceq $script -and (Get-FileHash $json).Hash -eq $hash) 'Trial sizing changed the axis, height or source.'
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
