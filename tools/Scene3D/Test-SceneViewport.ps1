function Get-GridStrokes($grid) {
    [void]$grid.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
    $drawing = [Windows.Media.VisualTreeHelper]::GetDrawing($grid)
    return $drawing.Children
}

function Test-GridLayout($grid) {
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $minor = $grid.GetType().GetProperty('MinorLines', $flags).GetValue($grid)
    $major = $grid.GetType().GetProperty('MajorLines', $flags).GetValue($grid)
    $minorIndex = 0
    $majorIndex = 0
    foreach ($coordinate in (-30..30 | ForEach-Object { $_ * 100 })) {
        if ($coordinate % 1000 -eq 0) {
            $lines = $major
            $index = $majorIndex
            $majorIndex += 4
        } else {
            $lines = $minor
            $index = $minorIndex
            $minorIndex += 4
        }
        Assert ($lines[$index] -eq [Windows.Media.Media3D.Point3D]::new($coordinate, -3000, 0) -and
            $lines[$index + 1] -eq [Windows.Media.Media3D.Point3D]::new($coordinate, 3000, 0) -and
            $lines[$index + 2] -eq [Windows.Media.Media3D.Point3D]::new(-3000, $coordinate, 0) -and
            $lines[$index + 3] -eq [Windows.Media.Media3D.Point3D]::new(3000, $coordinate, 0)) "Incorrect XY grid line at $coordinate mm."
    }
    Assert ($minor.Count -eq $minorIndex -and $major.Count -eq $majorIndex) 'Unexpected extra grid lines.'
}

function Test-GridProjection($grid, $viewport) {
    $gridColor = [Windows.Media.ColorConverter]::ConvertFromString('#A9B4BE')
    $initial = @(Get-GridStrokes $grid)
    $widths = @($initial.Pen.Thickness | Sort-Object -Unique)
    Assert ($widths.Length -eq 2 -and $widths[0] -eq 0.6 -and $widths[1] -eq 1.1) 'The projected grid has incorrect line weights.'

    # Bring the near plane through the grid, with portions of the original lines behind the camera.
    $camera = $viewport.Camera
    $camera.Position = [Windows.Media.Media3D.Point3D]::new(18, -24, 18)
    $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(-18, 24, -18)
    $close = @(Get-GridStrokes $grid)
    Assert ($close.Count -gt 0 -and $close.Count -lt $initial.Count) 'Zooming did not clip the grid to the visible area.'

    foreach ($stroke in ($initial + $close)) {
        Assert ($stroke -is [Windows.Media.GeometryDrawing] -and $stroke.Geometry) 'Expected a grid stroke in the visual.'
        $pen = $stroke.Pen
        $geometry = $stroke.Geometry.GetFlattenedPathGeometry()
        Assert ($geometry.Figures.Count -eq 1 -and -not $geometry.Figures[0].IsClosed -and
            $geometry.Figures[0].Segments.Count -eq 1) "Expected a single open screen line. Geometry: $geometry."
        Assert ($pen.Brush.Color -eq $gridColor -and ($pen.Thickness -eq 0.6 -or $pen.Thickness -eq 1.1)) "Unexpected grid pen colour $($pen.Brush.Color) or thickness $($pen.Thickness)."
        $figure = $geometry.Figures[0]
        $segment = $figure.Segments[0]
        Assert ($segment -is [Windows.Media.LineSegment] -or
            ($segment -is [Windows.Media.PolyLineSegment] -and $segment.Points.Count -eq 1)) 'Expected a straight grid line with two endpoints.'
        $end = if ($segment -is [Windows.Media.LineSegment]) { $segment.Point } else { $segment.Points[0] }
        foreach ($point in $figure.StartPoint, $end) {
            Assert ($point.X -ge -0.01 -and $point.X -le $grid.ActualWidth + 0.01 -and
                $point.Y -ge -0.01 -and $point.Y -le $grid.ActualHeight + 0.01) 'A grid line was projected outside the viewport.'
        }
    }

    Reset-SceneCamera $viewport
}

