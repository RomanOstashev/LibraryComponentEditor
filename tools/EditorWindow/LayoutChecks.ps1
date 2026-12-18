function Move-PaneSplitter($editor, $splitterName, [double]$dx, [double]$dy) {
    $splitter = $editor.FindName($splitterName)
    $splitter.RaiseEvent([Windows.Controls.Primitives.DragStartedEventArgs]::new(0, 0))
    $splitter.RaiseEvent([Windows.Controls.Primitives.DragDeltaEventArgs]::new($dx, $dy))
    $splitter.RaiseEvent([Windows.Controls.Primitives.DragCompletedEventArgs]::new($dx, $dy, $false))
    $editor.UpdateLayout()
}

function Assert-PaneResize($editor, $splitterName, $paneName, $dimension, [double]$dx, [double]$dy) {
    $pane = $editor.FindName($paneName)
    $before = $pane.$dimension
    Move-PaneSplitter $editor $splitterName $dx $dy
    Assert ($pane.$dimension -gt $before) "$splitterName did not increase the size of $paneName."
}

function Assert-PaneTabs($editor) {
    $construction = $editor.FindName('ConstructionTabs')
    $work = $editor.FindName('WorkTabs')
    $inspector = $editor.FindName('InspectorTabs')
    $sources = $editor.FindName('SourcesPane')
    foreach ($paneTabs in $construction, $work, $inspector, $sources) {
        $strip = $paneTabs.Template.FindName('TabStripBackground', $paneTabs)
        Assert ($strip -and $strip.Background.Color -eq $editor.Background.Color) 'The unused tab strip does not match the window background.'
        $outerSurface = [Windows.Media.VisualTreeHelper]::GetChild($paneTabs, 0)
        Assert ($outerSurface -isnot [Windows.Controls.Border] -and
            $strip.BorderThickness.Top -eq 0 -and $strip.BorderThickness.Right -eq 0) 'The unused tab strip is outlined.'
        $contentBorder = $paneTabs.Template.FindName('PaneContentBorder', $paneTabs)
        Assert ($contentBorder.BorderThickness.Left -eq 1 -and $contentBorder.BorderThickness.Right -eq 1 -and
            $contentBorder.BorderThickness.Bottom -eq 1) 'The pane content lost its border.'
    }

    $treeSplitter = $editor.FindName('ConstructionSplitter')
    $inspectorSplitter = $editor.FindName('InspectorSplitter')
    $sourcesSplitter = $editor.FindName('SourcesSplitter')
    foreach ($splitter in $treeSplitter, $inspectorSplitter, $sourcesSplitter) {
        Assert ($splitter.Background.Color.A -eq 0 -and -not $splitter.ShowsPreview) 'A splitter paints a highlight or drag preview.'
    }
    Assert ($treeSplitter.Cursor -eq [Windows.Input.Cursors]::SizeWE -and
        $inspectorSplitter.Cursor -eq [Windows.Input.Cursors]::SizeWE -and
        $sourcesSplitter.Cursor -eq [Windows.Input.Cursors]::SizeNS) 'The splitters do not use the standard resize cursors.'
    Assert ($construction.Items.Count -eq 1 -and $construction.Items[0].Header -eq 'Дерево построений' -and
        $work.Items.Count -eq 1 -and $work.Items[0].Header -eq '3D-вид') 'The top panes do not use single tabs.'
    $origin = [Windows.Point]::new(0, 0)
    $top = $inspector.Items[0].TranslatePoint($origin, $editor).Y
    foreach ($tab in $construction.Items[0], $work.Items[0]) {
        Assert ($tab.TranslatePoint($origin, $editor).Y -eq $top -and
            $tab.ActualHeight -eq $inspector.Items[0].ActualHeight) 'The upper tab headers do not line up.'
    }
    $paneTop = $construction.Template.FindName('PaneContentBorder', $construction).TranslatePoint($origin, $editor).Y
    Assert ($top -gt $construction.TranslatePoint($origin, $editor).Y -and
        $construction.Items[0].ActualHeight -eq $sources.Items[0].ActualHeight) 'The top spacing increased tab height instead of leaving space above the tabs.'
    foreach ($pane in $work, $inspector) {
        $paneBorder = $pane.Template.FindName('PaneContentBorder', $pane)
        Assert ($paneBorder.TranslatePoint($origin, $editor).Y -eq $paneTop) 'The upper pane content borders do not line up.'
    }

    foreach ($index in 0..2) {
        $inspector.SelectedIndex = $index
        $editor.UpdateLayout()
        foreach ($tab in ($inspector.Items | Where-Object IsVisible)) {
            $edge = $tab.Template.FindName('TabEdge', $tab)
            Assert ($edge.BorderThickness.Bottom -eq [int](-not $tab.IsSelected)) 'The active tab retained its bottom line.'
        }
    }
    $inspector.SelectedIndex = 0
    Move-PaneSplitter $editor 'InspectorSplitter' 1000 0
    $headers = $inspector.Template.FindName('TabHeaders', $inspector)
    $parametersView = $editor.FindName('ParameterLists')
    $minimumContentWidth = [Math]::Max([Math]::Ceiling($headers.ActualWidth), $parametersView.MinWidth)
    $minimum = $minimumContentWidth + $inspector.BorderThickness.Left + $inspector.BorderThickness.Right
    Assert ([Math]::Abs($inspector.ActualWidth - $minimum) -le 1) 'The inspector minimum does not fit its tabs and action rows.'
    foreach ($tab in ($inspector.Items | Where-Object IsVisible)) {
        Assert ($tab.TranslatePoint($origin, $editor).Y -eq $top) 'The tabs wrapped at the minimum inspector width.'
    }
}

