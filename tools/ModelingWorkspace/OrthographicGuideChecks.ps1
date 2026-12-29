function Switch-GuideProjection($view) {
    $expected = -not $view.Orthographic
    # Invoke the existing Ctrl+Shift+O routed command, not a private camera method.
    $command = [HelixToolkit.Wpf.HelixViewport3D]::OrthographicToggleCommand
    Assert ($command.CanExecute($null, $view)) 'Projection toggle command is unavailable.'
    $command.Execute($null, $view)
    [void]$view.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
    Assert ($view.Orthographic -eq $expected) 'Projection command did not toggle the camera.'
}

function Test-GuideMeshInDepth($axis, $view) {
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    # Update the actual Helix screen-space mesh used for painting; checking only
    # the original line Point3DCollection misses near-plane clipping of its quads.
    [void]$axis.GetType().GetMethod('UpdateTransforms', $flags).Invoke($axis, $null)
    [void]$axis.GetType().GetMethod('UpdateGeometry', $flags).Invoke($axis, $null)
    $positions = $axis.Content.Geometry.Positions
    if ($positions.Count -lt 4) { return $false }
    $matrix = [HelixToolkit.Wpf.CameraHelper]::GetTotalTransform($view.Camera,
        $view.Viewport.ActualWidth / $view.Viewport.ActualHeight)
    foreach ($point in $positions) {
        $clip = $matrix.Transform([Windows.Media.Media3D.Point4D]::new($point.X, $point.Y, $point.Z, 1))
        if ([double]::IsNaN($clip.Z) -or [double]::IsInfinity($clip.Z) -or
            [double]::IsNaN($clip.W) -or [double]::IsInfinity($clip.W) -or
            $clip.W -le 0 -or $clip.Z -lt 0 -or $clip.Z -gt $clip.W) { return $false }
    }
    return $true
}