function Test-SceneAxes($scene) {
    $origin = [Windows.Media.Media3D.Point3D]::new(0, 0, 0)
    $colors = '#FA6660', '#3A9900', '#3F82FF'
    $ends = [Windows.Media.Media3D.Point3D]::new(1000, 0, 0),
        [Windows.Media.Media3D.Point3D]::new(0, 1000, 0), [Windows.Media.Media3D.Point3D]::new(0, 0, 1000)
    $names = 'AxisX', 'AxisY', 'AxisZ'
    for ($i = 0; $i -lt $names.Length; $i++) {
        $axis = $scene.FindName($names[$i])
        Assert ($axis.Points.Count -eq 2 -and $axis.Points[0] -eq $origin -and $axis.Points[1] -eq $ends[$i] -and
            $axis.Color -eq [Windows.Media.ColorConverter]::ConvertFromString($colors[$i])) "Incorrect origin or colour for $($names[$i])."
    }
}

function Assert-CameraGesture($controller, $command, [Windows.Input.MouseAction]$action) {
    $gestures = @($controller.InputBindings | Where-Object { $_.Command -eq $command } |
        ForEach-Object Gesture | Where-Object { $_ -is [Windows.Input.MouseGesture] -and $_.MouseAction -eq $action })
    Assert ($gestures.Count -eq 1) "Expected one active camera binding for $action. Found $($gestures.Count)."
    $modifiers = $gestures[0].Modifiers
    Assert ($modifiers -eq [Windows.Input.ModifierKeys]::None) "The camera action $action requires modifiers: $modifiers."
}

function Test-SceneCamera($viewport) {
    $camera = $viewport.Camera
    $controller = $viewport.CameraController
    $origin = [Windows.Media.Media3D.Point3D]::new(0, 0, 0)
    Assert ($camera -is [Windows.Media.Media3D.PerspectiveCamera] -and $controller -and
        [Windows.Media.Media3D.Point3D]::Add($camera.Position, $camera.LookDirection) -eq $origin) 'The perspective camera does not start at the expected target.'

    Assert-CameraGesture $controller ([HelixToolkit.Wpf.CameraController]::RotateCommand) ([Windows.Input.MouseAction]::RightClick)
    Assert-CameraGesture $controller ([HelixToolkit.Wpf.CameraController]::PanCommand) ([Windows.Input.MouseAction]::MiddleClick)

    $arrow = [Windows.Input.Cursors]::Arrow
    Assert ($controller.RotateCursor -eq $arrow -and $controller.PanCursor -eq $arrow -and
        $controller.ZoomCursor -eq $arrow -and $controller.ZoomRectangleCursor -eq $arrow -and
        $controller.ChangeFieldOfViewCursor -eq $arrow) 'A camera gesture still changes the pointer shape.'
    $cube = $viewport.Template.FindName('PART_ViewCubeViewport', $viewport)
    Assert ($cube -and -not $cube.IsVisible -and -not $controller.ShowCameraTarget) 'The view cube and camera target must be hidden.'

    $position = $camera.Position
    $controller.AddRotateForce(15.0, 5.0)
    $target = [Windows.Media.Media3D.Point3D]::Add($camera.Position, $camera.LookDirection)
    Assert ($camera.Position -ne $position -and [Windows.Media.Media3D.Point3D]::Subtract($target, $origin).Length -lt 0.001) 'Orbit did not keep its target.'

    $position = $camera.Position
    $direction = $camera.LookDirection
    $controller.AddPanForce(12.0, -8.0)
    Assert ($camera.Position -ne $position -and $camera.LookDirection -eq $direction) 'Pan did not translate the camera.'

    $distance = $camera.LookDirection.Length
    Invoke-SceneWheel $controller 120
    Assert ($camera.LookDirection.Length -lt $distance) 'Scrolling up did not zoom in.'

    $distance = $camera.LookDirection.Length
    Invoke-SceneWheel $controller -120
    Assert ($camera.LookDirection.Length -gt $distance) 'Scrolling down did not zoom out.'

    Reset-SceneCamera $viewport
}

