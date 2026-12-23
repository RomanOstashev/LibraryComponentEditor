function Get-BooleanMeshVolume($model) {
    $mesh = $model.Geometry
    $origin = $mesh.Positions[0]
    [double]$sum = 0
    for ($i = 0; $i -lt $mesh.TriangleIndices.Count; $i += 3) {
        $a = $mesh.Positions[$mesh.TriangleIndices[$i]] - $origin
        $b = $mesh.Positions[$mesh.TriangleIndices[$i + 1]] - $origin
        $c = $mesh.Positions[$mesh.TriangleIndices[$i + 2]] - $origin
        $sum += [Windows.Media.Media3D.Vector3D]::DotProduct($a, [Windows.Media.Media3D.Vector3D]::CrossProduct($b, $c))
    }
    return $sum / 6
}

function Test-BooleanSubtraction($editor, [string]$json, [string]$lua) {
    $original = [IO.File]::ReadAllText($lua)
    $originalJson = [IO.File]::ReadAllText($json)
    $source = @'
local a = CreateBlock(100, 100, 100)
local b = CreateBlock(60, 100, 100, Placement3D(Point3D(45, 0, 0), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))
local note = 42 -- keep
local geometry = ModelGeometry()
geometry:AddSolid(a) -- keep publication comment
geometry:AddSolid(b)
Style.SetDetailedGeometry(geometry)
'@
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $folder = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $tree = $editor.FindName('Constructions')
    $palette = $editor.FindName('ModelingTools')
    $button = $palette.FindName('SubtractButton')
    $card = $editor.FindName('ModelingDraft')
    $scene = $editor.FindName('Scene')
    $phantom = $scene.FindName('DraftGeometry')
    $accepted = $scene.FindName('AcceptedGeometry')
    $undo = $editor.FindName('UndoModelingButton')
    $redo = $editor.FindName('RedoModelingButton')
    $apply = $card.FindName('ApplyButton')
    $cancel = $card.FindName('CancelButton')
    $roles = $card.FindName('BooleanSourceChoice')
    $none = [Windows.Input.ModifierKeys]::None
    $ctrl = [Windows.Input.ModifierKeys]::Control
    try {
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not open subtraction fixture.'
        Assert ($button.Visibility -eq 'Collapsed') 'Subtraction visible without two bodies.'
        $a = $tree.Items | Where-Object { $_.Node.Name -ceq 'a' }
        $b = $tree.Items | Where-Object { $_.Node.Name -ceq 'b' }
        # Pick opposite to declaration order. The role is assigned explicitly, never by enumeration.
        Select-ConstructionRow $tree $b $none
        Select-ConstructionRow $tree $a $ctrl
        Assert ($button.IsEnabled -and $button.IsVisible) 'Two valid operands did not enable subtraction.'
        Click-ModelingButton $button
        Assert ($roles.SelectedIndex -eq -1 -and -not $apply.IsEnabled -and $null -eq $phantom.Content) 'Subtraction guessed the source operand.'
        $roles.SelectedItem = @($roles.Items | Where-Object Content -ceq 'a')[0]
        Assert ($apply.IsEnabled -and $card.FindName('BooleanCutterName').Text -ceq 'b' -and
            [Math]::Abs($phantom.Content.Bounds.SizeX - 65) -lt 1e-6 -and
            [Math]::Abs((Get-BooleanMeshVolume $phantom.Content) - 650000) -lt 0.01 -and
            [IO.File]::ReadAllText($lua) -ceq $source -and -not $undo.IsEnabled) 'Forward subtraction geometry or draft isolation is wrong.'
        $roles.SelectedItem = @($roles.Items | Where-Object Content -ceq 'b')[0]
        Assert ($card.FindName('BooleanCutterName').Text -ceq 'a' -and
            [Math]::Abs($phantom.Content.Bounds.SizeX - 25) -lt 1e-6 -and
            [Math]::Abs((Get-BooleanMeshVolume $phantom.Content) - 250000) -lt 0.01) 'Reversing operands did not reverse the subtraction.'
        Click-ModelingButton $cancel
        Assert ($accepted.Content.Children.Count -eq 2 -and $null -eq $phantom.Content -and
            [IO.File]::ReadAllText($lua) -ceq $source -and -not $undo.IsEnabled -and $button.IsEnabled) 'Cancel changed source, selection or publication.'

        # Select the same pair from 3D, again in reverse declaration order.
        Clear-ConstructionSelection $tree
        $selectScene = $editor.GetType().GetMethod('SelectSceneBody', $flags)
        $additive = $scene.GetType().GetProperty('AdditiveSelection', $flags).GetSetMethod($true)
        [void]$selectScene.Invoke($editor, @($b.Node.Id))
        [void]$additive.Invoke($scene, @($true))
        try { [void]$selectScene.Invoke($editor, @($a.Node.Id)) }
        finally { [void]$additive.Invoke($scene, @($false)) }
        Assert ($button.IsEnabled) 'Additive 3D selection did not enable the Boolean action.'
        Click-ModelingButton $button
        $roles.SelectedItem = @($roles.Items | Where-Object Content -ceq 'a')[0]
        Click-ModelingButton $apply
        $saved = [IO.File]::ReadAllText($lua)
        Assert ($saved.Contains('local subtract_1 = Subtract(a, b)') -and $saved.Contains('geometry:AddSolid(subtract_1)') -and
            -not $saved.Contains('AddSolid(a)') -and -not $saved.Contains('AddSolid(b)') -and $saved.Contains('-- keep publication comment') -and
            $accepted.Content.Children.Count -eq 1 -and [Math]::Abs($accepted.Content.Bounds.SizeX - 65) -lt 1e-6) 'Apply failed to publish just the Boolean result.'
        $row = $tree.Items | Where-Object { $_.Node.Name -ceq 'subtract_1' }
        Assert (($row.Inputs.Caption -join '|') -ceq 'Параллелепипед · Исходное тело|Параллелепипед · Режущее тело' -and
            ($row.Inputs.Node.Name -join '|') -ceq 'a|b' -and
            -not ($tree.Items | Where-Object { $_.Node.Name -in @('a','b') })) 'Consumed operands are not nested with explicit roles.'
        Click-ModelingButton $undo
        Assert ([IO.File]::ReadAllText($lua) -ceq $source -and $accepted.Content.Children.Count -eq 2 -and
            @($tree.Items | Where-Object { $_.Node.Name -in @('a','b') }).Count -eq 2) 'Undo did not restore both inputs as roots.'
        Click-ModelingButton $redo
        Assert ([IO.File]::ReadAllText($lua) -ceq $saved -and $accepted.Content.Children.Count -eq 1 -and
            (($tree.Items | Where-Object { $_.Node.Name -ceq 'subtract_1' }).Inputs.Node.Name -join '|') -ceq 'a|b') 'Redo did not restore the nested result.'
        Assert ($open.Invoke($editor, $folder) -and $accepted.Content.Children.Count -eq 1 -and
            [Math]::Abs($accepted.Content.Bounds.SizeX - 65) -lt 1e-6) 'Reopen did not rebuild the mesh.'
        Select-ModelingNode $editor $tree 'subtract_1'
        Invoke-ModelingKey $tree Delete
        Assert ([IO.File]::ReadAllText($lua).Contains('geometry:AddSolid(a)') -and
            [IO.File]::ReadAllText($lua).Contains('geometry:AddSolid(b)') -and
            $accepted.Content.Children.Count -eq 2) 'Deleting subtraction did not release its operands.'

        # Cylindrical cutter and offset bound to parameters: geometry is rebuilt from the saved script
        # and parameters on reopen, not from the old phantom.
        $metadata = $originalJson | ConvertFrom-Json
        $metadata | Add-Member NoteProperty styleParameters @(@{ name = 'Dimensions'; text = 'Размеры'; params = @(
            @{ name = 'Radius'; text = 'Радиус'; type = 'Length'; default = 20 },
            @{ name = 'Offset'; text = 'Смещение'; type = 'Length'; default = 0 }
        ) }) -Force
        [IO.File]::WriteAllText($json, ($metadata | ConvertTo-Json -Depth 8))
        $cylinderSource = @'
local radius = Style.GetParameterValues()["Dimensions"]["Radius"]
local offset = Style.GetParameterValues()["Dimensions"]["Offset"]
local box = CreateBlock(100, 100, 100)
local cylinder = CreateRightCircularCylinder(radius, 120, Placement3D(Point3D(offset, 0, -10), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))
local cut = Subtract(box, cylinder)
local geometry = ModelGeometry()
geometry:AddSolid(cut)
Style.SetDetailedGeometry(geometry)
'@
        [IO.File]::WriteAllText($lua, $cylinderSource)
        Assert ($open.Invoke($editor, $folder) -and $accepted.Content.Children.Count -eq 1) 'Parameterized cylindrical cut could not be opened.'
        $expected = 1000000 - 32 * 20 * 20 * [Math]::Sin(2 * [Math]::PI / 64) * 100
        Assert ([Math]::Abs((Get-BooleanMeshVolume $accepted.Content.Children[0]) - $expected) -lt 0.1) 'Cylinder did not make a through hole.'
        $metadata.styleParameters[0].params[0].default = 25
        $metadata.styleParameters[0].params[1].default = 100
        [IO.File]::WriteAllText($json, ($metadata | ConvertTo-Json -Depth 8))
        Assert ($open.Invoke($editor, $folder) -and [Math]::Abs((Get-BooleanMeshVolume $accepted.Content.Children[0]) - 1000000) -lt 0.1 -and
            [IO.File]::ReadAllText($lua) -ceq $cylinderSource) 'Changing radius and offset did not recompute the saved Boolean.'
    } finally {
        [IO.File]::WriteAllText($lua, $original)
        [IO.File]::WriteAllText($json, $originalJson)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore pre-Boolean test fixture.'
    }
}
