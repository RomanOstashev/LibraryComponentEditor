function Test-BooleanUnionWorkspace($editor, [string]$json, [string]$lua) {
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $folder = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $original = [IO.File]::ReadAllText($lua)
    $source = @'
local a = CreateBlock(100, 100, 100)
local b = CreateBlock(100, 100, 100, Placement3D(Point3D(40,0,0), Vector3D(0,0,1), Vector3D(1,0,0)))
local c = CreateBlock(100, 100, 100, Placement3D(Point3D(80,0,0), Vector3D(0,0,1), Vector3D(1,0,0)))
local geometry = ModelGeometry()
geometry:AddSolid(a)
geometry:AddSolid(b)
geometry:AddSolid(c)
Style.SetDetailedGeometry(geometry)
'@
    $tree = $editor.FindName('Constructions')
    $palette = $editor.FindName('ModelingTools')
    $union = $palette.FindName('UniteButton')
    $subtract = $palette.FindName('SubtractButton')
    $card = $editor.FindName('ModelingDraft')
    $apply = $card.FindName('ApplyButton')
    $cancel = $card.FindName('CancelButton')
    $scene = $editor.FindName('Scene')
    $accepted = $scene.FindName('AcceptedGeometry')
    $draft = $scene.FindName('DraftGeometry')
    try {
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not load union fixture.'
        Assert (-not $union.IsEnabled) 'Union available without selected operands.'
        $none = [Windows.Input.ModifierKeys]::None
        $ctrl = [Windows.Input.ModifierKeys]::Control
        $rows = @('a','b','c' | ForEach-Object {
            $name = $_
            $tree.Items | Where-Object { $_.Node.Name -ceq $name }
        })
        Assert ($rows.Count -eq 3) 'Missing union operand rows.'
        Select-ConstructionRow $tree $rows[2] $none
        Select-ConstructionRow $tree $rows[0] $ctrl
        Assert ($union.IsEnabled -and $subtract.IsEnabled) 'A valid pair did not enable union and subtraction.'
        Select-ConstructionRow $tree $rows[1] $ctrl
        Assert ($union.IsEnabled -and -not $subtract.IsEnabled) 'Group union or subtraction membership is incorrect.'
        Assert-ActionIcon $union 'UniteActionIcon' 22
        Click-ModelingButton $union
        Assert ($card.FindName('BooleanGroupNames').Text -match 'a' -and
            $card.FindName('BooleanGroupNames').Text -match 'b' -and $card.FindName('BooleanGroupNames').Text -match 'c' -and
            -not $card.FindName('BooleanSourceChoice').IsVisible -and $apply.IsEnabled) 'Union card omitted operands or requested a cutter role.'
        Assert ($null -ne $draft.Content -and [Math]::Abs($draft.Content.Bounds.SizeX - 180) -lt 0.0001 -and
            [Math]::Abs((Get-BooleanMeshVolume $draft.Content) - 1800000) -lt 0.01 -and
            [IO.File]::ReadAllText($lua) -ceq $source) 'Union phantom had wrong size or wrote Lua before apply.'
        Click-ModelingButton $cancel
        Assert ([IO.File]::ReadAllText($lua) -ceq $source -and $accepted.Content.Children.Count -eq 3) 'Cancelling union lost original geometry.'
        Click-ModelingButton $union
        Click-ModelingButton $apply
        $committed = [IO.File]::ReadAllText($lua)
        Assert ($committed -match 'Unite\(\{a, b, c\}\)' -and $accepted.Content.Children.Count -eq 1 -and
            [Math]::Abs($accepted.Content.Bounds.SizeX - 180) -lt 0.0001) 'Group union did not publish one correct result.'
        $result = $tree.Items | Where-Object { $_.Node.Operation -ceq 'Unite' }
        Assert ($result -and ($result.Inputs.Node.Name -join '|') -ceq 'a|b|c' -and
            -not ($tree.Items | Where-Object { $_.Node.Name -in @('a','b','c') })) 'Union tree did not nest all consumed operands.'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $source -and $accepted.Content.Children.Count -eq 3) 'Undo did not restore group operands.'
        Click-ModelingButton $editor.FindName('RedoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $committed -and $accepted.Content.Children.Count -eq 1) 'Redo did not restore union.'
        Assert ($open.Invoke($editor, $folder) -and $accepted.Content.Children.Count -eq 1) 'Reopening duplicated union bodies.'
    } finally {
        if ($card.IsVisible -and $cancel.IsVisible) { Click-ModelingButton $cancel }
        [IO.File]::WriteAllText($lua, $original)
        [void]$open.Invoke($editor, $folder)
    }
}
