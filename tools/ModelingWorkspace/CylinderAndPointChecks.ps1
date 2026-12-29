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
    $basisTool = $editor.FindName('ModelingTools').FindName('CreatePlacementButton')
    $pointButton = $card.FindName('PickPointButton')
    $ghost = $scene.GetType().GetMethod('RefreshPointGhost', $flags)
    $axis = $scene.FindName('BasisGhostZ')
    $picking = $scene.GetType().GetProperty('IsPickingWorkPlanePoint', $flags)
    $undo = $editor.FindName('UndoModelingButton')
    $redo = $editor.FindName('RedoModelingButton')
    $root = $editor.FindName('Constructions')
    $base = [Windows.Media.Media3D.Point3D]::new(125, -70, 0)

    try {
        [IO.File]::WriteAllText($json, ($parameters | ConvertTo-Json -Depth 8))
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not open the cylinder fixture.'
        $hash = (Get-FileHash $json).Hash
        # Create the shared coordinate basis first. A parallel camera must not save a point.
        Click-ModelingButton $basisTool
        Assert ($picking.GetValue($scene)) 'Basis tool did not immediately start picking.'
        $camera.Position = [Windows.Media.Media3D.Point3D]::new(-1200, 500, 300)
        $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(1500, 0, 0)
        $camera.UpDirection = [Windows.Media.Media3D.Vector3D]::new(0, 0, 1)
        $editor.UpdateLayout()
        $center = [Windows.Point]::new($viewport.Viewport.ActualWidth / 2, $viewport.Viewport.ActualHeight / 2)
        [void]$pick.Invoke($scene, @($center))
        Assert ($card.FindName('DraftError').Text -like '*поверните вид*' -and [IO.File]::ReadAllText($lua) -ceq $source) 'A parallel camera wrote a basis.'

        # The same grid point is found from two views, without committing the ghost.
        $offset = [Windows.Media.Media3D.Vector3D]::new(1200, -800, 900)
        $camera.Position = [Windows.Media.Media3D.Point3D]::Add($base, $offset)
        $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::Multiply($offset, -1)
        [void]$ghost.Invoke($scene, @($center, $false))
        Assert ($axis.Points.Count -eq 2 -and $axis.Points[0] -eq $base) 'First camera did not project to the intended XY point.'
        $offset = [Windows.Media.Media3D.Vector3D]::new(-400, 1400, 700)
        $camera.Position = [Windows.Media.Media3D.Point3D]::Add($base, $offset)
        $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::Multiply($offset, -1)
        [void]$ghost.Invoke($scene, @($center, $false))
        Assert ($axis.Points.Count -eq 2 -and $axis.Points[0] -eq $base -and [IO.File]::ReadAllText($lua) -ceq $source) 'Picking from another view changed the ghost or saved source.'
        $firstView = $camera.Position
        [void]$pick.Invoke($scene, @($center))
        $basisSource = [IO.File]::ReadAllText($lua)
        Assert (-not $picking.GetValue($scene) -and $camera.Position -eq $firstView -and
            $basisSource.Contains('Placement3D(Point3D(125, -70, 0)') -and -not $basisSource.Contains('AddSolid(placement_1)')) 'Basis click did not save exactly one auxiliary object.'

        Invoke-LceShortcut $editor $root C "Control, Shift"
        $radius = Get-ModelingField $editor $card 0
        Assert ($card.IsVisible -and $radius.DataContext.Label -ceq 'Радиус' -and ($card.FindName('Fields').Items.Label -join '|') -ceq 'Основание|Радиус|Высота|Система координат' -and -not $pointButton.IsVisible) 'Cylinder did not open in the shared card.'
        Assert ($radius.Text -ceq '100' -and (Get-ModelingField $editor $card 1).Text -ceq '100' -and
            $draftVisual.Content.Bounds.SizeX -eq 200 -and $draftVisual.Content.Bounds.SizeZ -eq 100) 'Cylinder radius and height must default to 100 mm.'
        Set-ModelingInput $radius '=Габариты.Диаметр/2'
        Invoke-ModelingKey $radius Enter
        Set-ModelingInput (Get-ModelingField $editor $card 1) '60'
        Assert ([Math]::Abs($draftVisual.Content.Bounds.SizeX - 40) -lt 1e-8 -and
            $draftVisual.Content.Bounds.SizeZ -eq 60 -and (Get-ModelingField $editor $card 0 'ValueUnit').Text -ceq '20 мм') 'Cylinder radius formula was not evaluated.'
        Select-ModelingPlacement $editor $card 'placement_1'
        Assert ($card.SelectedItem.Header -ceq 'Параметры тела' -and
            [Math]::Abs($draftVisual.Content.Bounds.X + 20 - 125) -lt 1e-8 -and
            -not $picking.GetValue($scene) -and [IO.File]::ReadAllText($lua) -ceq $basisSource) 'Choosing a named basis did not preview the cylinder or wrote source early.'
        Invoke-ModelingKey (Get-ModelingField $editor $card 1) Enter
        $script = [IO.File]::ReadAllText($lua)
        Assert ($script.Contains('CreateRightCircularCylinder((Dimensions_D/2), 60, placement_1)') -and
            $script.Contains('local block = CreateBlock(90, 90, 90) -- keep this body') -and
            $script.Split([string[]]@('Style.SetDetailedGeometry('), [StringSplitOptions]::None).Count -eq 2 -and
            $script.Contains('detailedGeometry:AddSolid(cylinder_1)') -and $accepted.Content.Children.Count -eq 2) 'The cylinder did not use the published shared basis.'

        Assert ($open.Invoke($editor, $folder)) 'Could not reopen the saved cylinder.'
        $row = $root.Items | Where-Object Caption -ceq 'Цилиндр'
        $assignment = $row.Inputs | Where-Object Caption -ceq 'Назначение параметров'
        Assert ($row.Node.Name -ceq 'cylinder_1' -and $assignment.Inputs.Caption -contains 'Система координат') 'The cylinder lost its shared placement node.'
        Select-ModelingNode $editor $root 'cylinder_1'
        Assert ((Get-ModelingField $editor $card 0).Text -ceq '=Габариты.Диаметр/2' -and
            [Math]::Abs($draftVisual.Content.Bounds.X + 20 - 125) -lt 1e-8) 'Reopening lost the expression or placement.'
        Close-ModelingCard $editor $card

        # Edit the basis, not the body. The linked cylinder must follow, retaining dimensions.
        Select-ModelingNode $editor $root 'placement_1'
        (Get-ModelingField $editor $card 0).Text = '250'
        (Get-ModelingField $editor $card 1).Text = '110'
        Confirm-ModelingDraftAtEmptyPixel $editor $scene
        $moved = $script.Replace('Point3D(125, -70, 0)', 'Point3D(250, 110, 0)')
        Assert ([IO.File]::ReadAllText($lua) -ceq $moved -and
            @($accepted.Content.Children | Where-Object { [Math]::Abs($_.Bounds.SizeX - 40) -lt 1e-8 -and
                [Math]::Abs($_.Bounds.X + 20 - 250) -lt 1e-8 -and $_.Bounds.SizeZ -eq 60 }).Count -eq 1) 'Basis edit did not move the dependent body intact.'
        Close-ModelingCard $editor $card
        Click-ModelingButton $undo
        Assert ([IO.File]::ReadAllText($lua) -ceq $script) 'One undo did not restore all three coordinates.'
        Click-ModelingButton $redo
        Assert ([IO.File]::ReadAllText($lua) -ceq $moved) 'Redo did not restore the shared origin.'

        $trials = $editor.FindName('SizeTrials')
        $editor.FindName('InspectorTabs').SelectedItem = $editor.FindName('SizeTrialTab')
        $trials.FindName('TrialEnabled').IsChecked = $true
        Set-ModelingInput (Get-TrialInput $editor $trials 'Габариты / Диаметр') '50'
        $bounds = @($accepted.Content.Children | ForEach-Object Bounds | Where-Object { [Math]::Abs($_.SizeZ - 60) -lt 1e-8 })[0]
        Assert ([Math]::Abs($bounds.SizeX - 50) -lt 1e-8 -and $bounds.SizeZ -eq 60 -and
            [Math]::Abs($bounds.X + $bounds.SizeX / 2 - 250) -lt 1e-8 -and
            [IO.File]::ReadAllText($lua) -ceq $moved -and (Get-FileHash $json).Hash -eq $hash) 'Trial sizing changed the axis, height or source.'
        Click-ModelingButton $trials.FindName('ResetTrialsButton')
        Assert (@($accepted.Content.Children | Where-Object { [Math]::Abs($_.Bounds.SizeX - 40) -lt 1e-8 -and $_.Bounds.SizeZ -eq 60 }).Count -eq 1) 'Reset did not restore the cylinder radius.'
    } finally {
        $camera.Position = $originalPosition
        $camera.LookDirection = $originalDirection
        $camera.UpDirection = $originalUp
        [IO.File]::WriteAllText($json, $originalJson)
        [IO.File]::WriteAllText($lua, $originalLua)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore the template after cylinder and plane checks.'
    }
}
