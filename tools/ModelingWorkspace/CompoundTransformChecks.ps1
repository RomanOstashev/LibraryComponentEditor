function Assert-CompoundTransformBounds($geometry, [double]$expectedX) {
    Assert ($geometry.Content.Children.Count -eq 1) 'Compound transform lost the solid.'
    $bounds = $geometry.Content.Bounds
    $tol = 1e-8
    Assert ([Math]::Abs($bounds.X - $expectedX) -lt $tol -and
        [Math]::Abs($bounds.Y - 180) -lt $tol -and [Math]::Abs($bounds.Z - 30) -lt $tol -and
        [Math]::Abs($bounds.SizeX - 120) -lt $tol -and [Math]::Abs($bounds.SizeY - 40) -lt $tol -and
        [Math]::Abs($bounds.SizeZ - 20) -lt $tol) "Incorrect compound transform bounds: $bounds"
}

function Test-CompoundTransforms($editor, [string]$json, [string]$lua) {
    $originalLua = [IO.File]::ReadAllText($lua)
    $source = @'
-- Keep neighbor text unchanged.
local target = Placement3D(Point3D(100,200,30), Vector3D(0,0,1), Vector3D(0,1,0))
local body = CreateBlock(60,40,20):Shift(20,0,0):Scale(Point3D(10,0,0),2,1,1):Rotate(Axis3D(Point3D(0,0,0),Vector3D(0,0,1)),math.rad(90)):Transform(target:GetMatrix())
local result = ModelGeometry()
result:AddSolid(body)
Style.SetDetailedGeometry(result)
'@
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $folder = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $card = $editor.FindName('ModelingDraft')
    $tree = $editor.FindName('Constructions')
    $scene = $editor.FindName('Scene')
    $geometry = $scene.FindName('AcceptedGeometry')
    try {
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not open compound transform fixture.'
        Clear-ConstructionSelection $tree
        Assert-CompoundTransformBounds $geometry 10
        $model = $editor.GetType().GetField('_shownConstructionModel', $flags).GetValue($editor)
        $steps = @($model.Nodes | Where-Object { $_.Operation -in @('Shift','Scale','Rotate','Transform') })
        Assert (($steps.Operation -join '|') -ceq 'Shift|Scale|Rotate|Transform') 'Compound action declaration/execution order changed.'

        Select-ModelingNode $editor $tree 'target'
        Set-ModelingInput (Get-ModelingField $editor $card 0) '150'
        Confirm-ModelingDraftAtEmptyPixel $editor $scene
        $updated = [IO.File]::ReadAllText($lua)
        Assert ($updated -cne $source -and $updated.Contains(':Shift(20,0,0):Scale(Point3D(10,0,0),2,1,1):Rotate(Axis3D(Point3D(0,0,0),Vector3D(0,0,1)),math.rad(90)):Transform(target:GetMatrix())') -and
            $updated.Contains('-- Keep neighbor text unchanged.')) 'Editing the target basis rewrote the compound action chain.'
        Assert-CompoundTransformBounds $geometry 60
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $source) 'Compound basis edit did not undo as one transaction.'
        Assert-CompoundTransformBounds $geometry 10
        Click-ModelingButton $editor.FindName('RedoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $updated) 'Compound basis edit did not redo.'
        Assert ($open.Invoke($editor, $folder)) 'Could not reopen the compound transform fixture.'
        Assert-CompoundTransformBounds $geometry 60
    } finally {
        [IO.File]::WriteAllText($lua, $originalLua)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore template after compound transform checks.'
    }
}