function Test-OrthographicGuides($editor, [string]$json, [string]$lua) {
    $originalLua = [IO.File]::ReadAllText($lua)
    $originalJson = [IO.File]::ReadAllText($json)
    $source = @'
local basis = Placement3D(Point3D(-150,0,0), Vector3D(0,0,1), Vector3D(1,0,0))
local block = CreateBlock(100,100,100)
Style.GetPort("OrthoPort"):SetPlacement(Placement3D(Point3D(150,0,50), Vector3D(1,0,0), Vector3D(0,0,-1)))
local result = ModelGeometry()
result:AddSolid(block)
Style.SetDetailedGeometry(result)
'@
    $parameters = $originalJson | ConvertFrom-Json
    $parameters.ports = @(@{ name = 'OrthoPort'; text = 'OrthoPort'; flowDirection = 'InletAndOutlet'; systemCategories = @('PowerCircuit') })
    $fixtureJson = $parameters | ConvertTo-Json -Depth 8
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $folder = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $tree = $editor.FindName('Constructions')
    $scene = $editor.FindName('Scene')
    $view = $scene.FindName('Viewport')
    $originalCamera = $view.Camera
    $oldPosition = $originalCamera.Position
    $oldDirection = $originalCamera.LookDirection
    $oldUp = $originalCamera.UpDirection
    $oldNear = $originalCamera.NearPlaneDistance
    $oldFar = $originalCamera.FarPlaneDistance
    $oldFov = $originalCamera.FieldOfView
    $basisGuides = $scene.GetType().GetField('_basisGuides', $flags).GetValue($scene)
    $portGuides = $scene.GetType().GetField('_portGuides', $flags).GetValue($scene)
    $hit = $scene.GetType().GetMethod('HitSceneGuide', $flags)
    $pick = $scene.GetType().GetMethod('SelectAt', $flags)
    try {
        Assert (-not $view.Orthographic) 'Expected perspective at the start of the projection fixture.'
        [IO.File]::WriteAllText($json, $fixtureJson)
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not open orthographic guide fixture.'
        Clear-ConstructionSelection $tree
        $basisRow = $tree.Items | Where-Object { $_.Node.Name -ceq 'basis' }
        $portRow = $tree.Items | Where-Object { $_.Icon -ceq 'Port' -and $_.Hint -ceq 'OrthoPort' }
        Assert ($basisRow -and $portRow -and $basisGuides.Count -eq 1 -and $portGuides.Count -eq 1) 'Fixture did not expose both guides.'
        $port = $portGuides['OrthoPort']
        $marker = $port.GetType().GetField('_marker', $flags).GetValue($port)
        $portScreenField = $port.GetType().GetField('_origin', $flags)
        $portArrowField = $port.GetType().GetField('_arrow', $flags)
        $basisGuide = $basisGuides[$basisRow.Node.Id]
        $basisScreenField = $basisGuide.GetType().GetField('_origin', $flags)

        # A previous fit can extend the perspective clip range beyond the default
        # far plane. The port and basis must not be clipped out when toggling.
        $camera = $view.Camera
        $camera.FarPlaneDistance = 2000000
        $camera.Position = [Windows.Media.Media3D.Point3D]::new(0, -1500000, 0)
        $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(0, 1500000, 0)
        $camera.UpDirection = [Windows.Media.Media3D.Vector3D]::new(0, 0, 1)
        $editor.UpdateLayout()
        Assert ($marker.Visibility -eq 'Visible' -and $null -ne $basisScreenField.GetValue($basisGuide)) 'Far perspective guides were not projected before switching.'
        Switch-GuideProjection $view
        $farGuidesSurvived = $marker.Visibility -eq 'Visible' -and
            $null -ne $basisScreenField.GetValue($basisGuide) -and $view.Camera.FarPlaneDistance -eq 2000000

        # Zoom back to a normal editing distance. A fixed depth offset greater
        # than the normalized depth clips all three axis quads in orthographic mode.
        $camera = $view.Camera
        $camera.FarPlaneDistance = $oldFar
        $camera.Position = [Windows.Media.Media3D.Point3D]::new(500, -700, 800)
        $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(-500, 700, -800)
        $camera.UpDirection = [Windows.Media.Media3D.Vector3D]::new(0, 0, 1)
        $camera.Width = 1000
        $editor.UpdateLayout()
        $clippedAxes = @(('LocalBasisX', 'LocalBasisY', 'LocalBasisZ') | Where-Object {
            -not (Test-GuideMeshInDepth ($scene.FindName($_)) $view)
        })
        Assert ($farGuidesSurvived -and $clippedAxes.Count -eq 0) "Orthographic regression: far guides survived=$farGuidesSurvived; clipped axes=$($clippedAxes -join ', ')."

        foreach ($mode in 'Orthographic', 'Perspective') {
            if ($mode -eq 'Perspective') { Switch-GuideProjection $view }
            $editor.UpdateLayout()
            $portPoint = $portScreenField.GetValue($port)
            $basisPoint = $basisScreenField.GetValue($basisGuide)
            $expectedPort = [HelixToolkit.Wpf.Viewport3DHelper]::Point3DtoPoint2D($view.Viewport,
                [Windows.Media.Media3D.Point3D]::new(150,0,50))
            $expectedBasis = [HelixToolkit.Wpf.Viewport3DHelper]::Point3DtoPoint2D($view.Viewport,
                [Windows.Media.Media3D.Point3D]::new(-150,0,0))
            Assert ($null -ne $portPoint -and $marker.Visibility -eq 'Visible' -and
                $portArrowField.GetValue($port).Visibility -eq 'Visible' -and
                ($portPoint - $expectedPort).Length -lt 0.1 -and
                $null -ne $basisPoint -and ($basisPoint - $expectedBasis).Length -lt 0.1) "$mode left the port or basis projection stale."
            Assert ($hit.Invoke($scene, @($portPoint)).Item2 -ceq 'OrthoPort' -and
                $hit.Invoke($scene, @($basisPoint)).Item1 -eq $basisRow.Node.Id) "$mode lost guide picking."
            [void]$pick.Invoke($scene, @($basisPoint))
            $editor.UpdateLayout()
            Assert ($basisRow.IsSelectedInSet -and (Test-GuideMeshInDepth ($scene.FindName('LocalBasisOutline')) $view)) "$mode lost the selected axis outline."
            [void]$pick.Invoke($scene, @($portPoint))
            $editor.UpdateLayout()
            Assert ($portRow.IsSelectedInSet) "$mode lost port selection."
            Clear-ConstructionSelection $tree
            Toggle-ConstructionVisibility $editor $basisRow
            Assert ($basisGuides.Count -eq 0 -and $scene.FindName('LocalBasisX').Points.Count -eq 0) "$mode showed a hidden basis."
            Toggle-ConstructionVisibility $editor $portRow
            Assert ($portGuides.Count -eq 0) "$mode showed a hidden port."
            Switch-GuideProjection $view
            Assert ($basisGuides.Count -eq 0 -and $portGuides.Count -eq 0 -and
                $scene.FindName('LocalBasisX').Points.Count -eq 0) 'Projection switch resurrected a hidden guide.'
            Switch-GuideProjection $view
            Toggle-ConstructionVisibility $editor $basisRow
            Toggle-ConstructionVisibility $editor $portRow
            $basisGuide = $basisGuides[$basisRow.Node.Id]
            $port = $portGuides['OrthoPort']
            $marker = $port.GetType().GetField('_marker', $flags).GetValue($port)
            Assert ($basisGuide -and $port -and $marker.Visibility -eq 'Visible') "$mode did not restore hidden guides."
            Assert ([IO.File]::ReadAllText($lua) -ceq $source -and [IO.File]::ReadAllText($json) -ceq $fixtureJson) "$mode changed template sources."
        }
    } finally {
        if ($view.Orthographic) {
            $view.Camera.NearPlaneDistance = $oldNear
            $view.Camera.FarPlaneDistance = $oldFar
            Switch-GuideProjection $view
        }
        $camera = $view.Camera
        $camera.NearPlaneDistance = $oldNear
        $camera.FarPlaneDistance = $oldFar
        $camera.Position = $oldPosition
        $camera.LookDirection = $oldDirection
        $camera.UpDirection = $oldUp
        $camera.FieldOfView = $oldFov
        [IO.File]::WriteAllText($json, $originalJson)
        [IO.File]::WriteAllText($lua, $originalLua)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore template after orthographic guide checks.'
    }
}
