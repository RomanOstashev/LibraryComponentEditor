function Test-PlacementBasisVisibility($editor, [string]$json, [string]$lua) {
    $original = [IO.File]::ReadAllText($lua)
    $source = @'
local basis = Placement3D(Point3D(10,0,0), Vector3D(0,0,1), Vector3D(1,0,0)):Shift(40,0,0)
local copy = basis:Clone():Shift(100,0,0)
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
    $axes = $scene.FindName('LocalBasisZ')
    $card = $editor.FindName('ModelingDraft')
    try {
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not open basis visibility fixture.'
        Clear-ConstructionSelection $tree
        $first = $tree.Items | Where-Object { $_.Node.Name -ceq 'basis' }
        $copy = $tree.Items | Where-Object { $_.Node.Name -ceq 'copy' }
        $shift = $first.Inputs | Where-Object Icon -eq 'Shift'
        $body = $tree.Items | Where-Object { $_.Node.Name -ceq 'body' }
        Assert ($first.VisibilityState -ceq 'Visible' -and $copy.VisibilityState -ceq 'Visible' -and
            $shift.VisibilityState -ceq 'Unavailable' -and $axes.Points.Count -eq 4 -and
            @($axes.Points | Where-Object X -eq 50).Count -eq 2 -and
            @($axes.Points | Where-Object X -eq 150).Count -eq 2) 'All saved basis guides were not shown independently by default.'
        $editor.UpdateLayout()
        $eye = Find-ConstructionEye ($tree.ItemContainerGenerator.ContainerFromItem($first))
        Assert ($eye.IsVisible -and $eye.ToolTip -ceq 'Скрыть (Ctrl+H для выделения)') 'Coordinate system has no eye.'
        Click-ModelingButton $eye
        Assert ($first.VisibilityState -ceq 'Hidden' -and $copy.VisibilityState -ceq 'Visible' -and
            $axes.Points.Count -eq 2 -and $axes.Points[0].X -eq 150 -and $body.VisibilityState -ceq 'Visible') 'Hiding a basis hid the dependent body or independent copy.'
        Select-ConstructionRow $tree $first ([Windows.Input.ModifierKeys]::None)
        Assert ($axes.Points.Count -eq 2 -and $axes.Points[0].X -eq 150) 'Selection resurrected a hidden coordinate system.'
        Select-ConstructionRow $tree $body ([Windows.Input.ModifierKeys]::None)
        Assert ($axes.Points.Count -eq 2 -and $axes.Points[0].X -eq 150) 'Selecting a dependent body resurrected a hidden basis.'
        Select-ConstructionRow $tree $first ([Windows.Input.ModifierKeys]::None)
        Toggle-ConstructionVisibility $editor $first
        Assert ($axes.Points.Count -eq 4 -and $first.VisibilityState -ceq 'Visible') 'Showing a basis did not restore its guide.'
        Select-ConstructionRow $tree $copy ([Windows.Input.ModifierKeys]::Control)
        Toggle-ConstructionVisibility $editor $copy
        Assert ($axes.Points.Count -eq 0 -and $first.VisibilityState -ceq 'Hidden' -and $copy.VisibilityState -ceq 'Hidden') 'Multi-selection did not hide both coordinate systems.'
        Clear-ConstructionSelection $tree
        [void]$editor.GetType().GetMethod('ChangeSceneSelectedVisibility', $flags).Invoke($editor, @($true))
        Assert ($axes.Points.Count -eq 4 -and $first.VisibilityState -ceq 'Visible' -and $copy.VisibilityState -ceq 'Visible') 'Show all did not restore both basis guides.'
        Assert ([IO.File]::ReadAllText($lua) -ceq $source) 'Visibility changed the Lua source.'
        Toggle-ConstructionVisibility $editor $first
        Assert ($open.Invoke($editor, $folder)) 'Could not reopen basis visibility fixture.'
        Assert ($axes.Points.Count -eq 4) 'Fresh template session did not restore default visibility.'

        # A visible unbound guide far from the solid must not zoom it out.
        # With no visible solid, Fit remains available and frames that guide.
        $fitSource = @'
local distant = Placement3D(Point3D(10000,0,0), Vector3D(0,0,1), Vector3D(1,0,0))
local block = CreateBlock(100,100,100)
local result = ModelGeometry()
result:AddSolid(block)
Style.SetDetailedGeometry(result)
'@
        [IO.File]::WriteAllText($lua, $fitSource)
        Assert ($open.Invoke($editor, $folder)) 'Could not open distant basis fixture.'
        Clear-ConstructionSelection $tree
        $fit = $scene.FindName('FitModelButton')
        $view = $scene.FindName('Viewport')
        $geometry = $scene.FindName('AcceptedGeometry')
        Test-FitAcceptedBodies $fit $view $geometry
        $block = $tree.Items | Where-Object { $_.Node.Name -ceq 'block' }
        Toggle-ConstructionVisibility $editor $block
        Assert ($fit.IsEnabled -and $axes.Points.Count -eq 2) 'Fit unavailable with only a visible basis.'
        Click-ModelingButton $fit
        $camera = $view.Camera
        $target = [Windows.Media.Media3D.Point3D]::Add($camera.Position, $camera.LookDirection)
        $expected = [Windows.Media.Media3D.Point3D]::new(10150,150,150)
        Assert (($target - $expected).Length -lt 0.001) 'Fit did not frame the visible basis after hiding solids.'
        $broken = $fitSource.Replace('Vector3D(1,0,0))', 'Vector3D(1,0,0)):Shift(1e20,0,0)')
        [IO.File]::WriteAllText($lua, $broken)
        Assert ($open.Invoke($editor, $folder)) 'Could not open invalid terminal frame fixture.'
        Clear-ConstructionSelection $tree
        Assert ($axes.Points.Count -eq 0) 'Invalid terminal frame was replaced by its earlier visible version.'
    } finally {
        [IO.File]::WriteAllText($lua, $original)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore template after basis visibility checks.'
    }
}