function Test-ParametersTab($editor) {
    $inspector = $editor.FindName('InspectorTabs')
    $metadataBackground = $editor.FindName('MetadataTab').Content.Background
    $inspector.SelectedIndex = 1
    $editor.UpdateLayout()
    $view = $editor.FindName('ParameterLists')
    Assert ($metadataBackground -and $metadataBackground.Color -eq $view.Background.Color -and
        $metadataBackground.Color -eq $editor.Background.Color) 'The inspector tabs do not share the window background.'
    $groupList = $view.FindName('GroupList')
    $parameterList = $view.FindName('ParameterList')
    $groupActions = $view.FindName('GroupActions')
    $parameterActions = $view.FindName('ParameterActionsBar')
    foreach ($toolbar in $groupActions, $parameterActions) {
        $row = $toolbar.Template.FindName('ActionRow', $toolbar)
        $icons = @('AddActionIcon', 'CopyActionIcon', 'EditActionIcon', 'DeleteActionIcon')
        Assert ($row.IsVisible -and $row.Orientation -eq 'Horizontal' -and $row.Children.Count -eq $icons.Length) 'The action row is incomplete.'
        for ($index = 0; $index -lt $icons.Length; $index++) {
            $button = $row.Children[$index]
            Assert ($button.IsVisible -eq ($index -eq 0) -and -not $button.IsEnabled) 'Unexpected state for a parameter action.'
            Assert-ActionIcon $button $icons[$index]
        }
    }

    foreach ($list in $groupList, $parameterList) {
        Assert ($list.IsVisible -and $list.Items.Count -eq 0) 'The parameter lists must start empty.'
    }
    Assert ($groupList.ActualWidth -ge $groupActions.ActualWidth -and
        $parameterList.ActualWidth -ge $parameterActions.ActualWidth) 'The narrow inspector clips its action buttons.'

    $origin = [Windows.Point]::new(0, 0)
    $groupsTop = $groupActions.TranslatePoint($origin, $view)
    $parametersTop = $parameterActions.TranslatePoint($origin, $view)
    Assert ($groupsTop.X -eq $parametersTop.X -and $groupsTop.Y -lt $parametersTop.Y -and
        $groupList.ActualWidth -eq $parameterList.ActualWidth -and $groupList.ActualHeight -lt $parameterList.ActualHeight) 'The parameter lists are not stacked with space for more parameters.'

    $splitter = $view.FindName('ParameterListsSplitter')
    Assert ($splitter.Cursor -eq [Windows.Input.Cursors]::SizeNS) 'The parameter splitter does not indicate vertical resizing.'
    $groupsHeight = $groupList.ActualHeight
    $parametersHeight = $parameterList.ActualHeight
    Move-PaneSplitter $view 'ParameterListsSplitter' 0 1000
    Assert ($groupList.ActualHeight -gt $groupsHeight -and $parameterList.ActualHeight -lt $parametersHeight -and
        $parameterList.ActualHeight -gt 0) 'Dragging down did not expand the groups and keep the parameter list visible.'
    Move-PaneSplitter $view 'ParameterListsSplitter' 0 -1000
    Assert ($parameterList.ActualHeight -gt $parametersHeight -and $groupList.ActualHeight -lt $groupsHeight -and
        $groupList.ActualHeight -gt 0) 'Dragging up did not expand the parameters and keep the group list visible.'
    $inspector.SelectedIndex = 0
}

function Set-NormalEditorSize($editor) {
    $editor.WindowState = 'Normal'
    $editor.Width = $editor.MinWidth
    $editor.Height = $editor.MinHeight
}
