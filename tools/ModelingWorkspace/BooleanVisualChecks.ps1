function Get-BooleanEdgeLength($points, [scriptblock]$matches) {
    [double]$length = 0
    for ($i = 0; $i -lt $points.Count; $i += 2) {
        $a = $points[$i]
        $b = $points[$i + 1]
        if (& $matches $a $b) { $length += ($b - $a).Length }
    }
    return $length
}

# A volume check alone misses near-zero-thickness artifacts across coincident cutter caps.
function Assert-OpenBooleanHoles($mesh) {
    for ($axis = 0; $axis -lt 3; $axis++) {
        $origin = @(0, 0, 50)
        foreach ($face in @(-50, 50)) {
            for ($i = 0; $i -lt $mesh.TriangleIndices.Count; $i += 3) {
                $a = $mesh.Positions[$mesh.TriangleIndices[$i]]
                $b = $mesh.Positions[$mesh.TriangleIndices[$i + 1]]
                $c = $mesh.Positions[$mesh.TriangleIndices[$i + 2]]
                $vertices = @(@($a.X, $a.Y, $a.Z), @($b.X, $b.Y, $b.Z), @($c.X, $c.Y, $c.Z))
                if ([Math]::Abs($vertices[0][$axis] - $origin[$axis] - $face) -gt 1e-8 -or
                    [Math]::Abs($vertices[1][$axis] - $origin[$axis] - $face) -gt 1e-8 -or
                    [Math]::Abs($vertices[2][$axis] - $origin[$axis] - $face) -gt 1e-8) { continue }
                [double]$radialSquared = 0
                foreach ($perpendicular in @(0, 1, 2)) {
                    if ($perpendicular -eq $axis) { continue }
                    $center = ($vertices[0][$perpendicular] + $vertices[1][$perpendicular] + $vertices[2][$perpendicular]) / 3 - $origin[$perpendicular]
                    $radialSquared += $center * $center
                }
                # The inscribed radius of the 64-sided cylindrical preview is ~19.976 mm.
                Assert ($radialSquared -ge 19.97 * 19.97) "A surface triangle blocks the through-hole on axis $axis at face $face."
            }
        }
    }
}

# The result contract must distinguish invalid operands from a successful empty mesh.
function Test-BooleanPreviewDiagnostics($editor) {
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $sources = $editor.FindName('SourcesPane')
    $preview = $sources.GetType().GetMethod('PreviewBoolean', $flags)
    $arguments = [object[]]::new(2)
    $arguments[0] = 'Intersect'
    $arguments[1] = [Guid[]]@([Guid]::Empty)
    $invalidCount = $preview.Invoke($sources, $arguments)
    Assert ($null -eq $invalidCount.Item1 -and $invalidCount.Item2 -ceq 'Операция Intersect: недопустимое число операндов (1). Выберите два тела.') 'Invalid operand count is not diagnosed.'
    $arguments[1] = [Guid[]]@([Guid]::Empty, [Guid]::Empty)
    $missingMesh = $preview.Invoke($sources, $arguments)
    Assert ($null -eq $missingMesh.Item1 -and $missingMesh.Item2 -ceq 'Не удалось построить сетку операнда. Проверьте геометрию выбранных тел.') 'Missing operand mesh is not diagnosed.'
    $arguments[0] = 'Unite'
    $arguments[1] = [Guid[]]@()
    $invalidUnion = $preview.Invoke($sources, $arguments)
    Assert ($null -eq $invalidUnion.Item1 -and $invalidUnion.Item2 -ceq 'Операция Unite: недопустимое число операндов (0). Выберите не менее двух тел.') 'Union operand count diagnostic is incorrect.'
}

