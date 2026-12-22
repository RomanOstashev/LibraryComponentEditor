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
Style.GetPort("Control"):SetPlacement(Placement3D(Point3D(50,0,50),Vector3D(1,0,0),Vector3D(0,1,0)))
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

        $toggle = $editor.GetType().GetMethod('ToggleVisibility', $flags)
        $branchItem = $tree.ItemContainerGenerator.ContainerFromItem($branch)
        $eye = Find-ModelingVisual $branchItem { param($element) $element -is [Windows.Controls.Button] -and $element.Name -eq 'VisibilityButton' }
        Assert ($eye.IsVisible -and $eye.ToolTip -ceq 'Скрыть') 'The branch has no visible eye.'
        $branchItem.SetCurrentValue([Windows.Controls.TreeViewItem]::IsExpandedProperty, $true)
        $editor.UpdateLayout()
        $copyItem = $branchItem.ItemContainerGenerator.ContainerFromItem($copy)
        $copyEye = Find-ModelingVisual $copyItem { param($element) $element -is [Windows.Controls.Button] -and $element.Name -eq 'VisibilityButton' }
        $zero = [Windows.Point]::new(0,0)
        Assert ($copyEye.IsVisible -and [Math]::Abs($copyEye.TranslatePoint($zero, $tree).X - $eye.TranslatePoint($zero, $tree).X) -lt 2) 'Eyes are not right-aligned across nested rows.'
        [void]$toggle.Invoke($editor, @($copy.PSObject.BaseObject))
        $editor.UpdateLayout()
        Assert ($geometry.Content.Children.Count -eq 1 -and $copy.VisibilityState -ceq 'Hidden' -and
            $branch.VisibilityState -ceq 'Mixed' -and $eye.ToolTip -match 'Частично') 'Hiding a child did not update the parent and scene.'
        Click-ModelingButton $eye
        Assert ($branch.VisibilityState -ceq 'Visible' -and $geometry.Content.Children.Count -eq 2) 'Clicking a mixed eye did not show all children.'
        Click-ModelingButton $eye
        Assert ($branch.VisibilityState -ceq 'Hidden' -and $copy.VisibilityState -ceq 'Hidden' -and
            $geometry.Content.Children.Count -eq 0) 'Hiding the parent did not hide both result bodies.'
        $modelIds = $scene.GetType().GetField('_bodyIds', $flags).GetValue($scene)
        Assert ($modelIds.Count -eq 0) 'Hidden bodies are still registered for hit testing.'
        Click-ModelingButton $eye
        Assert ($geometry.Content.Children.Count -eq 2) 'Showing the branch did not restore both result bodies.'

        $guides = $scene.GetType().GetField('_portGuides', $flags).GetValue($scene)
        $guide = $guides['Control']
        $origin = $guide.GetType().GetField('_origin', $flags).GetValue($guide)
        Assert ($null -ne $origin) 'The placed marker has no projection.'
        $hit = $scene.GetType().GetMethod('HitPortMarker', $flags)
        $hover = $scene.GetType().GetMethod('UpdateVisibilityHover', $flags)
        [void]$hover.Invoke($scene, @($origin.PSObject.BaseObject, $false))
        Assert ($scene.FindName('Viewport').ToolTip -ceq 'Control' -and $hit.Invoke($scene, @($origin.PSObject.BaseObject)) -ceq 'Control') 'Hovering the visible marker did not expose its name.'
        [void]$toggle.Invoke($editor, @($port.PSObject.BaseObject))
        Assert ($port.VisibilityState -ceq 'Hidden' -and $guides.Count -eq 0 -and $null -eq $hit.Invoke($scene, @($origin.PSObject.BaseObject))) 'A hidden port remained in the marker hit test.'
        [void]$hover.Invoke($scene, @($origin.PSObject.BaseObject, $false))
        Assert ($null -eq $scene.FindName('Viewport').ToolTip) 'Hidden marker still exposes its name.'
        [void]$toggle.Invoke($editor, @($port.PSObject.BaseObject))
        Assert ($port.VisibilityState -ceq 'Visible' -and $guides.ContainsKey('Control')) 'Showing a port did not restore its marker.'

        $choose = $tree.GetType().GetMethod('ChooseRows', $flags)
        [void]$choose.Invoke($tree, @($branch.PSObject.BaseObject, [Windows.Input.ModifierKeys]::None))
        [void]$choose.Invoke($tree, @($port.PSObject.BaseObject, [Windows.Input.ModifierKeys]::Control))
        [void]$toggle.Invoke($editor, @($port.PSObject.BaseObject))
        Assert ($branch.VisibilityState -ceq 'Hidden' -and $port.VisibilityState -ceq 'Hidden' -and
            $geometry.Content.Children.Count -eq 0 -and $guides.Count -eq 0) 'Eye on a selected port did not hide all selected objects.'
        [void]$toggle.Invoke($editor, @($branch.PSObject.BaseObject))
        Assert ($branch.VisibilityState -ceq 'Visible' -and $port.VisibilityState -ceq 'Visible' -and
            $geometry.Content.Children.Count -eq 2 -and $guides.Count -eq 1) 'Eye on selected branch did not show all selected objects.'
        Clear-ConstructionSelection $tree
        [void]$toggle.Invoke($editor, @($port.PSObject.BaseObject))
        $selectAll = $editor.GetType().GetMethod('TrySelectAllConstructions', $flags)
        Assert ($selectAll.Invoke($editor, @($scene))) 'Scene Ctrl+A not handled.'
        Assert (-not $port.IsSelectedInSet -and $branch.IsSelectedInSet -and $copy.IsSelectedInSet) 'Scene Ctrl+A included hidden port or missed visible bodies.'
        Clear-ConstructionSelection $tree
        [void]$toggle.Invoke($editor, @($port.PSObject.BaseObject))
        [void]$choose.Invoke($tree, @($branch.PSObject.BaseObject, [Windows.Input.ModifierKeys]::None))
        [void]$choose.Invoke($tree, @($port.PSObject.BaseObject, [Windows.Input.ModifierKeys]::Control))
        $change = $editor.GetType().GetMethod('ChangeSelectedVisibility', $flags)
        [void]$change.Invoke($editor, @($false))
        Assert ($branch.VisibilityState -ceq 'Hidden' -and $port.VisibilityState -ceq 'Hidden' -and
            $geometry.Content.Children.Count -eq 0 -and $guides.Count -eq 0) 'Hide selected did not handle mixed body/port selection.'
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
        Assert ([IO.File]::ReadAllText($json) -ceq $parameters -and [IO.File]::ReadAllText($lua) -ceq $source -and
            -not $editor.FindName('UndoModelingButton').IsEnabled -and -not $editor.FindName('RedoModelingButton').IsEnabled) 'Visibility changed sources or template history.'
        [void]$toggle.Invoke($editor, @($branch.PSObject.BaseObject))
        Open-TestStyleTemplate $editor $folder
        Assert ($geometry.Content.Children.Count -eq 2 -and $guides.Count -eq 1) 'Reopening leaked presentation-only hidden state.'
    } finally {
        [IO.Directory]::Delete($folder, $true)
    }
}
