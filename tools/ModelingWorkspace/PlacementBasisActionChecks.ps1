function Test-PlacementBasisActions($editor, [string]$json, [string]$lua) {
    $original = [IO.File]::ReadAllText($lua)
    $source = @'
local basis = Placement3D(Point3D(10,0,0), Vector3D(0,0,1), Vector3D(1,0,0))
local body = CreateRightCircularCylinder(20,120,basis)
local result = ModelGeometry()
result:AddSolid(body)
Style.SetDetailedGeometry(result)
'@
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $folder = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $palette = $editor.FindName('ModelingTools')
    $card = $editor.FindName('ModelingDraft')
    $tree = $editor.FindName('Constructions')
    $scene = $editor.FindName('Scene')
    $axes = $scene.FindName('LocalBasisZ')
    try {
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not open basis actions fixture.'
        Select-ModelingNode $editor $tree 'basis'
        $editor.UpdateLayout()
        $shift = $palette.FindName('ShiftButton')
        $rotate = $palette.FindName('RotateButton')
        $clone = $palette.FindName('CloneButton')
        Assert ($shift.IsVisible -and $shift.IsEnabled -and $rotate.IsEnabled -and $clone.IsEnabled) 'Actions unavailable for selected basis.'
        Click-ModelingButton $shift
        (Get-ModelingField $editor $card 0).Text = '40'
        Assert ($axes.Points.Count -eq 2 -and $axes.Points[0].X -eq 50) 'Basis shift preview incorrect.'
        Click-ModelingButton $card.FindName('ApplyButton')
        $shifted = [IO.File]::ReadAllText($lua)
        Assert ($shifted.Contains(':Shift(40, 0, 0)') -and $scene.FindName('AcceptedGeometry').Content.Bounds.X -eq 30) 'Basis shift not saved or dependent cylinder not moved.'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $source) 'Basis shift did not undo atomically.'
        Click-ModelingButton $editor.FindName('RedoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $shifted) 'Basis shift did not redo.'
        Select-ModelingNode $editor $tree 'basis'
        Click-ModelingButton $clone
        $cloned = [IO.File]::ReadAllText($lua)
        Assert ($cloned.Contains('local placement_1 = basis:Clone()') -and -not $cloned.Contains('AddSolid(placement_1)')) 'Basis copy was not auxiliary.'
        Click-ModelingButton $rotate
        $card.FindName('AxisPreset').SelectedIndex = 1
        (Get-ModelingField $editor $card 0).Text = '90'
        Click-ModelingButton $card.FindName('ApplyButton')
        Assert ([IO.File]::ReadAllText($lua).Contains('basis:Clone():Rotate(') -and $scene.FindName('AcceptedGeometry').Content.Bounds.X -eq 30) 'Rotation of copy changed original body.'
    } finally {
        [IO.File]::WriteAllText($lua, $original)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore template after basis actions.'
    }
}