function Test-BooleanVisualRegression($editor, [string]$json, [string]$lua) {
    Test-BooleanPreviewDiagnostics $editor
    $original = [IO.File]::ReadAllText($lua)

    $folder = [IO.Path]::GetDirectoryName($json)
    $scene = $editor.FindName('Scene')
    $accepted = $scene.FindName('AcceptedGeometry')
    $edges = $scene.FindName('AcceptedEdges')
    $viewport = $scene.FindName('Viewport')
    $source = @'
-- LCE: RengaObjectType=Equipment
local block_1 = CreateBlock(100, 100, 100)
local cylinder_1 = CreateRightCircularCylinder(20, 100)
local detailedGeometry = ModelGeometry()
local subtract_1 = Subtract(block_1, cylinder_1)
local cylinder_2 = CreateRightCircularCylinder(20, 100):Rotate(Axis3D(Point3D(0, 0, 0), Vector3D(0, 1, 0)), math.rad(90)):Shift(-50, 0, 50)
local subtract_2 = Subtract(subtract_1, cylinder_2)
local cylinder_3 = CreateRightCircularCylinder(20, 100):Rotate(Axis3D(Point3D(0, 0, 0), Vector3D(1, 0, 0)), math.rad(90)):Shift(0, 50, 50)
local subtract_3 = Subtract(subtract_2, cylinder_3)
detailedGeometry:AddSolid(subtract_3)
Style.SetDetailedGeometry(detailedGeometry)
'@
    $originalCamera = $viewport.Camera
    $originalPosition = $originalCamera.Position
    $originalDirection = $originalCamera.LookDirection
    $originalOrthographic = $viewport.Orthographic
    try {
        [IO.File]::WriteAllText($lua, $source)
        Assert ((Invoke-TestStyleTemplateOpen $editor $folder) -and $accepted.Content.Children.Count -eq 1) 'Three orthogonal cuts did not open as one body.'
        Assert ([Math]::Abs((Get-BooleanMeshVolume $accepted.Content.Children[0]) - 713905.9347) -lt 0.2) 'Three cuts have an unexpected mesh volume.'
        Assert-OpenBooleanHoles $accepted.Content.Children[0].Geometry
        # Same model as the reported union: a cube partly over the perforated body.
        $unionSource = $source.Replace('detailedGeometry:AddSolid(subtract_3)', @'
local other = CreateBlock(100, 100, 100):Shift(-60, -60, 50)
local united = Unite(subtract_3, other)
detailedGeometry:AddSolid(united)
'@)
        [IO.File]::WriteAllText($lua, $unionSource)
        Assert ((Invoke-TestStyleTemplateOpen $editor $folder) -and $accepted.Content.Children.Count -eq 1) 'Union of perforated body could not be rebuilt.'
        $horizontal = Get-BooleanEdgeLength $edges.Points { param($a, $b)
            [Math]::Abs($a.X + 10) -lt 1e-8 -and [Math]::Abs($b.X + 10) -lt 1e-8 -and
            [Math]::Abs($a.Z - 100) -lt 1e-8 -and [Math]::Abs($b.Z - 100) -lt 1e-8
        }
        $vertical = Get-BooleanEdgeLength $edges.Points { param($a, $b)
            [Math]::Abs($a.X + 10) -lt 1e-8 -and [Math]::Abs($b.X + 10) -lt 1e-8 -and
            [Math]::Abs($a.Y + 50) -lt 1e-8 -and [Math]::Abs($b.Y + 50) -lt 1e-8
        }
        Assert ([Math]::Abs($horizontal - 32.70446) -lt 0.1 -and [Math]::Abs($vertical - 32.70446) -lt 0.1) 'The union lost the new horizontal or vertical concave seam.'
        $editor.UpdateLayout()
        $camera = $viewport.Camera
        $expected = 2 * $camera.NearPlaneDistance * [Math]::Tan($camera.FieldOfView * [Math]::PI / 360) * $edges.Thickness / $viewport.Viewport.ActualWidth
        Assert ($expected -gt 0 -and [Math]::Abs($edges.DepthOffset - $expected) -lt 1e-8 -and
            $scene.FindName('SelectedEdges').DepthOffset -eq $edges.DepthOffset -and
            $scene.FindName('DraftEdges').DepthOffset -eq $edges.DepthOffset) 'Crease depth bias is not scaled to the viewport stroke.'
        # A depth bias of one projected stroke remains small in world coordinates after zoom.
        $offsetBefore = $edges.DepthOffset
        $viewport.Camera.Position = $viewport.Camera.Position - $viewport.Camera.LookDirection
        Assert ([Math]::Abs($edges.DepthOffset - $offsetBefore) -lt 1e-8) 'Zoom changed the pixel-sized homogeneous depth bias.'
        $viewport.Orthographic = $true
        $ortho = $viewport.Camera
        $ortho.Width = 800
        $expectedOrtho = $ortho.Width * $edges.Thickness / $viewport.Viewport.ActualWidth / ($ortho.FarPlaneDistance - $ortho.NearPlaneDistance)
        Assert ($expectedOrtho -gt 0 -and [Math]::Abs($edges.DepthOffset - $expectedOrtho) -lt 1e-8) 'Orthographic camera did not retain a pixel-sized crease bias.'
        $ortho.Width = 400
        Assert ([Math]::Abs($edges.DepthOffset - $expectedOrtho / 2) -lt 1e-8) 'Orthographic zoom did not scale crease bias.'
        $viewport.Orthographic = $false
        # A coplanar group union must not display triangulation diagonals or input-body junctions.
        [IO.File]::WriteAllText($lua, @'
local a = CreateBlock(100, 100, 100)
local b = CreateBlock(100, 100, 100):Shift(40, 0, 0)
local c = CreateBlock(100, 100, 100):Shift(80, 0, 0)
local united = Unite({a, b, c})
local geometry = ModelGeometry()
geometry:AddSolid(united)
Style.SetDetailedGeometry(geometry)
'@)
        Assert ((Invoke-TestStyleTemplateOpen $editor $folder) -and $accepted.Content.Children.Count -eq 1) 'Coplanar union did not build.'
        $length = Get-BooleanEdgeLength $edges.Points { param($a, $b) $true }
        Assert ([Math]::Abs($length - 4 * (180 + 100 + 100)) -lt 1e-5) 'Coplanar union introduced internal triangulation lines.'
    } finally {
        $viewport.Orthographic = $originalOrthographic
        $viewport.Camera = $originalCamera
        $originalCamera.Position = $originalPosition
        $originalCamera.LookDirection = $originalDirection
        [IO.File]::WriteAllText($lua, $original)
        [void](Invoke-TestStyleTemplateOpen $editor $folder)
    }
}
