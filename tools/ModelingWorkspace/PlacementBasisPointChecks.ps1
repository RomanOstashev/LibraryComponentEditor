function Test-PlacementBasisPointPicking($editor, [string]$json, [string]$lua) {
    $originalLua = [IO.File]::ReadAllText($lua)
    $originalJson = [IO.File]::ReadAllText($json)
    $source = @'
local a = CreateBlock(100, 100, 100)
local result = ModelGeometry()
result:AddSolid(a)
Style.SetDetailedGeometry(result)
'@
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $folder = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $card = $editor.FindName('ModelingDraft')
    $lastPreset = $card.GetType().GetProperty('LastBasisPreset', $flags)
    $originalPreset = $lastPreset.GetValue($card)
    $preset = $card.FindName('BasisPreset')
    $scene = $editor.FindName('Scene')
    $view = $scene.FindName('Viewport')
    $camera = $view.Camera
    $oldPosition = $camera.Position
    $oldDirection = $camera.LookDirection
    $oldUp = $camera.UpDirection
    $pick = $scene.GetType().GetMethod('PickWorkPlanePoint', $flags)
    $picking = $scene.GetType().GetProperty('IsPickingWorkPlanePoint', $flags)
    $ghost = $scene.GetType().GetMethod('RefreshPointGhost', $flags)
    $button = $editor.FindName('ModelingTools').FindName('CreatePlacementButton')
    $ghostX = $scene.FindName('BasisGhostX')
    $ghostY = $scene.FindName('BasisGhostY')
    $ghostZ = $scene.FindName('BasisGhostZ')
    try {
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not open basis point fixture.'
        Click-ModelingButton $button
        $editor.UpdateLayout()
        $pointButton = $card.FindName('PickPointButton')
        Assert (-not $pointButton.IsVisible -and $picking.GetValue($scene)) 'Basis tool did not immediately start picking without redundant button.'
        Assert ([IO.File]::ReadAllText($lua) -ceq $source) 'Starting basis placement changed source.'
        $camera.Position = [Windows.Media.Media3D.Point3D]::new(630, -160, 1200)
        $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(0, 0, -1200)
        $camera.UpDirection = [Windows.Media.Media3D.Vector3D]::new(0, 1, 0)
        $editor.UpdateLayout()
        $center = [Windows.Point]::new($view.Viewport.ActualWidth / 2, $view.Viewport.ActualHeight / 2)
        [void]$ghost.Invoke($scene, [object[]]@($center, $true))
        Assert ($ghostX.Points.Count -eq 2 -and $ghostY.Points.Count -eq 2 -and $ghostZ.Points.Count -eq 2 -and
            $ghostX.Points[0] -eq [Windows.Media.Media3D.Point3D]::new(600, -200, 0) -and
            $ghostY.Points[0] -eq $ghostX.Points[0] -and $ghostZ.Points[0] -eq $ghostX.Points[0] -and
            $ghostX.Points[1].X -gt $ghostX.Points[0].X -and $ghostY.Points[1].Y -gt $ghostY.Points[0].Y -and
            $ghostZ.Points[1].Z -gt $ghostZ.Points[0].Z -and
            @($scene.FindName('PortMarkersOverlay').Children | Where-Object Visibility -eq 'Visible').Count -eq 0) 'Ghost is not three snapped axes or reused the port arrow.'
        $preset.SelectedIndex = 2
        # The ghost updates at the last hover point without waiting for another move.
        Assert ($picking.GetValue($scene) -and $preset.SelectedIndex -eq 2 -and
            $ghostZ.Points.Count -eq 2 -and $ghostZ.Points[1].X -gt $ghostZ.Points[0].X -and
            $ghostZ.Points[1].Z -eq $ghostZ.Points[0].Z -and
            $ghostX.Points[1].Y -gt $ghostX.Points[0].Y -and
            $ghostY.Points[1].Z -gt $ghostY.Points[0].Z -and
            [IO.File]::ReadAllText($lua) -ceq $source) 'YZ preset did not update the active phantom.'
        [void]$pick.Invoke($scene, [object[]]@($center, $true))
        $grid = [IO.File]::ReadAllText($lua)
        Assert (-not $picking.GetValue($scene) -and $ghostZ.Points.Count -eq 0 -and $grid.Contains('Placement3D(Point3D(600, -200, 0), Vector3D(1, 0, 0), Vector3D(0, 1, 0))') -and
            -not $grid.Contains('AddSolid(placement_1)') -and $grid.Contains('result:AddSolid(a)')) 'Basis grid snap discarded the selected YZ directions.'
        Click-ModelingButton $button
        Assert ($preset.SelectedIndex -eq 2) 'Next basis did not remember selected YZ preset.'
        Invoke-ModelingKey (Get-ModelingField $editor $card 0) Escape
        Assert ($card.IsVisible -and -not $picking.GetValue($scene) -and $ghostZ.Points.Count -eq 0 -and
            [IO.File]::ReadAllText($lua) -ceq $grid) 'Cancel changed the saved basis.'
        Click-ModelingButton $button # Cancel the manual draft, then create another.
        Click-ModelingButton $button
        Assert ($picking.GetValue($scene) -and $preset.SelectedIndex -eq 2) 'Repeated basis creation did not remember the selected preset.'
        $preset.SelectedIndex = 1 # A solid face must override even a different explicit preset.

        $camera.Position = [Windows.Media.Media3D.Point3D]::new(1200, 20, 45)
        $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(-1200, 0, 0)
        $camera.UpDirection = [Windows.Media.Media3D.Vector3D]::new(0, 0, 1)
        $editor.UpdateLayout()
        $center = [Windows.Point]::new($view.Viewport.ActualWidth / 2, $view.Viewport.ActualHeight / 2)
        $bounds = $scene.FindName('AcceptedGeometry').Content.Bounds
        $faceX = $bounds.X + $bounds.SizeX
        [void]$ghost.Invoke($scene, [object[]]@($center, $false))
        Assert ($ghostZ.Points.Count -eq 2 -and $ghostZ.Points[1].X -gt $ghostZ.Points[0].X -and
            [Math]::Abs($ghostZ.Points[0].X - $faceX) -lt 1e-6) 'Face ghost Z axis did not follow normal.'
        [void]$pick.Invoke($scene, [object[]]@($center, $false))
        $face = [IO.File]::ReadAllText($lua)
        Assert ($face.Contains("Placement3D(Point3D($faceX, 20, 45), Vector3D(1, 0, 0), Vector3D(0, 1, 0))")) 'Basis orientation did not follow the side normal.'
        Click-ModelingButton $button
        Assert ($preset.SelectedIndex -eq 1) 'Face normal overwrote the remembered explicit XZ preset.'
        [void]$pick.Invoke($scene, [object[]]@($center, $true))
        $snap = [IO.File]::ReadAllText($lua)
        Assert ($snap.Contains("Placement3D(Point3D($faceX, 0, 50), Vector3D(1, 0, 0), Vector3D(0, 1, 0))")) 'Shift did not snap basis to the face center.'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $face -and [IO.File]::ReadAllText($json) -ceq $originalJson) 'Face placement was not one Undo step.'
    } finally {
        $lastPreset.SetValue($card, $originalPreset)
        $camera.Position = $oldPosition
        $camera.LookDirection = $oldDirection
        $camera.UpDirection = $oldUp
        [IO.File]::WriteAllText($lua, $originalLua)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore template after basis point checks.'
    }
}
