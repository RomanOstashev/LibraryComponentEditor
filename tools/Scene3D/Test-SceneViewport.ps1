function Test-WorkPlaneGrid($scene) {
    $minor = $scene.FindName('MinorGrid')
    $major = $scene.FindName('MajorGrid')
    $gridColor = [Windows.Media.ColorConverter]::ConvertFromString('#A9B4BE')
    Assert ($minor.Color -eq $gridColor -and $major.Color -eq $gridColor -and
        $major.Thickness -gt $minor.Thickness) 'The millimetre grid has incorrect colours or weights.'

    $minorIndex = 0
    $majorIndex = 0
    foreach ($coordinate in (-25..25 | ForEach-Object { $_ * 100 })) {
        if ($coordinate % 1000 -eq 0) {
            $lines = $major.Points
            $index = $majorIndex
            $majorIndex += 4
        } else {
            $lines = $minor.Points
            $index = $minorIndex
            $minorIndex += 4
        }
        Assert ($lines[$index] -eq [Windows.Media.Media3D.Point3D]::new($coordinate, -2500, 0) -and
            $lines[$index + 1] -eq [Windows.Media.Media3D.Point3D]::new($coordinate, 2500, 0) -and
            $lines[$index + 2] -eq [Windows.Media.Media3D.Point3D]::new(-2500, $coordinate, 0) -and
            $lines[$index + 3] -eq [Windows.Media.Media3D.Point3D]::new(2500, $coordinate, 0)) "Incorrect XY grid line at $coordinate mm."
    }
    Assert ($minor.Points.Count -eq $minorIndex -and $major.Points.Count -eq $majorIndex) 'Unexpected extra grid lines.'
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

function Test-SceneCamera($viewport) {
    $camera = $viewport.Camera
    $controller = $viewport.CameraController
    $origin = [Windows.Media.Media3D.Point3D]::new(0, 0, 0)
    Assert ($camera -is [Windows.Media.Media3D.PerspectiveCamera] -and $controller -and
        [Windows.Media.Media3D.Point3D]::Add($camera.Position, $camera.LookDirection) -eq $origin) 'The perspective camera does not start at the expected target.'

    $bindings = @($controller.InputBindings | Where-Object { $_.Gesture })
    $rotate = @($bindings | Where-Object { $_.Command -eq [HelixToolkit.Wpf.CameraController]::RotateCommand })
    $pan = @($bindings | Where-Object { $_.Command -eq [HelixToolkit.Wpf.CameraController]::PanCommand })
    Assert ($rotate.Count -eq 1 -and $rotate[0].Gesture.MouseAction -eq 'LeftClick' -and
        $rotate[0].Gesture.Modifiers -eq 'None') "Incorrect rotate binding. Configured: $($viewport.RotateGesture.MouseAction), actual: $($rotate.Gesture.MouseAction -join ', '), bindings: $($bindings.Count)."
    Assert ($pan.Count -eq 1 -and $pan[0].Gesture.MouseAction -eq 'MiddleClick' -and
        $pan[0].Gesture.Modifiers -eq 'None') "Incorrect pan binding. Configured: $($viewport.PanGesture.MouseAction), actual: $($pan.Gesture.MouseAction -join ', '), bindings: $($bindings.Count)."

    $position = $camera.Position
    $controller.AddRotateForce(15.0, 5.0)
    $target = [Windows.Media.Media3D.Point3D]::Add($camera.Position, $camera.LookDirection)
    Assert ($camera.Position -ne $position -and [Windows.Media.Media3D.Point3D]::Subtract($target, $origin).Length -lt 0.001) 'Orbit did not keep its target.'

    $position = $camera.Position
    $direction = $camera.LookDirection
    $controller.AddPanForce(12.0, -8.0)
    Assert ($camera.Position -ne $position -and $camera.LookDirection -eq $direction) 'Pan did not translate the camera.'

    $distance = $camera.LookDirection.Length
    $wheel = [Windows.Input.MouseWheelEventArgs]::new([Windows.Input.Mouse]::PrimaryDevice, [Environment]::TickCount, 120)
    $wheel.RoutedEvent = [Windows.Input.Mouse]::MouseWheelEvent
    $controller.RaiseEvent($wheel)
    Assert ($wheel.Handled -and $camera.LookDirection.Length -lt $distance) 'Scrolling up did not zoom in.'

    $distance = $camera.LookDirection.Length
    $wheel = [Windows.Input.MouseWheelEventArgs]::new([Windows.Input.Mouse]::PrimaryDevice, [Environment]::TickCount, -120)
    $wheel.RoutedEvent = [Windows.Input.Mouse]::MouseWheelEvent
    $controller.RaiseEvent($wheel)
    Assert ($wheel.Handled -and $camera.LookDirection.Length -gt $distance) 'Scrolling down did not zoom out.'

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

    Test-WorkPlaneGrid $scene
    Test-SceneAxes $scene
    Test-SceneCamera $viewport
}
