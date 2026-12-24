function Find-OperandSelectionRow($rows, [string]$name) {
    foreach ($row in $rows) {
        # Canonical construction identity is semantic, not determined by whether
        # the row happens to have a drawing (references also have a chain icon).
        $flags = [Reflection.BindingFlags]'Instance, NonPublic'
        if ($row.Node.Name -ceq $name -and $row.GetType().GetProperty('IsConstruction', $flags).GetValue($row.PSObject.BaseObject)) { return $row }
        $nested = Find-OperandSelectionRow $row.Inputs $name
        if ($nested) { return $nested }
    }
}

function Assert-OperandSelectionBounds($bounds, [double[]]$expected, [string]$message) {
    Assert (-not $bounds.IsEmpty -and
        [Math]::Abs($bounds.X - $expected[0]) -lt 1e-6 -and
        [Math]::Abs($bounds.Y - $expected[1]) -lt 1e-6 -and
        [Math]::Abs($bounds.Z - $expected[2]) -lt 1e-6 -and
        [Math]::Abs($bounds.SizeX - $expected[3]) -lt 1e-6 -and
        [Math]::Abs($bounds.SizeY - $expected[4]) -lt 1e-6 -and
        [Math]::Abs($bounds.SizeZ - $expected[5]) -lt 1e-6) $message
}

