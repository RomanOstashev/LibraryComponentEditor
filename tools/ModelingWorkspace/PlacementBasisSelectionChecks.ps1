function Get-BasisHaloPoint($guide, $flags) {
    $origin = $guide.GetType().GetField('_origin', $flags).GetValue($guide)
    Assert ($null -ne $origin) 'Basis halo was not projected onto the viewport.'
    return [Windows.Point]::new($origin.X, $origin.Y + 7)
}

function Test-PlacementBasisSelection($editor, [string]$json, [string]$lua) {
    $originalLua = [IO.File]::ReadAllText($lua)
    $originalJson = [IO.File]::ReadAllText($json)
    $source = @'
local basis = Placement3D(Point3D(10,0,0), Vector3D(0,0,1), Vector3D(1,0,0)):Shift(40,0,0)
local copy = basis:Clone():Shift(400,0,0)
local body = CreateRightCircularCylinder(20,120,basis)
local result = ModelGeometry()
result:AddSolid(body)
Style.SetDetailedGeometry(result)
'@
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $folder = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $tree = $editor.FindName('Constructions')
    $scene = $editor.FindName('Scene')
    $card = $editor.FindName('ModelingDraft')
    $outline = $scene.FindName('LocalBasisOutline')
    $axisX = $scene.FindName('LocalBasisX')
    $axisY = $scene.FindName('LocalBasisY')
    $axisZ = $scene.FindName('LocalBasisZ')
    $view = $scene.FindName('Viewport')
    $camera = $view.Camera
    $oldPosition = $camera.Position
    $oldDirection = $camera.LookDirection
    $oldUp = $camera.UpDirection
    $pick = $scene.GetType().GetMethod('SelectAt', $flags)
    $hit = $scene.GetType().GetMethod('HitSceneGuide', $flags)
    $hover = $scene.GetType().GetMethod('UpdateVisibilityHover', $flags)
    $additive = $scene.GetType().GetProperty('AdditiveSelection', $flags).GetSetMethod($true)
    $guides = $scene.GetType().GetField('_basisGuides', $flags).GetValue($scene)
    try {
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not open basis selection fixture.'
        Clear-ConstructionSelection $tree
        $first = $tree.Items | Where-Object { $_.Node.Name -ceq 'basis' }
        $copy = $tree.Items | Where-Object { $_.Node.Name -ceq 'copy' }
        $shift = $first.Inputs | Where-Object Icon -eq 'Shift'
        $body = $tree.Items | Where-Object { $_.Node.Name -ceq 'body' }
        $camera.Position = [Windows.Media.Media3D.Point3D]::new(250, -600, 800)
        $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(0, 600, -800)
        $camera.UpDirection = [Windows.Media.Media3D.Vector3D]::new(0, 0, 1)
        $editor.UpdateLayout()
        Assert ($guides.Count -eq 2 -and $outline.Points.Count -eq 0) 'All visible bases need independent, initially unselected halo markers.'
        $guide = $guides[$first.Node.Id]
        Assert ($null -eq $scene.FindName('BasisMarkersOverlay') -and $null -eq $guide.GetType().GetField('_marker', $flags)) 'A coordinate system must not render a circular marker.'
        $point = Get-BasisHaloPoint $guide $flags
        $projectedOrigin = $guide.GetType().GetField('_origin', $flags).GetValue($guide)
        $outside = [Windows.Point]::new($projectedOrigin.X, $projectedOrigin.Y + 10)
        Assert ($hit.Invoke($scene, @($outside)).Item1 -ne $first.Node.Id) 'Invisible halo exceeded the common 9-pixel hit radius.'
        [void]$hover.Invoke($scene, @($point, $false))
        Assert ($view.ToolTip -ceq 'basis' -and $hit.Invoke($scene, @($point)).Item1 -eq $first.Node.Id) 'Hover/pick of the basis halo did not resolve its semantic identity.'
        [void]$pick.Invoke($scene, @($point))
        $editor.UpdateLayout()
        Assert ($first.IsSelectedInSet -and $card.IsVisible -and $card.SelectedItem.Header -ceq 'Система координат' -and
            $outline.Points.Count -eq 6 -and @($outline.Points | Where-Object X -eq 50).Count -eq 5) 'Clicking a halo did not select the transformed basis root and show its three axis outlines.'
        Assert ($outline.Color -eq $scene.FindName('SelectedEdges').Color -and $outline.Thickness -gt $axisX.Thickness -and
            $outline.DepthOffset -lt $axisX.DepthOffset -and
            $axisX.Color -eq $scene.FindResource('SceneAxisXColor') -and
            $axisY.Color -eq $scene.FindResource('SceneAxisYColor') -and
            $axisZ.Color -eq $scene.FindResource('SceneAxisZColor')) 'Selected basis lost RGB axes or did not use the solid selection color as an outline.'

        # The existing transform row represents the same physical basis.
        Select-ConstructionRow $tree $shift ([Windows.Input.ModifierKeys]::None)
        $editor.UpdateLayout()
        Assert ($shift.IsSelectedInSet -and $outline.Points.Count -eq 6 -and $outline.Points[0].X -eq 50) 'Selecting a basis transform did not outline its terminal frame.'
        $point = Get-BasisHaloPoint $guides[$first.Node.Id] $flags
        [void]$additive.Invoke($scene, @($true))
        try { [void]$pick.Invoke($scene, @($point)) }
        finally { [void]$additive.Invoke($scene, @($false)) }
        Assert (-not $first.IsSelectedInSet -and -not $shift.IsSelectedInSet -and $outline.Points.Count -eq 0) 'Ctrl-click on the same halo failed to toggle the transform selection off.'

        Select-ConstructionRow $tree $copy ([Windows.Input.ModifierKeys]::None)
        $editor.UpdateLayout()
        Assert ($copy.IsSelectedInSet -and $outline.Points.Count -eq 6 -and $outline.Points[0].X -eq 450) 'Selecting a copy in the tree did not outline only the copy.'
        $point = Get-BasisHaloPoint $guides[$first.Node.Id] $flags
        [void]$additive.Invoke($scene, @($true))
        try { [void]$pick.Invoke($scene, @($point)) }
        finally { [void]$additive.Invoke($scene, @($false)) }
        Assert ($first.IsSelectedInSet -and $copy.IsSelectedInSet -and $outline.Points.Count -eq 12) 'Ctrl-click did not add the independent basis to existing selection.'

        # Camera changes must move the screen-space halo without changing the model.
        $pointBefore = Get-BasisHaloPoint $guides[$first.Node.Id] $flags
        $camera.Position = [Windows.Media.Media3D.Point3D]::new(250, -1000, 1200)
        $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(0, 1000, -1200)
        $editor.UpdateLayout()
        $point = Get-BasisHaloPoint $guides[$first.Node.Id] $flags
        $origin = [HelixToolkit.Wpf.Viewport3DHelper]::Point3DtoPoint2D($view.Viewport, [Windows.Media.Media3D.Point3D]::new(50,0,0))
        Assert (($point - $pointBefore).Length -gt 1 -and [Math]::Abs($point.X - $origin.X) -lt 0.1 -and
            [Math]::Abs($point.Y - $origin.Y - 7) -lt 0.1 -and $hit.Invoke($scene, @($point)).Item1 -eq $first.Node.Id) 'Camera movement left the halo or its hit location at a stale pixel.'

        # Arrange a narrower viewport, exercising the inner viewport SizeChanged
        # path as well as CameraChanged. The invisible hit area must retain the same radius.
        $pane = $editor.FindName('ConstructionPane')
        $paneWidth = $pane.ActualWidth
        $viewWidth = $view.Viewport.ActualWidth
        try {
            Move-PaneSplitter $editor 'ConstructionSplitter' 100 0
            Assert ($view.Viewport.ActualWidth -lt $viewWidth - 10) 'Could not narrow the viewport for basis halo projection.'
            $point = Get-BasisHaloPoint $guides[$first.Node.Id] $flags
            $origin = [HelixToolkit.Wpf.Viewport3DHelper]::Point3DtoPoint2D($view.Viewport, [Windows.Media.Media3D.Point3D]::new(50,0,0))
            Assert ([Math]::Abs($point.X - $origin.X) -lt 0.1 -and [Math]::Abs($point.Y - $origin.Y - 7) -lt 0.1 -and
                $hit.Invoke($scene, @($point)).Item1 -eq $first.Node.Id) 'Viewport resize left the halo or its hit location at a stale pixel.'
        } finally {
            Move-PaneSplitter $editor 'ConstructionSplitter' ($paneWidth - $pane.ActualWidth) 0
        }

        Clear-ConstructionSelection $tree
        $editor.UpdateLayout()
        $point = Get-BasisHaloPoint $guides[$first.Node.Id] $flags
        [void]$hover.Invoke($scene, @($point, $false))
        $createMenu = $scene.GetType().GetMethod('CreateVisibilityMenu', $flags)
        $menu = $createMenu.Invoke($scene, @($first.Node.Id, $null))
        Assert (-not $menu.Items[0].IsEnabled -and $menu.Items[1].IsEnabled) 'A visible basis halo did not expose Hide.'
        $menu.Items[1].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.MenuItem]::ClickEvent))
        Assert ($first.VisibilityState -ceq 'Hidden' -and $body.VisibilityState -ceq 'Visible' -and
            $copy.VisibilityState -ceq 'Visible' -and -not $guides.ContainsKey($first.Node.Id) -and
            $null -eq $hit.Invoke($scene, @($point)).Item1 -and $null -eq $view.ToolTip -and
            $outline.Points.Count -eq 0) 'Hiding the basis via its scene context left a pickable halo or hid unrelated objects.'
        Select-ConstructionRow $tree $first ([Windows.Input.ModifierKeys]::None)
        Assert ($outline.Points.Count -eq 0 -and -not $guides.ContainsKey($first.Node.Id)) 'Selecting a hidden basis in the tree resurrected it.'
        Toggle-ConstructionVisibility $editor $first
        Assert ($guides.ContainsKey($first.Node.Id) -and $outline.Points.Count -eq 6) 'Showing the selected basis did not restore its halo and contour.'

        # The currently edited basis uses the draft placement rather than the
        # stale accepted marker/outline. Esc discards it without touching Lua.
        $field = Get-ModelingField $editor $card 0
        $field.Text = '200'
        Finish-ModelingInput $field
        $guide = $guides[$first.Node.Id]
        $segments = $guide.GetType().GetProperty('Segments', $flags).GetValue($guide)
        Assert ($outline.Points.Count -eq 6 -and $outline.Points[0].X -eq 240 -and
            $segments[0] -eq $outline.Points[0]) 'Draft basis halo and contour did not follow edited axes.'
        Invoke-ModelingKey $field Escape
        Assert ($outline.Points.Count -eq 6 -and $outline.Points[0].X -eq 50 -and
            [IO.File]::ReadAllText($lua) -ceq $source -and [IO.File]::ReadAllText($json) -ceq $originalJson) 'Cancel/selection/visibility changed saved data or failed to restore the accepted guide.'
    } finally {
        $camera.Position = $oldPosition
        $camera.LookDirection = $oldDirection
        $camera.UpDirection = $oldUp
        [IO.File]::WriteAllText($lua, $originalLua)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore template after basis selection checks.'
    }
}
