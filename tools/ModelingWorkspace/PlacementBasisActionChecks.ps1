function Test-PlacementBasisActions($editor, [string]$json, [string]$lua) {
    $original = [IO.File]::ReadAllText($lua)
    $originalJson = [IO.File]::ReadAllText($json)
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
        Assert ($palette.FindName('ScaleButton').Visibility -eq 'Collapsed') 'Scale cannot be applied to a coordinate system.'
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
        $copyRow = $tree.Items | Where-Object { $_.Node.Name -ceq 'placement_1' }
        Assert ($copyRow.Caption -ceq 'Копия системы координат' -and
            $copyRow.Inputs[0].Caption -like 'Исходная система координат: *' -and
            $copyRow.Inputs[0].Node.Operation -ceq 'Shift' -and
            $card.SelectedItem.Header -ceq 'Копия системы координат') 'Basis copy was labelled as a solid copy.'
        Click-ModelingButton $rotate
        $card.FindName('AxisPreset').SelectedIndex = 1
        (Get-ModelingField $editor $card 0).Text = '90'
        Click-ModelingButton $card.FindName('ApplyButton')
        Assert ([IO.File]::ReadAllText($lua).Contains('basis:Clone():Rotate(') -and $scene.FindName('AcceptedGeometry').Content.Bounds.X -eq 30) 'Rotation of copy changed original body.'
        # Applying a parameter formula to a saved basis must create the same
        # assignment group used by solid primitives and keep navigation to its card.
        $parameters = $originalJson | ConvertFrom-Json
        $parameters.styleParameters = @(@{ name = 'Dimensions'; text = 'Габариты'; params = @(
            @{ name = 'Offset'; text = 'Смещение'; type = 'Length'; default = 8 }
        ) })
        [IO.File]::WriteAllText($json, ($parameters | ConvertTo-Json -Depth 8))
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not open basis formula fixture.'
        Select-ModelingNode $editor $tree 'basis'
        Set-ModelingInput (Get-ModelingField $editor $card 0) '=Габариты.Смещение+2'
        Assert ($card.GetType().GetMethod('FinishInlineInput', $flags).Invoke($card, $null)) 'Could not stage basis parameter formula.'
        Confirm-ModelingDraftAtEmptyPixel $editor $scene
        $bound = [IO.File]::ReadAllText($lua)
        $basisRow = $tree.Items | Where-Object { $_.Node.Name -ceq 'basis' }
        $assignment = $basisRow.Inputs | Where-Object Caption -ceq 'Назначение параметров'
        $point = $assignment.Inputs | Where-Object Caption -ceq 'point.x'
        Assert ($bound -cne $source -and $basisRow.Inputs.Count -eq 1 -and $point.Inputs.Count -eq 1 -and
            $point.Inputs[0].Hint -ceq 'Dimensions.Offset') 'Basis formula did not appear under its parameter assignment group.'
        Select-ConstructionRow $tree $assignment ([Windows.Input.ModifierKeys]::None)
        Assert ($card.SelectedItem.Header -ceq 'Система координат' -and (Get-ModelingField $editor $card 0).Text -ceq '=Габариты.Смещение+2' -and
            [IO.File]::ReadAllText($lua) -ceq $bound) 'Parameter assignment group did not navigate to the basis formula.'
    } finally {
        [IO.File]::WriteAllText($json, $originalJson)
        [IO.File]::WriteAllText($lua, $original)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore template after basis actions.'
    }
}