function Test-BooleanOperandSelection($editor, [string]$json, [string]$lua) {
    $original = [IO.File]::ReadAllText($lua)
    $originalJson = [IO.File]::ReadAllText($json)
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $folder = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $tree = $editor.FindName('Constructions')
    $scene = $editor.FindName('Scene')
    $card = $editor.FindName('ModelingDraft')
    $outline = $scene.FindName('OperandSelectionOutline')
    $accepted = $scene.FindName('AcceptedGeometry')
    $selectedEdges = $scene.FindName('SelectedEdges')
    $viewport = $scene.FindName('Viewport')
    $originalCamera = $viewport.Camera
    $originalOrthographic = $viewport.Orthographic
    $bounds = $scene.GetType().GetField('_operandSelectionBounds', $flags)
    $undo = $editor.FindName('UndoModelingButton')
    $none = [Windows.Input.ModifierKeys]::None
    $ctrl = [Windows.Input.ModifierKeys]::Control
    # The owner's scenario: two transformed copies are distinct cutters, after
    # three cuts an additional block is united with the result.
    $source = @'
-- LCE: RengaObjectType=Equipment
local block_1 = CreateBlock(100, 100, 100)
local cylinder_1 = CreateRightCircularCylinder(20, 100)
local clone_1 = cylinder_1:Clone():Rotate(Axis3D(Point3D(0, 0, 0), Vector3D(0, 1, 0)), math.rad(90)):Shift(-50, 0, 50)
local clone_2 = clone_1:Clone():Rotate(Axis3D(Point3D(0, 0, 0), Vector3D(0, 0, 1)), math.rad(90))
local detailedGeometry = ModelGeometry()
local subtract_1 = Subtract(block_1, cylinder_1)
local subtract_2 = Subtract(subtract_1, clone_1)
local subtract_3 = Subtract(subtract_2, clone_2)
local block_2 = CreateBlock(100, 100, 100):Shift(50, 50, 50)
local unite_1 = Unite(block_2, subtract_3)
detailedGeometry:AddSolid(unite_1)
Style.SetDetailedGeometry(detailedGeometry)
'@
    try {
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not open the three-cut and union selection fixture.'
        # Use a fresh camera after opening; previous scenarios can switch projections
        # and leave a different camera/frustum active.
        $viewport.Orthographic = $false
        $camera = [Windows.Media.Media3D.PerspectiveCamera]::new()
        $camera.Position = [Windows.Media.Media3D.Point3D]::new(500, -700, 640)
        $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(-500, 700, -590)
        $camera.UpDirection = [Windows.Media.Media3D.Vector3D]::new(0, 0, 1)
        $camera.NearPlaneDistance = 10
        $camera.FarPlaneDistance = 1000000
        $camera.FieldOfView = 45
        $viewport.Camera = $camera
        $editor.UpdateLayout()
        $result = Find-OperandSelectionRow $tree.Items 'unite_1'
        $clone1 = Find-OperandSelectionRow $tree.Items 'clone_1'
        $clone2 = Find-OperandSelectionRow $tree.Items 'clone_2'
        $cylinder = Find-OperandSelectionRow $tree.Items 'cylinder_1'
        $cut = Find-OperandSelectionRow $tree.Items 'subtract_2'
        Assert ($result -and $clone1 -and $clone2 -and $cylinder -and $cut -and $accepted.Content.Children.Count -eq 1) 'The selection fixture did not produce the nested tree and one result.'
        Select-ConstructionRow $tree $clone1 $none
        Assert-OperandSelectionBounds ($bounds.GetValue($scene)) @(-50,-20,30,100,40,40) 'Clone 1 selection did not highlight the consumed transformed cylinder.'
        $editor.UpdateLayout()
        [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
        Assert (-not $outline.Data.IsEmpty()) "Consumed selection outline is empty (viewport $($viewport.Viewport.RenderSize), camera $($viewport.Camera.Position), direction $($viewport.Camera.LookDirection), near $($viewport.Camera.NearPlaneDistance), far $($viewport.Camera.FarPlaneDistance))."
        Assert (-not $outline.IsHitTestVisible) 'The consumed selection outline intercepts scene input.'
        $rimFigures = [Windows.Media.PathGeometry]::CreateFromGeometry($outline.Data).Figures
        Assert ($rimFigures.Count -eq 2 -and $outline.StrokeDashArray.Count -eq 2) 'The two 64-segment cylinder rims restart the dash pattern instead of forming continuous contours.'
        Assert ($accepted.Content.Children.Count -eq 1) "Consumed selection changed publication: $($accepted.Content.Children.Count) bodies."
        $projectedBefore = $outline.Data.Bounds
        $camera.Position = [Windows.Media.Media3D.Point3D]::new(800, -400, 640)
        $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(-800, 400, -590)
        $editor.UpdateLayout()
        [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
        Assert ($outline.Data.Bounds -ne $projectedBefore) 'Operand outline did not follow camera rotation.'
        Select-ConstructionRow $tree $clone2 $none
        Assert-OperandSelectionBounds ($bounds.GetValue($scene)) @(-20,-50,30,40,100,40) 'Clone 2 highlighted its source rather than its own placement.'
        Select-ConstructionRow $tree $cylinder $ctrl
        Assert-OperandSelectionBounds ($bounds.GetValue($scene)) @(-20,-50,0,40,100,100) 'Multiple selections lost one of the nested bodies.'
        Select-ConstructionRow $tree $cylinder $none
        $radius = Get-ModelingField $editor $card 0
        $radius.Text = '25'
        Assert-OperandSelectionBounds ($bounds.GetValue($scene)) @(-25,-25,0,50,50,100) 'The old selection outline obscured the edited operand phantom.'
        Assert ([IO.File]::ReadAllText($lua) -ceq $source -and -not $undo.IsEnabled) 'A draft preview persisted the changed radius.'
        $radius.Text = '0'
        Assert ($outline.Data.IsEmpty()) 'An invalid draft retained a stale operand outline.'
        $radius.Text = '20'
        Assert-OperandSelectionBounds ($bounds.GetValue($scene)) @(-20,-20,0,40,40,100) 'Restoring the original value did not restore the selection outline.'
        Select-ConstructionRow $tree $cut $none
        Assert-OperandSelectionBounds ($bounds.GetValue($scene)) @(-50,-50,0,100,100,100) 'Selecting an intermediate Boolean did not show its result.'
        Toggle-ConstructionVisibility $editor $result
        Assert ($bounds.GetValue($scene).IsEmpty -and $outline.Data.IsEmpty() -and $accepted.Content.Children.Count -eq 0) 'Operand outline resurrected a hidden result.'
        Toggle-ConstructionVisibility $editor $result
        Assert (-not $bounds.GetValue($scene).IsEmpty -and $accepted.Content.Children.Count -eq 1) 'Showing the result did not restore its selected operand outline.'
        Select-ConstructionRow $tree $result $none
        Assert ($bounds.GetValue($scene).IsEmpty -and $outline.Data.IsEmpty() -and $selectedEdges.Points.Count -gt 0) 'Published selection did not replace the transient operand outline.'
        Clear-ConstructionSelection $tree
        Assert ($outline.Data.IsEmpty() -and $accepted.Content.Children.Count -eq 1 -and -not $undo.IsEnabled -and
            [IO.File]::ReadAllText($lua) -ceq $source -and [IO.File]::ReadAllText($json) -ceq $originalJson) 'Selection or visibility changed saved geometry or history.'
        Select-ConstructionRow $tree $cylinder $none
        Assert (-not $outline.Data.IsEmpty()) 'Cylinder selection failed before reopening.'
        [IO.File]::WriteAllText($lua, 'local replacement = CreateBlock(30, 30, 30)')
        Assert ($open.Invoke($editor, $folder)) 'Could not open replacement source.'
        Assert ($outline.Data.IsEmpty() -and $bounds.GetValue($scene).IsEmpty) 'Old selection survived a source/template change.'
    } finally {
        $viewport.Orthographic = $originalOrthographic
        $viewport.Camera = $originalCamera
        [IO.File]::WriteAllText($lua, $original)
        [void]$open.Invoke($editor, $folder)
    }
}

function Get-BooleanSceneVolume($accepted) {
    $total = 0.0
    foreach ($mesh in $accepted.Content.Children) { $total += Get-BooleanMeshVolume $mesh }
    return $total
}

function Test-TransformedBooleanOperand($editor, [string]$json, [string]$lua) {
    $original = [IO.File]::ReadAllText($lua)
    $originalJson = [IO.File]::ReadAllText($json)
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $folder = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $parameters = $originalJson | ConvertFrom-Json
    $parameters | Add-Member NoteProperty styleParameters @(@{ name = 'Dimensions'; text = 'Dimensions'; params = @(
        @{ name = 'Width'; text = 'Width'; type = 'Length'; default = 20; min = 10; max = 40 }
    ) }) -Force
    $source = @'
local width = Style.GetParameterValues()["Dimensions"]["Width"]
local a = CreateBlock(100, 100, 100)
local c = CreateBlock(width, 20, 120)
local moved = c:Clone():Shift(30, 0, -10)
local cut = Subtract(a, moved)
local b = CreateBlock(20, 20, 20):Shift(70, 0, 0)
local geometry = ModelGeometry()
geometry:AddSolid(cut)
geometry:AddSolid(b)
Style.SetDetailedGeometry(geometry)
'@
    $tree = $editor.FindName('Constructions')
    $scene = $editor.FindName('Scene')
    $bounds = $scene.GetType().GetField('_operandSelectionBounds', $flags)
    $accepted = $scene.FindName('AcceptedGeometry')
    $draft = $scene.FindName('DraftGeometry')
    $card = $editor.FindName('ModelingDraft')
    $palette = $editor.FindName('ModelingTools')
    $union = $palette.FindName('UniteButton')
    $undo = $editor.FindName('UndoModelingButton')
    $trials = $editor.FindName('SizeTrials')
    $enabled = $trials.FindName('TrialEnabled')
    $inspector = $editor.FindName('InspectorTabs')
    $originalTab = $inspector.SelectedItem
    $none = [Windows.Input.ModifierKeys]::None
    $ctrl = [Windows.Input.ModifierKeys]::Control
    try {
        [IO.File]::WriteAllText($json, ($parameters | ConvertTo-Json -Depth 8))
        [IO.File]::WriteAllText($lua, $source)
        $savedJson = [IO.File]::ReadAllText($json)
        Assert ($open.Invoke($editor, $folder)) 'Could not open transformed operand fixture.'
        $moved = Find-OperandSelectionRow $tree.Items 'moved'
        $shift = Find-OperandSelectionRow $tree.Items 'moved:Shift:1'
        $b = Find-OperandSelectionRow $tree.Items 'b'
        Assert ($moved -and $shift -and $b -and $accepted.Content.Children.Count -eq 2) 'Missing transformed operand or independently published body.'
        Select-ConstructionRow $tree $moved $none
        Assert-OperandSelectionBounds ($bounds.GetValue($scene)) @(20,-10,-10,20,20,120) 'Clone root did not highlight translated cutter.'
        $inspector.SelectedItem = $editor.FindName('SizeTrialTab')
        $editor.UpdateLayout()
        $enabled.IsChecked = $true
        $input = Get-TrialInput $editor $trials 'Dimensions / Width'
        Set-ModelingInput $input '30'
        Assert-OperandSelectionBounds ($bounds.GetValue($scene)) @(15,-10,-10,30,20,120) 'Trial width did not update the selected operand outline.'
        $total = Get-BooleanSceneVolume $accepted
        Assert ([Math]::Abs($total - 948000) -lt 0.01) 'Trial outline and Boolean result disagree.'
        $enabled.IsChecked = $false
        Assert-OperandSelectionBounds ($bounds.GetValue($scene)) @(20,-10,-10,20,20,120) 'Resetting the trial did not restore the selected operand outline.'
        $total = Get-BooleanSceneVolume $accepted
        Assert ([Math]::Abs($total - 968000) -lt 0.01 -and -not $undo.IsEnabled -and
            [IO.File]::ReadAllText($lua) -ceq $source -and [IO.File]::ReadAllText($json) -ceq $savedJson) 'Trial reset did not restore geometry or changed saved source/history.'
        $shiftButton = $palette.FindName('ShiftButton')
        $rotateButton = $palette.FindName('RotateButton')
        $cloneButton = $palette.FindName('CloneButton')
        Assert ($shiftButton.IsVisible -and $shiftButton.IsEnabled -and $rotateButton.IsEnabled -and $cloneButton.IsEnabled) 'A consumed copy selected in the tree has no action panel.'
        Click-ModelingButton $shiftButton
        Set-ModelingInput (Get-ModelingField $editor $card 0) '20'
        Assert ([IO.File]::ReadAllText($lua) -ceq $source) 'New cutter movement wrote a draft.'
        Click-ModelingButton $card.FindName('ApplyButton')
        $movedSource = [IO.File]::ReadAllText($lua)
        Assert ($movedSource.Contains('c:Clone():Shift(30, 0, -10):Shift(20, 0, 0)') -and
            -not $movedSource.Contains('geometry:AddSolid(moved)') -and $accepted.Content.Children.Count -eq 2 -and
            [Math]::Abs((Get-BooleanSceneVolume $accepted) - 988000) -lt 0.01) 'Moving a consumed copy failed to update the cut or published the cutter.'
        Click-ModelingButton $undo
        Assert ([IO.File]::ReadAllText($lua) -ceq $source) 'Consumed copy movement was not one undo step.'
        $moved = Find-OperandSelectionRow $tree.Items 'moved'
        Select-ConstructionRow $tree $moved $none
        Click-ModelingButton $cloneButton
        $clonedSource = [IO.File]::ReadAllText($lua)
        Assert ($clonedSource.Contains('local clone_1 = moved:Clone()') -and
            $clonedSource.Contains('geometry:AddSolid(clone_1)') -and
            -not $clonedSource.Contains('geometry:AddSolid(moved)') -and
            $clonedSource.Contains('Subtract(a, moved)') -and $accepted.Content.Children.Count -eq 3) 'Copying a consumed body did not publish only the new independent copy.'
        Click-ModelingButton $undo
        Assert ([IO.File]::ReadAllText($lua) -ceq $source) 'Copying a consumed body was not one undo step.'
        # Reopen the original fixture to reset history and recover fresh row containers.
        Assert ($open.Invoke($editor, $folder)) 'Could not reopen consumed copy fixture.'
        $moved = Find-OperandSelectionRow $tree.Items 'moved'
        $shift = Find-OperandSelectionRow $tree.Items 'moved:Shift:1'
        $b = Find-OperandSelectionRow $tree.Items 'b'
        Select-ConstructionRow $tree $moved $none
        # Selecting a clone and its Shift row refers to one physical terminal.
        Select-ConstructionRow $tree $shift $ctrl
        Assert (-not $union.IsEnabled) 'A clone and its transformation were treated as two independent operands.'
        Select-ConstructionRow $tree $b $ctrl
        Assert $union.IsEnabled 'A transformed nested operand and a distinct body did not enable union.'
        Click-ModelingButton $union
        Assert ($draft.Content -and [Math]::Abs($draft.Content.Bounds.X - 20) -lt 1e-6 -and
            [Math]::Abs($draft.Content.Bounds.SizeX - 60) -lt 1e-6 -and
            [Math]::Abs((Get-BooleanMeshVolume $draft.Content) - 56000) -lt 0.01) 'Union preview did not use the translated cutter highlighted by the tree.'
        Invoke-ModelingKey $tree Enter
        $saved = [IO.File]::ReadAllText($lua)
        Assert ($saved.Contains('Unite(b, moved)') -and $saved.Contains('Subtract(a, moved)') -and
            -not $saved.Contains('geometry:AddSolid(b)') -and $accepted.Content.Children.Count -eq 2) 'Union did not preserve the terminal operand or its existing consumer.'
        Click-ModelingButton $undo
        Assert ([IO.File]::ReadAllText($lua) -ceq $source -and [IO.File]::ReadAllText($json) -ceq $savedJson) 'Undo did not restore the original transformed operand publication.'
        Click-ModelingButton $editor.FindName('RedoModelingButton')
        $result = $tree.Items | Where-Object { $_.Node.Operation -ceq 'Unite' }
        $menu = Open-BooleanOperationMenu $editor $tree $result
        try {
            Assert $menu.Items[0].IsEnabled 'The new shared operation could not be cancelled.'
            Click-BooleanOperationMenu $menu
        } finally { Close-BooleanOperationMenu $editor $menu }
        $released = [IO.File]::ReadAllText($lua)
        Assert ($released.Contains('Subtract(a, moved)') -and $released.Contains('geometry:AddSolid(b)') -and
            -not $released.Contains('geometry:AddSolid(moved)') -and $released -cnotmatch 'local unite_' -and
            $accepted.Content.Children.Count -eq 2) 'Cancelling one operation republished the cutter still used by subtraction.'
        # Hand-written STDL aliases do not represent immutable versions. Save
        # syntactically valid Lua through the actual editor but hide unsupported
        # visual geometry and forbid automatic edits until the source is clear.
        $ambiguous = $source.Replace('local cut =', "local moved_again = moved:Shift(0, 20, 0)`nlocal independent = moved:Clone():Shift(200, 0, 0)`nlocal cut =")
        $ambiguous = $ambiguous.Replace('local b =', "local cut_other = Subtract(a, moved_again)`nlocal b =")
        $ambiguous = $ambiguous.Replace('geometry:AddSolid(b)', "geometry:AddSolid(b)`ngeometry:AddSolid(cut_other)`ngeometry:AddSolid(independent)")
        Assert ($open.Invoke($editor, $folder)) 'Could not reopen the supported result before the alias check.'
        $editable = Find-OperandSelectionRow $tree.Items 'b:Shift:1'
        Select-ConstructionRow $tree $editable $none
        Assert ($card.IsVisible -and $draft.Content) 'Expected a visible draft before the alias warning.'
        $pane = $editor.FindName('SourcesPane')
        $luaView = $pane.FindName('LuaSource')
        $code = $luaView.FindName('Code')
        $sync = $pane.GetType().GetMethod('SynchronizeLua', $flags)
        $status = $editor.FindName('ConstructionSourceStatus')
        $code.Text = $ambiguous
        [void]$sync.Invoke($pane, $null)
        Assert ($tree.Items.Count -eq 0 -and $accepted.Content.Children.Count -eq 0 -and
            $bounds.GetValue($scene).IsEmpty -and -not $union.IsEnabled -and -not $draft.Content -and -not $card.IsVisible -and
            $status.Text.Contains('Shift/Rotate')) 'Unsupported mutable aliases were displayed as a current editable model.'
        Save-Source $luaView
        Assert ([IO.File]::ReadAllText($lua) -ceq $ambiguous -and [IO.File]::ReadAllText($json) -ceq $savedJson -and
            $tree.Items.Count -eq 0 -and -not $undo.IsEnabled) 'A visualization warning blocked valid manual Lua saving or changed history.'
        if ($card.IsVisible) { Invoke-ModelingKey $tree Escape }
        # Correct the aliases: the latest binding is reused unchanged, while
        # independent geometry uses Clone. Both shared branches reference it.
        $supported = $ambiguous.Replace('independent = moved:Clone()', 'independent = moved_again:Clone()')
        $supported = $supported.Replace('cut = Subtract(a, moved)', 'cut = Subtract(a, moved_again)')
        $code.Text = $supported
        Save-Source $luaView
        [void]$sync.Invoke($pane, $null)
        Assert ($accepted.Content.Children.Count -eq 4 -and -not $status.Text.Contains('Shift/Rotate') -and
            [IO.File]::ReadAllText($lua) -ceq $supported) 'Correcting the aliases did not restore the visual model.'
        $moved = Find-OperandSelectionRow $tree.Items 'moved'
        $shift = Find-OperandSelectionRow $tree.Items 'moved:Shift:1'
        $current = Find-OperandSelectionRow $tree.Items 'moved_again'
        $other = Find-OperandSelectionRow $tree.Items 'cut_other'
        $link = $other.Inputs | Where-Object { $_.Node.Name -ceq 'moved_again' -and $_.Icon -ceq 'OperandLink' }
        $independent = Find-OperandSelectionRow $tree.Items 'independent'
        Assert ($moved -and $shift -and $current -and $link -and $independent) 'Missing canonical current body, shared link or independent clone.'
        Select-ConstructionRow $tree $moved $none
        Assert-OperandSelectionBounds ($bounds.GetValue($scene)) @(20,10,-10,20,20,120) 'Clone root did not identify its latest valid terminal.'
        Select-ConstructionRow $tree $shift $none
        Assert-OperandSelectionBounds ($bounds.GetValue($scene)) @(20,10,-10,20,20,120) 'Selecting an earlier transformation displayed a stale physical body.'
        Select-ConstructionRow $tree $link $ctrl
        $subtract = $palette.FindName('SubtractButton')
        $intersect = $palette.FindName('IntersectButton')
        Assert (-not $union.IsEnabled -and -not $subtract.IsEnabled -and -not $intersect.IsEnabled -and
            $accepted.Content.Children.Count -eq 4 -and [IO.File]::ReadAllText($lua) -ceq $supported) 'Two references to the same current body enabled a Boolean.'
        Select-ConstructionRow $tree $current $none
        Select-ConstructionRow $tree $independent $ctrl
        Assert ($union.IsEnabled -and $subtract.IsEnabled -and $intersect.IsEnabled) 'A distinct clone was not accepted.'
        $cut = Find-OperandSelectionRow $tree.Items 'cut'
        Select-ConstructionRow $tree $cut $none
        $roles = Get-BooleanOperandChoice $editor $card 0
        Assert ('moved_again' -in $roles.Items.Name -and 'moved:Shift:1' -notin $roles.Items.Name -and
            'independent:Shift:1' -in $roles.Items.Name) 'Stale or legitimate saved role options were wrong.'
        $apply = $card.FindName('ApplyButton')
        $null = Choose-BooleanOperand $editor $card 0 'independent:Shift:1'
        Assert $apply.IsEnabled 'A distinct clone could not replace the source of a saved subtraction.'
        $null = Choose-BooleanOperand $editor $card 0 'a'
        $choice = Choose-BooleanOperand $editor $card 0 'moved_again'
        Assert ($apply.IsEnabled -and (Get-BooleanOperandChoice $editor $card 1).SelectedItem.Name -ceq 'a') 'Swapping the original legitimate roles was blocked.'
        Invoke-ModelingKey $choice Escape
        Assert ([IO.File]::ReadAllText($lua) -ceq $supported -and [IO.File]::ReadAllText($json) -ceq $savedJson -and
            -not $undo.IsEnabled -and $accepted.Content.Children.Count -eq 4) 'Discarding saved role changes changed source or history.'

    } finally {
        if ($enabled.IsChecked) { $enabled.IsChecked = $false }
        if ($card.IsVisible) { Invoke-ModelingKey $tree Escape }
        [IO.File]::WriteAllText($lua, $original)
        [IO.File]::WriteAllText($json, $originalJson)
        [void]$open.Invoke($editor, $folder)
        $inspector.SelectedItem = $originalTab
    }
}