function Invoke-SceneWheel($controller, [int]$delta) {
    $wheel = [Windows.Input.MouseWheelEventArgs]::new([Windows.Input.Mouse]::PrimaryDevice, [Environment]::TickCount, $delta)
    $wheel.RoutedEvent = [Windows.Input.Mouse]::MouseWheelEvent
    $controller.RaiseEvent($wheel)
    Assert $wheel.Handled "The scene did not handle wheel input ($delta)."
}

function Reset-SceneCamera($viewport) {
    $camera = $viewport.Camera
    $camera.Position = $viewport.DefaultCamera.Position
    $camera.LookDirection = $viewport.DefaultCamera.LookDirection
    $camera.UpDirection = $viewport.DefaultCamera.UpDirection
}

function Test-SceneViewport($editor, [string]$pluginDirectory) {
    $editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
    $scene = $editor.FindName('Scene')
    $viewport = $scene.FindName('Viewport')
    Assert ($viewport.IsVisible -and $viewport.ActualWidth -gt 0 -and $viewport.ActualHeight -gt 0) 'The 3D viewport did not open.'

    $notice = 'HelixToolkit.Wpf.LICENSE.txt'
    $expectedLicense = Get-FileHash -LiteralPath (Join-Path $PSScriptRoot "../../third-party/$notice")
    $installedLicense = Get-FileHash -LiteralPath (Join-Path $pluginDirectory $notice)
    Assert ($expectedLicense.Hash -eq $installedLicense.Hash) 'The installed Helix Toolkit license differs from the source.'

    $grid = $scene.FindName('GridLines')
    Assert (-not $grid.IsHitTestVisible) 'The grid must let camera input pass through.'
    Test-GridLayout $grid
    Test-GridProjection $grid $viewport
    Test-SceneAxes $scene
    $lights = $scene.FindName('SceneLights').Content.Children
    $ambient = $lights[0]
    $key = $lights[1]
    $fill = $lights[2]
    $defaultDirection = $viewport.DefaultCamera.LookDirection
    $alignment = [Windows.Media.Media3D.Vector3D]::DotProduct($key.Direction, $defaultDirection) /
        ($key.Direction.Length * $defaultDirection.Length)
    Assert ($lights.Count -eq 3 -and $ambient -is [Windows.Media.Media3D.AmbientLight] -and
        $ambient.Color.R -gt 101 -and $fill.Color.ScR -gt 0 -and $fill.Color.ScR -lt $key.Color.ScR -and
        [Windows.Media.Media3D.Vector3D]::Add($key.Direction, $fill.Direction).Length -eq 0 -and
        $alignment -gt 0.99 -and $alignment -lt 1 -and
        $key.Direction.Y -gt [Math]::Max([Math]::Abs($key.Direction.X), [Math]::Abs($key.Direction.Z))) 'The lighting does not keep the negative Y face bright and fill the shadow side.'
    $shades = foreach ($light in $key, $fill) {
        foreach ($component in $light.Direction.X, $light.Direction.Y, $light.Direction.Z) {
            [Math]::Round($ambient.Color.ScR + $light.Color.ScR * [Math]::Abs($component) / $light.Direction.Length, 3)
        }
    }
    Assert (@($shades | Sort-Object -Unique).Count -eq 6) 'The box lighting does not produce six distinct shades.'
    Assert-CameraGesture $viewport.CameraController ([HelixToolkit.Wpf.CameraController]::ResetCameraCommand) ([Windows.Input.MouseAction]::MiddleDoubleClick)
    Test-SceneCamera $viewport
}
