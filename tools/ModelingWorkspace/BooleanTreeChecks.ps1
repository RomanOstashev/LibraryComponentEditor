function Test-BooleanTree($editor, [string]$json, [string]$lua) {
    $original = [IO.File]::ReadAllText($lua)
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $folder = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $tree = $editor.FindName('Constructions')
    $card = $editor.FindName('ModelingDraft')
    $scene = $editor.FindName('Scene')
    $accepted = $scene.FindName('AcceptedGeometry')
    $undo = $editor.FindName('UndoModelingButton')
    $redo = $editor.FindName('RedoModelingButton')
    $none = [Windows.Input.ModifierKeys]::None
    $source = @'
local block = CreateBlock(100, 100, 100)
local cutter_1 = CreateRightCircularCylinder(10, 120):Shift(-25, 0, -10)
local cut_1 = Subtract(block, cutter_1)
local cutter_2 = CreateRightCircularCylinder(10, 120):Shift(25, 0, -10)
local cut_2 = Subtract(cut_1, cutter_2)
local cutter_3 = CreateRightCircularCylinder(10, 120):Shift(0, 25, -10)
local cut_3 = Subtract(cut_2, cutter_3)
local geometry = ModelGeometry()
geometry:AddSolid(cut_3)
Style.SetDetailedGeometry(geometry)
'@
    try {
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not open successive subtraction fixture.'
        Assert ($tree.Items.Count -eq 1 -and $tree.Items[0].Node.Name -ceq 'cut_3') 'Successive operations retained obsolete top-level bodies.'
        $third = $tree.Items[0]
        $second = $third.Inputs[0]
        $first = $second.Inputs[0]
        Assert ($second.Node.Name -ceq 'cut_2' -and $first.Node.Name -ceq 'cut_1' -and
            $first.Inputs[0].Node.Name -ceq 'block' -and $first.Inputs[1].Node.Name -ceq 'cutter_1' -and
            $second.Inputs[1].Node.Name -ceq 'cutter_2' -and $third.Inputs[1].Node.Name -ceq 'cutter_3' -and
            $null -ne ($third.Inputs[1].Inputs | Where-Object Icon -ceq 'Shift')) 'Tree lost a nested operation, primitive or inline transformation.'
        # Reparent an already selected branch by changing only publication in the
        # real source editor. Logical multi-selection and expanded descendants survive.
        Select-ConstructionRow $tree $first.Inputs[0] $none
        Select-ConstructionRow $tree $third ([Windows.Input.ModifierKeys]::Control)
        $blockId = $first.Inputs[0].Node.Id
        $pane = $editor.FindName('SourcesPane')
        $luaView = $pane.FindName('LuaSource')
        $code = $luaView.FindName('Code')
        $sync = $pane.GetType().GetMethod('SynchronizeLua', $flags)
        $code.Text = $source.Replace('geometry:AddSolid(cut_3)', "geometry:AddSolid(cut_3)`ngeometry:AddSolid(block)")
        Save-Source $luaView
        [void]$sync.Invoke($pane, $null)
        $block = $tree.Items | Where-Object { $_.Node.Id -eq $blockId }
        $third = $tree.Items | Where-Object { $_.Node.Name -ceq 'cut_3' }
        Assert ($block.IsSelectedInSet -and $third.IsSelectedInSet) 'Moving a selected branch to a root lost semantic selection.'
        $code.Text = $source
        Save-Source $luaView
        [void]$sync.Invoke($pane, $null)
        $third = $tree.Items[0]
        $second = $third.Inputs[0]
        $first = $second.Inputs[0]
        Assert ($first.Inputs[0].IsSelectedInSet -and $first.Inputs[0].Node.Id -eq $blockId -and
            $third.IsSelectedInSet) 'Moving a root back under a Boolean lost semantic selection.'
        Clear-ConstructionSelection $tree

        # Expand by semantic selection and edit a deep primitive.
        Select-ModelingNode $editor $tree 'block'
        Assert ($tree.SelectedItem.Node.Name -ceq 'block' -and $card.IsVisible -and $third.IsExpanded -and
            $second.IsExpanded -and $first.IsExpanded -and $accepted.Content.Children.Count -eq 1) 'A nested primitive is not editable.'
        $width = Get-ModelingField $editor $card 0
        $width.Text = '120'
        Invoke-ModelingKey $width Enter
        Assert ([IO.File]::ReadAllText($lua).Contains('CreateBlock(120,') -and
            [Math]::Abs($accepted.Content.Bounds.SizeX - 120) -lt 1e-6) 'Editing a nested primitive did not recalculate its Boolean result.'
        Select-ModelingNode $editor $tree 'cut_3'
        Invoke-ModelingKey $tree Delete
        Assert (($tree.Items.Node.Name -join '|') -ceq 'cut_2|cutter_3' -and
            $accepted.Content.Children.Count -eq 2) 'Deleting the last Boolean did not restore the two freed branches.'
        Click-ModelingButton $undo
        Assert ($tree.Items.Count -eq 1 -and $tree.Items[0].Node.Name -ceq 'cut_3') 'Undo lost the nested chain.'
        Click-ModelingButton $redo
        Assert (($tree.Items.Node.Name -join '|') -ceq 'cut_2|cutter_3') 'Redo did not restore the released branches.'

        # The same cutter is consumed twice. A copy of the first source is also
        # published independently; hiding the Boolean must not hide that copy.
        $shared = @'
local a = CreateBlock(100, 100, 100)
local b = CreateRightCircularCylinder(10, 120):Shift(0, 0, -10)
local c = CreateBlock(100, 100, 100, Placement3D(Point3D(20,0,0), Vector3D(0,0,1), Vector3D(1,0,0)))
local copy = a:Clone():Shift(300,0,0)
local first = Subtract(a, b)
local second = Subtract(c, b)
local geometry = ModelGeometry()
geometry:AddSolid(copy)
geometry:AddSolid(first)
geometry:AddSolid(second)
Style.SetDetailedGeometry(geometry)
'@
        [IO.File]::WriteAllText($lua, $shared)
        Assert ($open.Invoke($editor, $folder)) 'Could not open shared operand fixture.'
        Assert (($tree.Items.Node.Name -join '|') -ceq 'copy|first|second') 'A shared cutter or independently published copy has the wrong tree root.'
        $first = $tree.Items | Where-Object { $_.Node.Name -ceq 'first' }
        $second = $tree.Items | Where-Object { $_.Node.Name -ceq 'second' }
        $copy = $tree.Items | Where-Object { $_.Node.Name -ceq 'copy' }
        $cutter = $first.Inputs[1]
        $link = $second.Inputs[1]
        Assert ($cutter.Node.Name -ceq 'b' -and $cutter.Icon -ceq 'Cylinder' -and
            $link.Node.Id -eq ($cutter.Inputs | Where-Object Icon -ceq 'Shift').Node.Id -and $null -eq $link.Icon -and
            $link.Inputs.Count -eq 0 -and $copy.Inputs[0].Node.Name -ceq 'a') 'Shared physical bodies were duplicated or their reference lost.'
        Toggle-ConstructionVisibility $editor $first
        Assert ($accepted.Content.Children.Count -eq 2 -and $copy.VisibilityState -ceq 'Visible' -and
            $second.VisibilityState -ceq 'Visible' -and $cutter.VisibilityState -ceq 'Unavailable' -and
            [IO.File]::ReadAllText($lua) -ceq $shared) 'Boolean visibility hid another result or saved presentation state.'
        Toggle-ConstructionVisibility $editor $first
        Select-ConstructionRow $tree $link $none
        Assert ($tree.SelectedItem.Node.Id -eq $link.Node.Id -and $card.IsVisible) 'Shared operand reference does not open the same editable action.'
        Select-ModelingNode $editor $tree 'first'
        Invoke-ModelingKey $tree Delete
        $second = $tree.Items | Where-Object { $_.Node.Name -ceq 'second' }
        Assert ($second.Inputs[1].Node.Name -ceq 'b' -and $second.Inputs[1].Icon -ceq 'Cylinder' -and
            -not ($tree.Items | Where-Object { $_.Node.Name -ceq 'b' }) -and
            $accepted.Content.Children.Count -eq 3) 'Deleting the first consumer failed to rehome the shared cutter.'
        Click-ModelingButton $undo
        $first = $tree.Items | Where-Object { $_.Node.Name -ceq 'first' }
        $second = $tree.Items | Where-Object { $_.Node.Name -ceq 'second' }
        Assert ($first.Inputs[1].Icon -ceq 'Cylinder' -and $second.Inputs[1].Inputs.Count -eq 0) 'Undo failed to restore canonical and linked shared operands.'
    } finally {
        [IO.File]::WriteAllText($lua, $original)
        [void]$open.Invoke($editor, $folder)
    }
}
