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
        Invoke-LceShortcut $editor $tree U Alt
        Assert ($card.FindName('BodyTab').Header -ceq 'Объединение' -and
            ((0..2 | ForEach-Object { (Get-BooleanOperandChoice $editor $card $_).DataContext.Label }) -join '|') -ceq 'Операнд 1|Операнд 2|Операнд 3') 'Union card labels changed.'
        Assert (((Get-BooleanOperandChoice $editor $card 0).SelectedItem.Name -ceq 'a') -and
            ((Get-BooleanOperandChoice $editor $card 1).SelectedItem.Name -ceq 'b') -and
            ((Get-BooleanOperandChoice $editor $card 2).SelectedItem.Name -ceq 'c') -and
            -not (Get-BooleanOperandChoice $editor $card 0).IsEnabled -and $apply.IsEnabled -and -not $apply.IsVisible -and -not $cancel.IsVisible) 'Union card omitted operands or requested a cutter role.'
        Assert ($null -ne $draft.Content -and [Math]::Abs($draft.Content.Bounds.SizeX - 180) -lt 0.0001 -and
            [Math]::Abs((Get-BooleanMeshVolume $draft.Content) - 1800000) -lt 0.01 -and
            [IO.File]::ReadAllText($lua) -ceq $source) 'Union phantom had wrong size or wrote Lua before apply.'
        Invoke-ModelingKey $tree Escape
        Assert ([IO.File]::ReadAllText($lua) -ceq $source -and $accepted.Content.Children.Count -eq 3) 'Cancelling union lost original geometry.'
        # Model the actual user gesture: the toolbar button had keyboard focus when clicked.
        # Its becoming disabled must not strand focus on the inspector or source editor.
        [void][Windows.Input.Keyboard]::Focus($union)
        Assert ($union.IsKeyboardFocused) 'Could not focus the union command before clicking it.'
        Click-ModelingButton $union
        $view = $scene.FindName('Viewport')
        $editor.UpdateLayout()
        Assert ($view.IsKeyboardFocusWithin) 'Union did not transfer focus from the disabled command to the 3D view.'
        $focused = [Windows.Input.Keyboard]::FocusedElement
        Invoke-ModelingKey $focused Enter
        $committed = [IO.File]::ReadAllText($lua)
        Assert ($committed -match 'Unite\(\{a, b, c\}\)' -and $accepted.Content.Children.Count -eq 1 -and
            [Math]::Abs($accepted.Content.Bounds.SizeX - 180) -lt 0.0001) 'Group union did not publish one correct result.'
        $result = $tree.Items | Where-Object { $_.Node.Operation -ceq 'Unite' }
        Assert ($result -and $result.Caption -ceq 'Объединение' -and
            ($result.Inputs.Caption -join '|') -ceq 'Параллелепипед · Операнд 1|Параллелепипед · Операнд 2|Параллелепипед · Операнд 3' -and ($result.Inputs.Node.Name -join '|') -ceq 'a|b|c' -and
            -not ($tree.Items | Where-Object { $_.Node.Name -in @('a','b','c') })) 'Union tree did not nest all consumed operands.'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $source -and $accepted.Content.Children.Count -eq 3) 'Undo did not restore group operands.'
        Click-ModelingButton $editor.FindName('RedoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $committed -and $accepted.Content.Children.Count -eq 1) 'Redo did not restore union.'
        Assert ($open.Invoke($editor, $folder) -and $accepted.Content.Children.Count -eq 1) 'Reopening duplicated union bodies.'
        # A Boolean is itself a solid: extend its declaration, retain the
        # canonical tree branch and publication, and undo only that action.
        Select-ModelingNode $editor $tree 'unite_1'
        $unionRoot = ($tree.Items | Where-Object { $_.Node.Name -ceq 'unite_1' }).Node.Id
        $tangent = $palette.FindName('TangentEdgesButton')
        Assert $tangent.IsEnabled 'Tangent flag was not offered for a published Boolean.'
        Click-ModelingButton $tangent
        $hidden = $committed.Replace('Unite({a, b, c})', 'Unite({a, b, c}):ShowTangentEdges(false)')
        $result = $tree.Items | Where-Object { $_.Node.Name -ceq 'unite_1' }
        $flag = $result.Inputs | Where-Object Icon -ceq 'ShowTangentEdges'
        Assert ([IO.File]::ReadAllText($lua) -ceq $hidden -and $result.Node.Id -eq $unionRoot -and
            $flag.Node.Name -ceq 'unite_1:ShowTangentEdges:1' -and $flag.Caption -ceq 'Скрывать касательные рёбра' -and
            $accepted.Content.Children.Count -eq 1 -and $tree.Items.Count -eq 1) 'Appending an inline Boolean flag lost the declaration or tree root.'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $committed) 'Undo did not remove just the inline Boolean flag.'
        Click-ModelingButton $editor.FindName('RedoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $hidden -and $accepted.Content.Children.Count -eq 1) 'Redo did not restore the inline Boolean flag.'
        Assert ($open.Invoke($editor, $folder) -and $accepted.Content.Children.Count -eq 1) 'Reopening the inline Boolean flag did not rebuild the mesh.'
        Select-ModelingNode $editor $tree 'unite_1:ShowTangentEdges:1'
        Invoke-ModelingKey $tree Delete
        Assert ([IO.File]::ReadAllText($lua) -ceq $committed -and $accepted.Content.Children.Count -eq 1) 'Deleting a flag did not retain the original Boolean.'
        # A dynamically supplied operand table is valid Lua but outside the
        # visual subset. The old operands must not appear as published bodies.
        $pane = $editor.FindName('SourcesPane')
        $luaView = $pane.FindName('LuaSource')
        $code = $luaView.FindName('Code')
        $sync = $pane.GetType().GetMethod('SynchronizeLua', $flags)
        $status = $editor.FindName('ConstructionSourceStatus')
        $unsupported = $committed.Replace('local unite_1 = Unite({a, b, c})', "local operands = {a, b, c}`nlocal unite_1 = Unite(operands)")
        Assert ($unsupported -cne $committed) 'Could not construct dynamic operand table fixture.'
        $code.Text = $unsupported
        [void]$sync.Invoke($pane, $null)
        Assert ($accepted.Content.Children.Count -eq 0 -and $tree.Items.Count -eq 0 -and
            $status.Text.Contains('Unite') -and -not $union.IsEnabled) 'Dynamic Boolean table showed stale operands.'
        Save-Source $luaView
        Assert ([IO.File]::ReadAllText($lua) -ceq $unsupported -and -not $editor.FindName('UndoModelingButton').IsEnabled) 'Valid manual dynamic Boolean source could not be saved.'
        $code.Text = $committed
        Save-Source $luaView
        [void]$sync.Invoke($pane, $null)
        Assert ($accepted.Content.Children.Count -eq 1 -and $status.Visibility -eq 'Collapsed' -and
            [IO.File]::ReadAllText($lua) -ceq $committed) 'Restoring an explicit operand table did not recover the visual result.'
    } finally {
        if ($card.IsVisible) { Invoke-ModelingKey $tree Escape }
        [IO.File]::WriteAllText($lua, $original)
        [void]$open.Invoke($editor, $folder)
    }
}
