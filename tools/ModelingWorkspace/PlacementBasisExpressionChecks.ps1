function Test-PlacementBasisExpressions($editor, [string]$json, [string]$lua) {
    $originalLua = [IO.File]::ReadAllText($lua)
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
    $card = $editor.FindName('ModelingDraft')
    $tree = $editor.FindName('Constructions')
    $palette = $editor.FindName('ModelingTools')
    $scene = $editor.FindName('Scene')
    $axes = $scene.FindName('LocalBasisZ')
    $finish = $card.GetType().GetMethod('FinishInlineInput', $flags)
    try {
        $parameters = $originalJson | ConvertFrom-Json
        $parameters.styleParameters = @(@{ name = 'Dimensions'; text = 'Габариты'; params = @(
            @{ name = 'Offset'; text = 'Смещение'; type = 'Length'; default = 8 }
        ) })
        [IO.File]::WriteAllText($json, ($parameters | ConvertTo-Json -Depth 8))
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not open basis expression fixture.'
        Select-ModelingNode $editor $tree 'basis'
        Click-ModelingButton $palette.FindName('ShiftButton')
        Set-ModelingInput (Get-ModelingField $editor $card 0) '=2*10'
        Assert ($finish.Invoke($card, $null) -and $axes.Points.Count -eq 2 -and $axes.Points[0].X -eq 30 -and
            [IO.File]::ReadAllText($lua) -ceq $source) 'A valid new basis shift formula was rejected or prematurely saved.'
        Click-ModelingButton $card.FindName('ApplyButton')
        $formula = [IO.File]::ReadAllText($lua)
        Assert ($formula -cne $source -and $formula.Contains(':Shift(') -and $axes.Points[0].X -eq 30) 'Basis formula did not commit.'
        Set-ModelingInput (Get-ModelingField $editor $card 0) '=Габариты.Смещение'
        Assert ($finish.Invoke($card, $null) -and $axes.Points[0].X -eq 18 -and
            [IO.File]::ReadAllText($lua) -ceq $formula) 'Binding a saved basis shift to a parameter was rejected or saved early.'
        Click-ModelingButton $card.FindName('ApplyButton')
        $bound = [IO.File]::ReadAllText($lua)
        Assert ($bound.Contains('Style.GetParameterValues()["Dimensions"]["Offset"]') -and $axes.Points[0].X -eq 18) 'Saved shift parameter binding lost its value.'
        Set-ModelingInput (Get-ModelingField $editor $card 0) '8'
        Assert ($finish.Invoke($card, $null) -and [IO.File]::ReadAllText($lua) -ceq $bound) 'Replacing a saved basis shift expression by its evaluated literal was rejected or saved early.'
        Click-ModelingButton $card.FindName('ApplyButton')
        $literal = [IO.File]::ReadAllText($lua)
        Assert ($literal.Contains(':Shift(8, 0, 0)') -and $axes.Points[0].X -eq 18) 'Replacing equal-valued expression did not remove the binding.'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $bound) 'Basis literal replacement was not a single undo.'
        Click-ModelingButton $editor.FindName('RedoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $literal) 'Redo did not restore basis literal replacement.'
        Select-ModelingNode $editor $tree 'basis'
        Click-ModelingButton $palette.FindName('RotateButton')
        $card.FindName('AxisPreset').SelectedIndex = 2
        Set-ModelingInput (Get-ModelingField $editor $card 0) '=45*2'
        Assert ($finish.Invoke($card, $null) -and [Math]::Abs($axes.Points[0].X) -lt 1e-8 -and
            [Math]::Abs($axes.Points[0].Y - 18) -lt 1e-8 -and [IO.File]::ReadAllText($lua) -ceq $literal) 'Basis rotation formula did not preview the terminal frame.'
        Click-ModelingButton $card.FindName('ApplyButton')
        Assert ([IO.File]::ReadAllText($lua).Contains(':Rotate(Axis3D(') -and [Math]::Abs($axes.Points[0].Y - 18) -lt 1e-8) 'Basis rotation formula did not save.'
    } finally {
        [IO.File]::WriteAllText($json, $originalJson)
        [IO.File]::WriteAllText($lua, $originalLua)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore template after basis expression checks.'
    }
}
