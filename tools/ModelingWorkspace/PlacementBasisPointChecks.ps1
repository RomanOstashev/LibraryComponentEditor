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
    $scene = $editor.FindName('Scene')
    $view = $scene.FindName('Viewport')
    $camera = $view.Camera
    $oldPosition = $camera.Position
    $oldDirection = $camera.LookDirection
    $oldUp = $camera.UpDirection
    $pick = $scene.GetType().GetMethod('PickWorkPlanePoint', $flags)
    $picking = $scene.GetType().GetProperty('IsPickingWorkPlanePoint', $flags)
    try {
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not open basis point fixture.'
        Click-ModelingButton $editor.FindName('ModelingTools').FindName('CreatePlacementButton')
        $editor.UpdateLayout()
        $pointButton = $card.FindName('PickPointButton')
        Assert ($pointButton.IsVisible -and $pointButton.IsEnabled) 'Basis point picker unavailable.'
        Click-ModelingButton $pointButton
        Assert ($picking.GetValue($scene)) 'Basis point picker did not start.'
        $camera.Position = [Windows.Media.Media3D.Point3D]::new(630, -160, 1200)
        $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(0, 0, -1200)
        $camera.UpDirection = [Windows.Media.Media3D.Vector3D]::new(0, 1, 0)
        $editor.UpdateLayout()
        $center = [Windows.Point]::new($view.Viewport.ActualWidth / 2, $view.Viewport.ActualHeight / 2)
        [void]$pick.Invoke($scene, [object[]]@($center, $true))
        $grid = [IO.File]::ReadAllText($lua)
        Assert (-not $picking.GetValue($scene) -and $grid.Contains('Placement3D(Point3D(600, -200, 0), Vector3D(0, 0, 1), Vector3D(1, 0, 0))') -and
            -not $grid.Contains('AddSolid(placement_1)') -and $grid.Contains('result:AddSolid(a)')) 'Basis grid snap did not save an auxiliary XY basis.'
        Click-ModelingButton $pointButton
        Invoke-ModelingKey (Get-ModelingField $editor $card 0) Escape
        Assert ($card.IsVisible -and -not $picking.GetValue($scene) -and [IO.File]::ReadAllText($lua) -ceq $grid) 'Cancel changed the saved basis.'
        Click-ModelingButton $pointButton
        $camera.Position = [Windows.Media.Media3D.Point3D]::new(1200, 20, 45)
        $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(-1200, 0, 0)
        $camera.UpDirection = [Windows.Media.Media3D.Vector3D]::new(0, 0, 1)
        $editor.UpdateLayout()
        $center = [Windows.Point]::new($view.Viewport.ActualWidth / 2, $view.Viewport.ActualHeight / 2)
        $bounds = $scene.FindName('AcceptedGeometry').Content.Bounds
        $faceX = $bounds.X + $bounds.SizeX
        [void]$pick.Invoke($scene, [object[]]@($center, $false))
        $face = [IO.File]::ReadAllText($lua)
        Assert ($face.Contains("Placement3D(Point3D($faceX, 20, 45), Vector3D(1, 0, 0), Vector3D(0, 1, 0))")) 'Basis orientation did not follow the side normal.'
        Click-ModelingButton $pointButton
        [void]$pick.Invoke($scene, [object[]]@($center, $true))
        $snap = [IO.File]::ReadAllText($lua)
        Assert ($snap.Contains("Placement3D(Point3D($faceX, 0, 50), Vector3D(1, 0, 0), Vector3D(0, 1, 0))")) 'Shift did not snap basis to the face center.'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $face -and [IO.File]::ReadAllText($json) -ceq $originalJson) 'Face placement was not one Undo step.'
    } finally {
        $camera.Position = $oldPosition
        $camera.LookDirection = $oldDirection
        $camera.UpDirection = $oldUp
        [IO.File]::WriteAllText($lua, $originalLua)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore template after basis point checks.'
    }
}
