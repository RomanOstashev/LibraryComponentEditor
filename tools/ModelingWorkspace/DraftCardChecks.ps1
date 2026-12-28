function Test-ModelingWorkspace($editor, [string]$json, [string]$lua) {
    $palette = $editor.FindName('ModelingTools')
    $card = $editor.FindName('ModelingDraft')
    $scene = $editor.FindName('Scene')
    $visual = $scene.FindName('DraftGeometry')
    $edges = $scene.FindName('DraftEdges')
    $button = $palette.FindName('CreateBlockButton')
    $fit = $scene.FindName('FitModelButton')
    $inspector = $editor.FindName('InspectorTabs')
    $sources = $editor.FindName('SourcesPane')
    $luaBuffer = $sources.FindName('LuaSource').FindName('Code')
    $initialText = $luaBuffer.Text
    $initialJson = (Get-FileHash -LiteralPath $json).Hash
    $initialLua = (Get-FileHash -LiteralPath $lua).Hash
    $treePane = $editor.FindName('ConstructionPane')
    $splitter = $editor.FindName('ModelingDraftSplitter')
    $fullTreeHeight = $treePane.ActualHeight
    $constructions = $editor.FindName('Constructions')
    Assert ($palette.IsVisible -and $button.IsVisible -and $button.IsEnabled -and -not $card.IsVisible -and
        -not $visual.Content) 'The block tool is not available in the 3D view of the open template.'
    Assert ($button.ToolTip -ceq 'Параллелепипед' -and [Windows.Automation.AutomationProperties]::GetName($button) -ceq 'Параллелепипед') 'The block tool has the wrong label.'
    Assert-ActionIcon $button 'BlockActionIcon' 22
    Assert-ActionIcon $fit 'FitActionIcon' 22
    Assert ($fit.Parent.HorizontalAlignment -eq 'Left' -and $fit.Parent.VerticalAlignment -eq 'Bottom' -and
        $null -eq $palette.FindName('FitModelButton')) 'Fit is not in the camera controls.'
    Assert (-not $fit.IsEnabled) 'Fit is enabled without visible geometry.'
    $tools = $palette.FindName('Tools')
    $actions = $palette.FindName('Actions')
    $toolRows = $palette.FindName('ToolRows')
    $secondary = $palette.FindName('SecondaryTools')
    $ports = $palette.FindName('PortTools')
    Assert ($palette.Content.Children[0].Child -eq $toolRows -and $palette.Content.Children[1].Child -eq $actions -and
        $toolRows.Children.Count -eq 3 -and $toolRows.Children[0] -eq $tools -and $toolRows.Children[1] -eq $secondary -and
        $toolRows.Children[2] -eq $ports -and $secondary.Children.Count -eq 1 -and $secondary.Children[0] -eq $palette.FindName('CreatePrismButton') -and
        $ports.Children.Count -eq 2 -and $ports.Children[0] -eq $palette.FindName('PlacePortButton') -and
        $ports.Children[1] -eq $palette.FindName('CreatePlacementButton') -and
        ($actions.Children.Name -join '|') -ceq 'ShiftButton|RotateButton|CloneButton|ScaleButton|TransformButton|TangentEdgesButton|SubtractButton|UniteButton|IntersectButton|BodyBoundsButton|ReversePortAxisButton' -and
        $tools.Children.Count -eq 5 -and $tools.Children[0] -eq $button -and
        $tools.Children[1] -eq $palette.FindName('CreateCylinderButton') -and
        $tools.Children[2] -eq $palette.FindName('CreateSphereButton') -and
        $tools.Children[3] -eq $palette.FindName('CreateConeButton') -and
        $tools.Children[4] -eq $palette.FindName('CreatePyramidButton') -and
        $tools.Columns -eq 5 -and $actions.Columns -eq 5) 'The prism must start the second row and the port the third row, not the action group.'

    Assert ($palette.FindName('ActionsFrame').Visibility -eq 'Collapsed' -and
        @($actions.Children | Where-Object Visibility -ne 'Collapsed').Count -eq 0) 'Actions are visible without an applicable selection.'

    $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    $editor.UpdateLayout()
    $bounds = $visual.Content.Bounds
    Assert ($card.IsVisible -and $inspector.IsVisible -and $splitter.IsVisible -and $fit.IsEnabled -and
        $bounds.X -eq -50 -and $bounds.SizeX -eq 100 -and $bounds.Y -eq -50 -and $bounds.SizeY -eq 100 -and
        $bounds.Z -eq 0 -and $bounds.SizeZ -eq 100) 'The default 100 × 100 × 100 block is not centered on its lower face.'
    $solidColor = [Windows.Media.ColorConverter]::ConvertFromString('#F5F5F5')
    $draftEdgeColor = [Windows.Media.ColorConverter]::ConvertFromString('#FF36FF')
    Assert ($edges.Points.Count -eq 24 -and $edges.Color -eq $draftEdgeColor -and
        $visual.Content.Material -is [Windows.Media.Media3D.DiffuseMaterial] -and
        $visual.Content.Material.Brush.Color -eq $solidColor -and $visual.Content.Material.Brush.Opacity -eq 0.5) 'The draft has incorrect edges or material.'
    $origin = [Windows.Point]::new(0, 0)
    $treeStart = $treePane.TranslatePoint($origin, $editor)
    $cardStart = $card.TranslatePoint($origin, $editor)
    Assert ([Math]::Abs($treeStart.X - $cardStart.X) -le 1 -and $cardStart.Y -ge $treeStart.Y + $treePane.ActualHeight -and
        $splitter.Cursor -eq [Windows.Input.Cursors]::SizeNS) 'The resizable draft card is not below the tree.'
    Assert-PaneResize $editor 'ModelingDraftSplitter' 'ModelingDraft' 'ActualHeight' 0 -12
    $resizedHeight = $card.ActualHeight

    $pick = $card.FindName('PickPointButton')
    $tab = $card.Items[0]
    Assert-ActionIcon $pick 'ConstructionPlacementIcon' 24
    Assert ($tab.Header -ceq 'Параметры тела') 'The draft tab has the wrong label.'
    $tabRight = $tab.TranslatePoint([Windows.Point]::new($tab.ActualWidth, 0), $card).X
    $pickRight = $pick.TranslatePoint([Windows.Point]::new($pick.ActualWidth, 0), $card).X
    $tabBar = $card.Template.FindName('TabStripBackground', $card)
    Assert ($pick.IsVisible -and -not $card.FindName('CancelButton').IsVisible -and -not $card.FindName('ApplyButton').IsVisible -and
        $pick.TranslatePoint($origin, $card).X -ge $tabRight - 1 -and $pickRight -le $card.ActualWidth + 1 -and
        $pick.TranslatePoint($origin, $card).Y -lt $tabBar.ActualHeight) 'The body tab should only show coordinate placement on the right.'

    $fields = $card.FindName('Fields')
    Assert ($fields -is [Windows.Controls.DataGrid] -and $fields.Columns.Count -eq 2 -and $fields.Items.Count -eq 3 -and $card.Items.Count -eq 1 -and
        $fields.Columns[0].Header -ceq 'Параметр' -and $fields.Columns[1].Header -ceq 'Значение' -and
        $fields.GridLinesVisibility -eq [Windows.Controls.DataGridGridLinesVisibility]::Horizontal -and
        $fields.MinRowHeight -eq 24 -and $fields.CanUserResizeColumns) 'The body parameters do not use the shared entry table.'
    $tableStart = $fields.TranslatePoint($origin, $tab.Content)
    Assert ($tableStart -eq $origin -and [Math]::Abs($fields.ActualWidth - $tab.Content.ActualWidth) -le 1 -and
        [Math]::Abs($fields.ActualHeight - $tab.Content.ActualHeight) -le 1) 'The table does not fill the tab content.'
    $labelCell = $fields.Columns[0].GetCellContent($fields.Items[0]).Parent
    $lastHeader = Find-ModelingVisual $fields {
        param($element)
        $element -is [Windows.Controls.Primitives.DataGridColumnHeader] -and $element.Column -eq $fields.Columns[1]
    }
    Assert ($labelCell.BorderThickness.Right -eq 1 -and $lastHeader.BorderThickness.Right -eq 0 -and
        $fields.BorderThickness.Right -eq 0) 'The body table must have a single vertical divider and use the tab border at the right edge.'
    Test-ModelingColumnResize $editor $fields
    $treeWidth = $treePane.ActualWidth
    Move-PaneSplitter $editor 'ConstructionSplitter' -1000 0
    [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
    $textBox = Get-ModelingField $editor $card 0
    $unit = Get-ModelingField $editor $card 0 'ValueUnit'
    $unitRight = $unit.TranslatePoint([Windows.Point]::new($unit.ActualWidth, 0), $card).X
    $unitLeft = $unit.TranslatePoint($origin, $textBox).X
    $unitGap = $unitLeft - $textBox.ActualWidth
    $dimensions = "card=$($card.ActualWidth), table=$($fields.ActualWidth), input=$($textBox.ActualWidth), unitRight=$unitRight, unitGap=$unitGap"
    Assert ($textBox.TextWrapping -eq [Windows.TextWrapping]::NoWrap -and $unit.Text -ceq 'мм' -and
        $unit.IsVisible -and $unitGap -ge -1 -and $unitGap -le 3 -and $textBox.Padding.Right -eq 0 -and
        $unitRight -ge $card.ActualWidth - 32 -and $unitRight -le $card.ActualWidth + 1) "The narrow card does not leave a compact space for the unit ($dimensions)."
    foreach ($decimal in '0.6', '0,6') {
        $textBox.Text = $decimal
        Assert ($textBox.Text -ceq $decimal -and $visual.Content -and
            [Math]::Abs($visual.Content.Bounds.SizeX - 0.6) -lt 0.00001) "Decimal preview did not accept $decimal."
    }
    $textBox.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.UIElement]::LostFocusEvent))
    Assert ($textBox.Text -ceq '0.6') 'Finishing decimal input did not normalize the separator to a dot.'
    Move-PaneSplitter $editor 'ConstructionSplitter' ($treeWidth - $treePane.ActualWidth) 0
    $textBox.Text = '1000'
    Assert ($visual.Content.Bounds.SizeX -eq 1000 -and $visual.Content.Bounds.X -eq -500 -and
        $edges.Points[0].X -eq -500 -and $edges.Points[1].X -eq 500) 'The mesh or its edges did not follow the draft width.'
    foreach ($invalid in '0', '-1', 'ошибка', '1e500', '1,2.3', '1,2,3') {
        $textBox.Text = $invalid
        Assert (-not $visual.Content -and $edges.Points.Count -eq 0 -and
            $card.FindName('DraftError').IsVisible) "Invalid input displayed a stale preview: $invalid."
    }
    $textBox.Text = '450'
    Assert ($visual.Content.Bounds.SizeX -eq 450 -and -not $card.FindName('DraftError').IsVisible) 'The draft did not recover from invalid input.'

    Test-SceneCamera $scene.FindName('Viewport')
    $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    Assert (-not $card.IsVisible -and $inspector.IsVisible -and -not $visual.Content -and -not $fit.IsEnabled -and
        $edges.Points.Count -eq 0) 'The preview remained in the scene after closing the card.'
    $editor.UpdateLayout()
    Assert (-not $splitter.IsVisible -and [Math]::Abs($fullTreeHeight - $treePane.ActualHeight) -le 1) 'The closed card still takes tree space.'
    Click-ModelingButton $button
    $editor.UpdateLayout()
    Assert ([Math]::Abs($card.ActualHeight - $resizedHeight) -le 1) 'Reopening the card lost its resized height.'
    Click-ModelingButton $button
    Assert ($luaBuffer.Text -ceq $initialText -and $constructions.Items.Count -eq 0 -and
        (Get-FileHash -LiteralPath $json).Hash -eq $initialJson -and
        (Get-FileHash -LiteralPath $lua).Hash -eq $initialLua) 'Editing the draft changed the template.'
}

