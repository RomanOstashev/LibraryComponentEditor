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
        [void]$editor.Activate()
        [void][Windows.Input.Keyboard]::Focus($width)
        Set-ModelingInput $width '115'
        $menu = Open-BooleanOperationMenu $editor $tree $third
        try {
            Assert (-not $menu.Items[0].IsEnabled -and $tree.SelectedItem.Node.Name -ceq 'block' -and
                [IO.File]::ReadAllText($lua) -ceq $source -and -not $undo.IsEnabled) 'Right-click committed a draft or changed the selected operand.'
        } finally { Close-BooleanOperationMenu $editor $menu }
        Assert ($width.IsKeyboardFocused -and $width.Text -ceq '115' -and
            [IO.File]::ReadAllText($lua) -ceq $source) 'Closing the operation menu lost pending input or focus.'
        $width.Text = '120'
        Invoke-ModelingKey $width Enter
        Assert ([IO.File]::ReadAllText($lua).Contains('CreateBlock(120,') -and
            [Math]::Abs($accepted.Content.Bounds.SizeX - 120) -lt 1e-6) 'Editing a nested primitive did not recalculate its Boolean result.'
        # Cancelling an intermediate Boolean explicitly lists the dependent result.
        # Declining leaves both operations and the history untouched; accepting
        # releases both sets of operands as one undoable change.
        $beforeCascade = [IO.File]::ReadAllText($lua)
        Select-ModelingNode $editor $tree 'cut_2'
        $second = $tree.Items[0].Inputs[0]
        foreach ($choice in @('CancelButton', 'ConfirmButton')) {
            $menu = Open-BooleanOperationMenu $editor $tree $second
            try {
                Assert ($menu.Items[0].IsEnabled) 'The saved intermediate Boolean cannot be cancelled.'
                Invoke-ConfirmationDialog $editor { Click-BooleanOperationMenu $menu } 'Отмена операции' $choice 'Отменить' `
                    'При отмене выбранной операции будут также удалены зависимые построения (1): «cut_3». Продолжить?'
            } finally { Close-BooleanOperationMenu $editor $menu }
            if ($choice -eq 'CancelButton') {
                Assert ([IO.File]::ReadAllText($lua) -ceq $beforeCascade -and $tree.Items[0].Node.Name -ceq 'cut_3') 'Declining operation cancellation changed the chain.'
            }
        }
        $afterCascade = [IO.File]::ReadAllText($lua)
        Assert ($afterCascade -cnotmatch 'local cut_[23]' -and $afterCascade.Contains('geometry:AddSolid(cut_1)') -and
            $afterCascade.Contains('geometry:AddSolid(cutter_2)') -and $afterCascade.Contains('geometry:AddSolid(cutter_3)') -and
            $accepted.Content.Children.Count -eq 3) 'Cancelling an intermediate operation did not release its operands.'
        Click-ModelingButton $undo
        Assert ([IO.File]::ReadAllText($lua) -ceq $beforeCascade -and $tree.Items[0].Node.Name -ceq 'cut_3') 'Undo did not restore the complete cancelled cascade.'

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
            $link.Node.Id -eq ($cutter.Inputs | Where-Object Icon -ceq 'Shift').Node.Id -and $link.Icon -ceq 'OperandLink' -and
            $link.Inputs.Count -eq 0 -and $copy.Inputs[0].Node.Name -ceq 'a') 'Shared physical bodies were duplicated or their reference lost.'
        Toggle-ConstructionVisibility $editor $first
        Assert ($accepted.Content.Children.Count -eq 2 -and $copy.VisibilityState -ceq 'Visible' -and
            $second.VisibilityState -ceq 'Visible' -and $cutter.VisibilityState -ceq 'Unavailable' -and
            [IO.File]::ReadAllText($lua) -ceq $shared) 'Boolean visibility hid another result or saved presentation state.'
        Toggle-ConstructionVisibility $editor $first
        Select-ConstructionRow $tree $link $none
        Assert ($tree.SelectedItem.Node.Id -eq $link.Node.Id -and $card.IsVisible) 'Shared operand reference does not open the same editable action.'
        $editor.UpdateLayout()
        $container = $tree.GetType().GetMethod('FindNativeContainer', $flags).Invoke($tree, @($link.PSObject.BaseObject))
        Assert ($null -ne $container) 'Shared operand link has no visible tree container.'
        $linkIcon = Find-ModelingVisual $container {
            param($element)
            $element -is [Windows.Controls.Image] -and $element.Name -eq 'ToolIcon'
        }
        Assert ($linkIcon.IsVisible -and $linkIcon.Width -eq 16 -and $linkIcon.Height -eq 16 -and
            [object]::ReferenceEquals($linkIcon.Source, $linkIcon.TryFindResource('OperandLinkIcon'))) 'Shared operand link does not display the chain drawing.'

        # The model was reopened from disk, with no session Undo available.
        # Right-click another operation without changing the existing row selection.
        Assert (-not $undo.IsEnabled) 'A reopened template unexpectedly has an undo entry.'
        $menu = Open-BooleanOperationMenu $editor $tree $first
        try {
            Assert ($menu.Items[0].IsEnabled -and $tree.SelectedItem.Node.Id -eq $link.Node.Id) 'Right-click selected a different body or hid cancellation after reopen.'
            Click-BooleanOperationMenu $menu
        } finally { Close-BooleanOperationMenu $editor $menu }
        $restored = [IO.File]::ReadAllText($lua)
        Assert ($restored -cnotmatch 'local first =|AddSolid\(first\)|AddSolid\(b\)' -and
            $restored.Contains('geometry:AddSolid(a)') -and $restored.Contains('geometry:AddSolid(copy)') -and
            $restored.Contains('geometry:AddSolid(second)')) 'Cancellation republished a shared cutter or removed independent geometry.'
        $second = $tree.Items | Where-Object { $_.Node.Name -ceq 'second' }
        Assert ($second.Inputs[1].Node.Name -ceq 'b' -and $second.Inputs[1].Icon -ceq 'Cylinder' -and
            -not ($tree.Items | Where-Object { $_.Node.Name -ceq 'b' }) -and
            $accepted.Content.Children.Count -eq 3) 'Deleting the first consumer failed to rehome the shared cutter.'
        Click-ModelingButton $undo
        $first = $tree.Items | Where-Object { $_.Node.Name -ceq 'first' }
        $second = $tree.Items | Where-Object { $_.Node.Name -ceq 'second' }
        Assert ($first.Inputs[1].Icon -ceq 'Cylinder' -and $second.Inputs[1].Icon -ceq 'OperandLink' -and $second.Inputs[1].Inputs.Count -eq 0) 'Undo failed to restore canonical and linked shared operands.'
        Test-MixedBooleanCancellation $editor $json $lua
    } finally {
        [IO.File]::WriteAllText($lua, $original)
        [void]$open.Invoke($editor, $folder)
    }
}


function Open-BooleanOperationMenu($editor, $tree, $row) {
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $editor.UpdateLayout()
    $container = $tree.GetType().GetMethod('FindNativeContainer', $flags).Invoke($tree, @($row.PSObject.BaseObject))
    Assert ($null -ne $container) 'The operation row is not visible for right-click.'
    $surface = Find-ModelingVisual $container {
        param($element)
        $element -is [Windows.FrameworkElement] -and $element.Name -eq 'RowSurface' -and $element.DataContext -eq $row
    }
    Assert ($null -ne $surface) 'The operation has no clickable header.'
    foreach ($event in @([Windows.Input.Mouse]::PreviewMouseDownEvent, [Windows.Input.Mouse]::PreviewMouseUpEvent)) {
        $click = [Windows.Input.MouseButtonEventArgs]::new([Windows.Input.Mouse]::PrimaryDevice,
            [Environment]::TickCount, [Windows.Input.MouseButton]::Right)
        $click.RoutedEvent = $event
        $surface.RaiseEvent($click)
        Assert $click.Handled 'The Boolean row did not handle right-click.'
    }
    $menu = $tree.GetType().GetField('_operationMenu', $flags).GetValue($tree)
    Assert ($null -ne $menu -and $menu.IsOpen -and $menu.Style -eq $tree.FindResource('LceContextMenu') -and
        $menu.Items.Count -eq 1 -and $menu.Items[0].Header -ceq 'Отменить операцию') 'The Boolean operation menu did not open.'
    $scene = $editor.FindName('Scene')
    $sceneMenu = $scene.GetType().GetMethod('CreateVisibilityMenu', $flags).Invoke($scene, @($null, $null))
    $undoIcon = $tree.FindResource('UndoModelingIcon')
    Assert ($menu.Style -eq $sceneMenu.Style -and $menu.Items[0].Style -eq $sceneMenu.Items[0].Style -and
        $menu.Items[0].Icon.Source -eq $undoIcon -and
        $menu.Items[0].Icon.Style -eq $sceneMenu.Items[0].Icon.Style -and
        $menu.Items[0].Icon.Style -eq $tree.FindResource('LceContextCommandIcon') -and
        $menu.Items[0].Icon.Width -eq 16 -and $menu.Items[0].Icon.Height -eq 16 -and
        [string]::IsNullOrEmpty($menu.Items[0].InputGestureText)) 'Cancellation did not reuse the scene command style and toolbar Undo icon.'
    return ,$menu
}

function Click-BooleanOperationMenu($menu) {
    $menu.Items[0].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.MenuItem]::ClickEvent))
}

function Close-BooleanOperationMenu($editor, $menu) {
    $menu.IsOpen = $false
    [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
}


function Test-MixedBooleanCancellation($editor, [string]$json, [string]$lua) {
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $folder = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $tree = $editor.FindName('Constructions')
    $pane = $editor.FindName('SourcesPane')
    $luaView = $pane.FindName('LuaSource')
    $code = $luaView.FindName('Code')
    $sync = $pane.GetType().GetMethod('SynchronizeLua', $flags)
    $geometry = $editor.FindName('Scene').FindName('AcceptedGeometry')
    $undo = $editor.FindName('UndoModelingButton')
    $source = @'
local block_1 = CreateBlock(100, 100, 100)
local cylinder_1 = CreateRightCircularCylinder(20, 120):Shift(0, 0, -10)
local clone_1 = cylinder_1:Clone():Shift(300, 0, 0)
local subtract_1 = Subtract(block_1, cylinder_1)
local block_2 = CreateBlock(100, 100, 100):Shift(50, 50, 50)
local unite_1 = Unite(block_2, subtract_1)
local geometry = ModelGeometry()
geometry:AddSolid(clone_1)
geometry:AddSolid(unite_1)
Style.SetDetailedGeometry(geometry)
'@
    [IO.File]::WriteAllText($lua, $source)
    Assert ($open.Invoke($editor, $folder)) 'Could not open mixed Boolean fixture.'
    Select-ModelingNode $editor $tree 'unite_1'
    $union = $tree.Items | Where-Object { $_.Node.Name -ceq 'unite_1' }
    $id = $union.Node.Id
    Assert ($tree.Items.Count -eq 2 -and $geometry.Content.Children.Count -eq 2) 'Mixed fixture must include the union and the independent copy.'

    # A same-source reparse may run while the user is reading the popup.
    # It recreates rows but must not invalidate the command for the same operation.
    $menu = Open-BooleanOperationMenu $editor $tree $union
    try {
        Assert $menu.Items[0].IsEnabled 'Union cancellation unavailable after reopening.'
        [void]$sync.Invoke($pane, $null)
        $current = $tree.Items | Where-Object { $_.Node.Name -ceq 'unite_1' }
        Assert ($current.Node.Id -eq $id -and -not [object]::ReferenceEquals($current, $union)) 'Regression did not rebuild the union row with its original identity.'
        Click-BooleanOperationMenu $menu
    } finally { Close-BooleanOperationMenu $editor $menu }
    $afterUnion = [IO.File]::ReadAllText($lua)
    Assert ($afterUnion -cnotmatch 'local unite_1 =|AddSolid\(unite_1\)' -and
        $afterUnion.Contains('geometry:AddSolid(subtract_1)') -and $afterUnion.Contains('geometry:AddSolid(block_2)') -and
        $afterUnion.Contains('geometry:AddSolid(clone_1)') -and $tree.Items.Count -eq 3 -and
        -not ($tree.Items | Where-Object { $_.Node.Name -ceq 'unite_1' }) -and
        $geometry.Content.Children.Count -eq 3 -and $undo.IsEnabled) 'Cancelling union retained its root or failed to restore the released branches after reparse.'

    # The next operation is immediately cancellable, without reopening the template.
    $cut = $tree.Items | Where-Object { $_.Node.Name -ceq 'subtract_1' }
    $menu = Open-BooleanOperationMenu $editor $tree $cut
    try { Click-BooleanOperationMenu $menu }
    finally { Close-BooleanOperationMenu $editor $menu }
    $afterCut = [IO.File]::ReadAllText($lua)
    Assert ($afterCut -cnotmatch 'local subtract_1 =|AddSolid\(subtract_1\)' -and
        $afterCut.Contains('geometry:AddSolid(block_1)') -and $afterCut.Contains('geometry:AddSolid(cylinder_1)') -and
        $afterCut.Contains('geometry:AddSolid(block_2)') -and $afterCut.Contains('geometry:AddSolid(clone_1)') -and
        -not ($tree.Items | Where-Object { $_.Node.Name -in @('unite_1', 'subtract_1') }) -and
        $geometry.Content.Children.Count -eq 4) 'Second cancellation lost a body or retained an obsolete Boolean row.'
    Click-ModelingButton $undo
    Assert ([IO.File]::ReadAllText($lua) -ceq $afterUnion) 'Undo of subtraction also restored the cancelled union.'
    Click-ModelingButton $undo
    Assert ([IO.File]::ReadAllText($lua) -ceq $source) 'Undo of union did not restore its original declaration.'

    # A changed source, even with the same stable ID, must not execute a menu
    # prepared for the old revision.
    $union = $tree.Items | Where-Object { $_.Node.Name -ceq 'unite_1' }
    $id = $union.Node.Id
    $menu = Open-BooleanOperationMenu $editor $tree $union
    $modified = $source + "`n-- external revision"
    try {
        $code.Text = $modified
        Save-Source $luaView
        [void]$sync.Invoke($pane, $null)
        Assert (($tree.Items | Where-Object { $_.Node.Name -ceq 'unite_1' }).Node.Id -eq $id) 'The stale-menu fixture unexpectedly changed semantic identity.'
        Click-BooleanOperationMenu $menu
        Assert ([IO.File]::ReadAllText($lua) -ceq $modified -and
            $editor.FindName('ConstructionSourceStatus').Text -match 'изменились') 'An old popup acted on an updated source revision.'
    } finally { Close-BooleanOperationMenu $editor $menu }

    # Even identical source bytes in a different template are a different target.
    $union = $tree.Items | Where-Object { $_.Node.Name -ceq 'unite_1' }
    $menu = Open-BooleanOperationMenu $editor $tree $union
    $alternate = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString()))).FullName
    try {
        [IO.File]::Copy($json, (Join-Path $alternate 'parameters.json'))
        $otherLua = Join-Path $alternate 'script.lua'
        [IO.File]::WriteAllText($otherLua, $modified)
        Assert ($open.Invoke($editor, [object[]]@($alternate, ''))) 'Could not switch templates while testing stale popup.'
        Click-BooleanOperationMenu $menu
        Assert ([IO.File]::ReadAllText($otherLua) -ceq $modified -and [IO.File]::ReadAllText($lua) -ceq $modified -and
            -not $undo.IsEnabled) 'An old popup cancelled a construction in a different template.'
    } finally {
        Close-BooleanOperationMenu $editor $menu
        [void]$open.Invoke($editor, $folder)
        [IO.Directory]::Delete($alternate, $true)
    }
}
