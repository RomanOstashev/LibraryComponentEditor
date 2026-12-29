function Test-TreeVisibility($editor) {
    $folder = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString()))).FullName
    try {
        $json = Join-Path $folder 'parameters.json'
        $lua = Join-Path $folder 'script.lua'
        $parameters = '{"metadata":{"defaultName":"Visibility"},"ports":[{"name":"Control","text":"Control","flowDirection":"InletAndOutlet","systemCategories":["PowerCircuit"]},{"name":"Aux","text":"Aux","flowDirection":"InletAndOutlet","systemCategories":["PowerCircuit"]}],"styleParameters":[{"name":"Dimensions","text":"Dimensions","params":[{"name":"Width","text":"Width","type":"Length","default":100}]}]}'
        $source = @'
local width = Style.GetParameterValues()["Dimensions"]["Width"]
local original = CreateBlock(width,100,100)
local copy = original:Clone():Shift(400,0,0)
local geometry = ModelGeometry()
geometry:AddSolid(original)
geometry:AddSolid(copy)
Style.SetDetailedGeometry(geometry)
Style.GetPort("Control"):SetPlacement(Placement3D(Point3D(width/2,0,50),Vector3D(1,0,0),Vector3D(0,1,0)))
'@
        [IO.File]::WriteAllText($json, $parameters)
        [IO.File]::WriteAllText($lua, $source)
        Open-TestStyleTemplate $editor $folder
        $editor.UpdateLayout()
        $flags = [Reflection.BindingFlags]'Instance, NonPublic'
        $tree = $editor.FindName('Constructions')
        $scene = $editor.FindName('Scene')
        $geometry = $scene.FindName('AcceptedGeometry')
        $ports = $editor.FindName('Ports')
        $list = $ports.FindName('PortList')
        $branch = $tree.Items | Where-Object { $_.Node.Name -ceq 'original' }
        $copy = $branch.Inputs | Where-Object Icon -eq 'Clone'
        $port = $tree.Items | Where-Object Icon -eq 'Port'
        $declaration = $tree.Items | Where-Object Icon -eq 'ParameterDeclaration'
        Assert ($branch.VisibilityState -ceq 'Visible' -and $copy.VisibilityState -ceq 'Visible' -and
            $port.VisibilityState -ceq 'Visible' -and $declaration.VisibilityState -ceq 'Unavailable' -and
            $geometry.Content.Children.Count -eq 2) 'Available objects or parameter-only rows have incorrect visibility state.'
        $editor.FindName('InspectorTabs').SelectedIndex = 2
        $list.SelectedItem = $list.Items | Where-Object Name -ceq 'Aux'
        Assert ($ports.FindName('PlacementStatus').Text -ceq 'Положение не задано') 'An unplaced port is not distinguished from a placed one.'
        $list.SelectedItem = $list.Items | Where-Object Name -ceq 'Control'
        Assert ($ports.FindName('PlacementStatus').Text -ceq 'Положение задано') 'The placed port status is missing.'

        $branchItem = $tree.ItemContainerGenerator.ContainerFromItem($branch)
        $eye = Find-ConstructionEye $branchItem
        Assert ($eye.IsVisible -and $eye.ToolTip -ceq 'Скрыть (Ctrl+H для выделения)') 'The branch has no visible eye.'
        $branchItem.SetCurrentValue([Windows.Controls.TreeViewItem]::IsExpandedProperty, $true)
        $editor.UpdateLayout()
        $copyItem = $branchItem.ItemContainerGenerator.ContainerFromItem($copy)
        $copyEye = Find-ConstructionEye $copyItem
        $copyShift = $copy.Inputs | Where-Object Icon -eq 'Shift'
        $copyItem.SetCurrentValue([Windows.Controls.TreeViewItem]::IsExpandedProperty, $true)
        $editor.UpdateLayout()
        $shiftItem = $copyItem.ItemContainerGenerator.ContainerFromItem($copyShift)
        Assert ($copyShift.VisibilityState -ceq 'Unavailable' -and
            -not (Find-ConstructionEye $shiftItem).IsVisible -and $copyEye.IsVisible) 'A transformation row duplicated the eye of its physical body.'
        Select-ConstructionRow $tree $port ([Windows.Input.ModifierKeys]::None)
        Select-ConstructionRow $tree $copyShift ([Windows.Input.ModifierKeys]::Control)
        $editor.UpdateLayout()
        $copyItem.SetCurrentValue([Windows.Controls.TreeViewItem]::IsExpandedProperty, $false)
        $branchItem.SetCurrentValue([Windows.Controls.TreeViewItem]::IsExpandedProperty, $false)
        Assert ($port.IsSelectedInSet -and $copyShift.IsSelectedInSet -and -not $branch.IsSelectedInSet -and
            -not $editor.FindName('ModelingDraft').IsVisible) 'Two nested native collapses lost the logical selection.'
        Clear-ConstructionSelection $tree
        $branchItem.SetCurrentValue([Windows.Controls.TreeViewItem]::IsExpandedProperty, $true)
        $editor.UpdateLayout()
        $zero = [Windows.Point]::new(0,0)
        Assert ($copyEye.IsVisible -and [Math]::Abs($copyEye.TranslatePoint($zero, $tree).X - $eye.TranslatePoint($zero, $tree).X) -lt 2) 'Eyes are not right-aligned across nested rows.'
        Toggle-ConstructionVisibility $editor $copy
        $editor.UpdateLayout()
        Assert ($geometry.Content.Children.Count -eq 1 -and $copy.VisibilityState -ceq 'Hidden' -and
            $branch.VisibilityState -ceq 'Mixed' -and $eye.ToolTip -match 'Частично') 'Hiding a child did not update the parent and scene.'
        Click-ModelingButton $eye
        Assert ($branch.VisibilityState -ceq 'Visible' -and $geometry.Content.Children.Count -eq 2) 'Clicking a mixed eye did not show all children.'
        Click-ModelingButton $eye
        Assert ($branch.VisibilityState -ceq 'Hidden' -and $copy.VisibilityState -ceq 'Hidden' -and
            $geometry.Content.Children.Count -eq 0) 'Hiding the parent did not hide both result bodies.'
        $modelIds = $scene.GetType().GetField('_bodyIds', $flags).GetValue($scene)
        $accepted = $scene.GetType().GetField('_acceptedBodyPreviews', $flags).GetValue($scene)
        Assert ($modelIds.Count -eq 0 -and $accepted.Count -eq 0) 'Hidden bodies are still registered for hit testing or accepted preview lookup.'
        Click-ModelingButton $eye
        Assert ($geometry.Content.Children.Count -eq 2) 'Showing the branch did not restore both result bodies.'

        # Clicking an unselected copy from the scene must not use the whole tree branch's eye scope.
        Select-ConstructionRow $tree $branch ([Windows.Input.ModifierKeys]::None)
        $model = $editor.GetType().GetField('_shownConstructionModel', $flags).GetValue($editor)
        $rootMethod = $model.GetType().GetMethod('GetSceneSelectionRoot', $flags)
        $copyResult = @($model.ResultSolids | Where-Object { $rootMethod.Invoke($model, @($_.PSObject.BaseObject)).Id -eq $copy.Node.Id })[0]
        $context = $editor.GetType().GetMethod('ChangeContextVisibility', $flags)
        [void]$context.Invoke($editor, @($copyResult.Id,$null,$false))
        Assert ($branch.VisibilityState -ceq 'Mixed' -and $copy.VisibilityState -ceq 'Hidden') 'Scene context on unselected copy hid the selected original too.'
        Clear-ConstructionSelection $tree
        Assert ($geometry.Content.Children.Count -eq 1) 'The original did not remain visible after hiding its copy.'
        Assert (Select-AllConstructions $editor $scene) 'Scene select all with hidden copy failed.'
        $sceneVisibility = $editor.GetType().GetMethod('ChangeSceneSelectedVisibility', $flags)
        [void]$sceneVisibility.Invoke($editor, @($true))
        Assert ($copy.VisibilityState -ceq 'Hidden') 'Scene show selected unexpectedly restored an unselected hidden descendant.'
        Clear-ConstructionSelection $tree
        [void]$sceneVisibility.Invoke($editor, @($true))
        Assert ($branch.VisibilityState -ceq 'Visible' -and $geometry.Content.Children.Count -eq 2) 'Scene show all without selection did not restore the copy.'


        $guides = $scene.GetType().GetField('_portGuides', $flags).GetValue($scene)
        $guide = $guides['Control']
        $origin = $guide.GetType().GetField('_origin', $flags).GetValue($guide)
        Assert ($null -ne $origin) 'The placed marker has no projection.'
        $hit = $scene.GetType().GetMethod('HitSceneGuide', $flags)
        $hover = $scene.GetType().GetMethod('UpdateVisibilityHover', $flags)
        [void]$hover.Invoke($scene, @($origin.PSObject.BaseObject, $false))
        Assert ($scene.FindName('Viewport').ToolTip -ceq 'Control' -and $hit.Invoke($scene, @($origin.PSObject.BaseObject)).Item2 -ceq 'Control') 'Hovering the visible marker did not expose its name.'
        Toggle-ConstructionVisibility $editor $port
        Assert ($port.VisibilityState -ceq 'Hidden' -and $guides.Count -eq 0 -and $null -eq $hit.Invoke($scene, @($origin.PSObject.BaseObject)).Item2) 'A hidden port remained in the marker hit test.'
        [void]$hover.Invoke($scene, @($origin.PSObject.BaseObject, $false))
        Assert ($null -eq $scene.FindName('Viewport').ToolTip) 'Hidden marker still exposes its name.'
        Toggle-ConstructionVisibility $editor $port
        Assert ($port.VisibilityState -ceq 'Visible' -and $guides.ContainsKey('Control')) 'Showing a port did not restore its marker.'

        $portField = ($port.Inputs | Where-Object Caption -ceq 'Назначение параметров').Inputs | Select-Object -First 1
        Assert ($null -ne $portField) 'Expected a port parameter row for the selection regression.'
        Select-ConstructionRow $tree $branch ([Windows.Input.ModifierKeys]::None)
        Select-ConstructionRow $tree $portField ([Windows.Input.ModifierKeys]::Control)
        $sceneFlag = $scene.GetType().GetProperty('AdditiveSelection', $flags).GetSetMethod($true)
        [void]$sceneFlag.Invoke($scene, @($true))
        try { [void]$editor.GetType().GetMethod('SelectScenePort', $flags).Invoke($editor, @('Control')) }
        finally { [void]$sceneFlag.Invoke($scene, @($false)) }
        Assert ($branch.IsSelectedInSet -and -not $portField.IsSelectedInSet -and -not $port.IsSelectedInSet) 'Scene Ctrl-pick failed to deselect a port child row.'
        Clear-ConstructionSelection $tree

        Select-ConstructionRow $tree $branch ([Windows.Input.ModifierKeys]::None)
        Select-ConstructionRow $tree $port ([Windows.Input.ModifierKeys]::Control)
        Toggle-ConstructionVisibility $editor $port
        Assert ($branch.VisibilityState -ceq 'Hidden' -and $port.VisibilityState -ceq 'Hidden' -and
            $geometry.Content.Children.Count -eq 0 -and $guides.Count -eq 0) 'Eye on a selected port did not hide all selected objects.'
        Toggle-ConstructionVisibility $editor $branch
        Assert ($branch.VisibilityState -ceq 'Visible' -and $port.VisibilityState -ceq 'Visible' -and
            $geometry.Content.Children.Count -eq 2 -and $guides.Count -eq 1) 'Eye on selected branch did not show all selected objects.'
        Clear-ConstructionSelection $tree
        Toggle-ConstructionVisibility $editor $port

        Assert (Select-AllConstructions $editor $scene) 'Scene Ctrl+A not handled.'
        Assert (-not $port.IsSelectedInSet -and $branch.IsSelectedInSet -and $copy.IsSelectedInSet) 'Scene Ctrl+A included hidden port or missed visible bodies.'
        Clear-ConstructionSelection $tree
        Toggle-ConstructionVisibility $editor $port
        Select-ConstructionRow $tree $branch ([Windows.Input.ModifierKeys]::None)
        Select-ConstructionRow $tree $port ([Windows.Input.ModifierKeys]::Control)
        $change = $editor.GetType().GetMethod('ChangeSelectedVisibility', $flags)
        [void]$change.Invoke($editor, @($false))
        Assert ($branch.VisibilityState -ceq 'Hidden' -and $port.VisibilityState -ceq 'Hidden' -and
            $geometry.Content.Children.Count -eq 0 -and $guides.Count -eq 0) 'Hide selected did not handle mixed body/port selection.'
        Select-ConstructionRow $tree $declaration ([Windows.Input.ModifierKeys]::None)
        [void]$change.Invoke($editor, @($true))
        Assert ($geometry.Content.Children.Count -eq 0 -and $guides.Count -eq 0) 'Show selected on a nonvisual row restored unrelated hidden objects.'
        $emptyContext = $editor.GetType().GetMethod('ChangeContextVisibility', $flags)
        [void]$emptyContext.Invoke($editor, @($null,$null,$true))
        Assert ($geometry.Content.Children.Count -eq 0 -and $guides.Count -eq 0) 'Empty scene menu showed all while a nonvisual row was selected.'

        Clear-ConstructionSelection $tree
        [void]$change.Invoke($editor, @($true))
        Assert ($geometry.Content.Children.Count -eq 2 -and $guides.Count -eq 1) 'Show with no selection did not restore hidden objects.'

        # Build the same menu used by the right-click handler and verify its scoped style and commands.
        $createMenu = $scene.GetType().GetMethod('CreateVisibilityMenu', $flags)
        $menu = $createMenu.Invoke($scene, @($null, 'Control'))
        Assert ($menu.Style -eq $scene.FindResource('LceContextMenu') -and $menu.Items.Count -eq 2 -and
            -not $menu.Items[0].IsEnabled -and $menu.Items[1].IsEnabled -and
            $menu.Items[0].InputGestureText -ceq 'Ctrl+Shift+H' -and $menu.Items[1].InputGestureText -ceq 'Ctrl+H' -and
            $menu.Items[0].Icon.Source -eq $scene.FindResource('VisibleObjectIcon') -and
            $menu.Items[1].Icon.Source -eq $scene.FindResource('HiddenObjectIcon') -and
            $menu.Items[0].Style -eq $scene.FindResource('LceContextCommand')) 'Visibility menu lost its style, shortcuts, icons or enabled state.'
        $menu.Items[1].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.MenuItem]::ClickEvent))
        Assert ($port.VisibilityState -ceq 'Hidden' -and $geometry.Content.Children.Count -eq 2) 'Styled menu hide affected an unrelated body.'
        $menu = $createMenu.Invoke($scene, @($null, 'Control'))
        Assert ($menu.Items[0].IsEnabled -and -not $menu.Items[1].IsEnabled) 'Styled menu did not reflect the hidden state.'
        $menu.Items[0].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.MenuItem]::ClickEvent))
        Assert ($port.VisibilityState -ceq 'Visible' -and $guides.Count -eq 1) 'Styled menu show failed to restore the picked port.'

        # Context commands also scope to the picked visual without requiring a selection.
        $context = $editor.GetType().GetMethod('ChangeContextVisibility', $flags)
        [void]$context.Invoke($editor, @($null, 'Control', $false))
        Assert ($port.VisibilityState -ceq 'Hidden' -and $geometry.Content.Children.Count -eq 2) 'Context hide affected an unrelated body.'
        [void]$context.Invoke($editor, @($null, 'Control', $true))
        Assert ($port.VisibilityState -ceq 'Visible' -and $guides.Count -eq 1) 'Context show did not restore the picked port.'
        # Mouse-down on an eye must not let TreeViewItem move keyboard focus to itself and auto-save the draft.
        Select-ConstructionRow $tree $branch ([Windows.Input.ModifierKeys]::None)
        $card = $editor.FindName('ModelingDraft')
        $field = Get-ModelingField $editor $card 1
        [void]$editor.Activate()
        [void][Windows.Input.Keyboard]::Focus($field)
        Assert $field.IsKeyboardFocused 'Could not focus the draft field for the eye gesture regression.'
        Set-ModelingInput $field '160'
        Assert ([IO.File]::ReadAllText($lua) -ceq $source) 'The draft was committed before the eye gesture.'
        $editor.UpdateLayout()
        $branchItem = $tree.ItemContainerGenerator.ContainerFromItem($branch)
        $eye = Find-ConstructionEye $branchItem
        $press = [Windows.Input.MouseButtonEventArgs]::new([Windows.Input.Mouse]::PrimaryDevice, [Environment]::TickCount, [Windows.Input.MouseButton]::Left)
        $press.RoutedEvent = [Windows.Input.Mouse]::PreviewMouseDownEvent
        $eye.RaiseEvent($press)
        # Emulate TreeViewItem's handled-events-too MouseDown focus attempt during the same input turn.
        [void][Windows.Input.Keyboard]::Focus($branchItem)
        Click-ModelingButton $eye
        Assert ($field.IsKeyboardFocused -and $field.Text -ceq '160' -and $branch.VisibilityState -ceq 'Hidden' -and
            [IO.File]::ReadAllText($lua) -ceq $source -and -not $editor.FindName('UndoModelingButton').IsEnabled) 'Eye stole focus or committed a pending Lua edit.'
        Invoke-ModelingKey $field Escape
        Clear-ConstructionSelection $tree
        Toggle-ConstructionVisibility $editor $branch
        # Actual menu popup lifetime: Helix focuses its camera controller on right-down before the menu opens.
        $showMenu = $scene.GetType().GetMethod('ShowVisibilityMenu', $flags)
        $viewport = $scene.FindName('Viewport')
        Select-ConstructionRow $tree $branch ([Windows.Input.ModifierKeys]::None)
        $field = Get-ModelingField $editor $card 1
        [void][Windows.Input.Keyboard]::Focus($field)
        Assert $field.IsKeyboardFocused 'Could not focus primitive field before right-click.'
        Set-ModelingInput $field '170'
        Invoke-VisibilityMenuDraftCheck $editor $scene $viewport $showMenu $field $branch.Node.Id $null $lua $source
        Invoke-ModelingKey $field Escape
        Clear-ConstructionSelection $tree
        Select-ConstructionRow $tree $port ([Windows.Input.ModifierKeys]::None)
        $field = Get-ModelingField $editor $card 2
        [void][Windows.Input.Keyboard]::Focus($field)
        Assert $field.IsKeyboardFocused 'Could not focus port field before right-click.'
        Set-ModelingInput $field '60'
        Invoke-VisibilityMenuDraftCheck $editor $scene $viewport $showMenu $field $null 'Control' $lua $source
        Invoke-ModelingKey $field Escape
        Clear-ConstructionSelection $tree
        [void]$sceneVisibility.Invoke($editor, @($true))
        Assert ([IO.File]::ReadAllText($json) -ceq $parameters -and [IO.File]::ReadAllText($lua) -ceq $source -and
            -not $editor.FindName('UndoModelingButton').IsEnabled -and -not $editor.FindName('RedoModelingButton').IsEnabled) 'Visibility changed sources or template history.'
        Toggle-ConstructionVisibility $editor $branch
        Open-TestStyleTemplate $editor $folder
        Assert ($geometry.Content.Children.Count -eq 2 -and $guides.Count -eq 1) 'Reopening leaked presentation-only hidden state.'
        # Both Ctrl+A scopes use the same Delete route; selected ports retain their
        # JSON definitions, unselected parameter declarations survive scene deletion.
        $undo = $editor.FindName('UndoModelingButton')
        $redo = $editor.FindName('RedoModelingButton')
        foreach ($surface in @($scene, $tree)) {
            Assert (Select-AllConstructions $editor $surface) 'Ctrl+A did not select the deletion scope.'
            Invoke-ModelingKey $surface Delete
            $removed = [IO.File]::ReadAllText($lua)
            Assert ($geometry.Content.Children.Count -eq 0 -and $guides.Count -eq 0 -and
                $removed -cnotmatch 'CreateBlock|Clone\(|Shift\(|SetPlacement|AddSolid' -and
                [IO.File]::ReadAllText($json) -ceq $parameters -and $undo.IsEnabled) 'Bulk Del did not remove the selected bodies and port placement atomically.'
            if ($surface -eq $scene) {
                Assert ($removed.Contains('local width =')) 'Scene deletion removed an unselected parameter declaration.'
            } else {
                Assert (-not $removed.Contains('local width =')) 'Tree deletion did not remove the selected declaration.'
            }
            Click-ModelingButton $undo
            Assert ([IO.File]::ReadAllText($lua) -ceq $source -and -not $undo.IsEnabled -and
                $geometry.Content.Children.Count -eq 2 -and $guides.Count -eq 1) 'Bulk deletion was not restored by one Undo.'
            Click-ModelingButton $redo
            Assert ([IO.File]::ReadAllText($lua) -ceq $removed -and $geometry.Content.Children.Count -eq 0) 'Bulk deletion did not redo in one step.'
            Click-ModelingButton $undo
        }
    } finally {
        [IO.Directory]::Delete($folder, $true)
    }
}