function Test-ModelingColumnResize($editor, $table, [int]$columnIndex = 0) {
    $column = $table.Columns[$columnIndex]
    $table.ScrollIntoView($table.Items[0], $column)
    $editor.UpdateLayout()
    $header = Find-ModelingVisual $table {
        param($element)
        $element -is [Windows.Controls.Primitives.DataGridColumnHeader] -and $element.Column -eq $column
    }
    Assert ($null -ne $header) "Column $columnIndex has no header."
    $grip = $header.Template.FindName('PART_RightHeaderGripper', $header)
    Assert ($grip.IsVisible -and $grip.Cursor -eq [Windows.Input.Cursors]::SizeWE) 'The shared column resize handle is missing.'
    $widths = @($table.Columns | ForEach-Object Width)
    $before = $column.ActualWidth
    $grip.RaiseEvent([Windows.Controls.Primitives.DragStartedEventArgs]::new(0, 0))
    $grip.RaiseEvent([Windows.Controls.Primitives.DragDeltaEventArgs]::new(12, 0))
    $grip.RaiseEvent([Windows.Controls.Primitives.DragCompletedEventArgs]::new(12, 0, $false))
    $editor.UpdateLayout()
    Assert ($column.ActualWidth -gt $before) "Dragging the separator for column $columnIndex did not move it."
    for ($i = 0; $i -lt $widths.Count; $i++) {
        $table.Columns[$i].Width = $widths[$i]
    }
    [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
}