function Invoke-VisibilityMenuDraftCheck($editor,$scene,$viewport,$showMenu,$field,$body,$port,$lua,$source) {
    $pending = $field.Text
    $press = [Windows.Input.MouseButtonEventArgs]::new([Windows.Input.Mouse]::PrimaryDevice, [Environment]::TickCount, [Windows.Input.MouseButton]::Right)
    $press.RoutedEvent = [Windows.Input.Mouse]::PreviewMouseDownEvent
    $viewport.RaiseEvent($press)
    # Helix takes focus on right-down; the same popup then receives the visibility command.
    [void][Windows.Input.Keyboard]::Focus($viewport)
    $menu = $showMenu.Invoke($scene, @($body,$port))
    try {
        Assert ($menu.IsOpen -and $menu.Items[1].IsEnabled) 'Visibility popup did not open with a valid target.'
        $menu.Items[1].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.MenuItem]::ClickEvent))
        Assert ([IO.File]::ReadAllText($lua) -ceq $source -and -not $editor.FindName('UndoModelingButton').IsEnabled) 'Right-click visibility committed pending input.'
    } finally { $menu.IsOpen = $false }
    [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
    Assert ($field.IsKeyboardFocused -and $field.Text -ceq $pending -and [IO.File]::ReadAllText($lua) -ceq $source) 'Closing the visibility popup lost the pending field or its focus.'
}
