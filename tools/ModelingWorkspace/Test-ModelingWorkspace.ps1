# Loaded by Test-EditorWindow.ps1 against the installed plugin and its WPF window.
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
    $constructions = $editor.FindName('Constructions').FindName('TemplateRoot')
    Assert ($palette.IsVisible -and $button.IsVisible -and $button.IsEnabled -and -not $card.IsVisible -and
        -not $visual.Content) 'The block tool is not available in the 3D view of the open template.'
    Assert ($button.ToolTip -ceq 'Параллелепипед' -and [Windows.Automation.AutomationProperties]::GetName($button) -ceq 'Параллелепипед') 'The block tool has the wrong label.'
    Assert-ActionIcon $button 'BlockActionIcon' 22
    Assert-ActionIcon $fit 'FitActionIcon' 22
    Assert ($fit.Parent.HorizontalAlignment -eq 'Left' -and $fit.Parent.VerticalAlignment -eq 'Bottom' -and
        $null -eq $palette.FindName('FitModelButton')) 'Fit is not in the camera controls.'
    Assert (-not $fit.IsEnabled) 'Fit is enabled without visible geometry.'
    $tools = $palette.FindName('Tools')
    $panel = $tools.ItemsPanel.LoadContent()
    Assert ($palette.Content.Child -eq $tools -and $tools.Items.Count -eq 1 -and $tools.Items[0] -eq $button -and
        $panel -is [Windows.Controls.Primitives.UniformGrid] -and $panel.Columns -eq 5) 'The 3D palette should contain only creation tools in its five-column grid.'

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

    $apply = $card.FindName('ApplyButton')
    $cancel = $card.FindName('CancelButton')
    $tab = $card.Items[0]
    Assert-ActionIcon $apply 'ApplyActionIcon' 24
    Assert-ActionIcon $cancel 'CancelActionIcon' 24
    Assert ($tab.Header -ceq 'Параметры тела') 'The draft tab has the wrong label.'
    $tabRight = $tab.TranslatePoint([Windows.Point]::new($tab.ActualWidth, 0), $card).X
    $cancelLeft = $cancel.TranslatePoint($origin, $card).X
    $applyRight = $apply.TranslatePoint([Windows.Point]::new($apply.ActualWidth, 0), $card).X
    $tabBar = $card.Template.FindName('TabStripBackground', $card)
    Assert ($cancel.IsVisible -and $apply.IsVisible -and $cancelLeft -ge $tabRight - 1 -and
        $applyRight -le $card.ActualWidth + 1 -and
        $apply.TranslatePoint($origin, $card).Y -lt $tabBar.ActualHeight) 'The draft actions are not aligned to the right of the tabs.'

    $fields = $card.FindName('Fields')
    Assert ($fields -is [Windows.Controls.DataGrid] -and $fields.Columns.Count -eq 2 -and $fields.Items.Count -eq 6 -and
        $fields.Columns[0].Header -ceq 'Параметр' -and $fields.Columns[1].Header -ceq 'Значение' -and
        $fields.GridLinesVisibility -eq [Windows.Controls.DataGridGridLinesVisibility]::All -and
        $fields.RowHeight -eq 24 -and $fields.CanUserResizeColumns) 'The body parameters do not use the shared entry table.'
    $tableStart = $fields.TranslatePoint($origin, $tab.Content)
    Assert ($tableStart -eq $origin -and [Math]::Abs($fields.ActualWidth - $tab.Content.ActualWidth) -le 1 -and
        [Math]::Abs($fields.ActualHeight - $tab.Content.ActualHeight) -le 1) 'The table does not fill the tab content.'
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
            [Math]::Abs($visual.Content.Bounds.SizeX - 0.6) -lt 0.00001 -and $apply.IsEnabled) "Decimal preview did not accept $decimal."
    }
    $textBox.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.UIElement]::LostFocusEvent))
    Assert ($textBox.Text -ceq '0.6' -and $apply.IsEnabled) 'Finishing decimal input did not normalize the separator to a dot.'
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

function Click-ModelingButton($button) {
    $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
}

function Invoke-ModelingKey($control, [Windows.Input.Key]$key) {
    $inputSource = [Windows.PresentationSource]::FromVisual($control)
    Assert ($null -ne $inputSource) "The field for $key is no longer in the visible table."
    $event = [Windows.Input.KeyEventArgs]::new([Windows.Input.Keyboard]::PrimaryDevice,
        $inputSource, [Environment]::TickCount, $key)
    $event.RoutedEvent = [Windows.Input.Keyboard]::PreviewKeyDownEvent
    $control.RaiseEvent($event)
    Assert $event.Handled "Modeling did not handle $key."
}

function Get-ModelingField($editor, $card, [int]$index, [string]$name = 'ValueInput') {
    $editor.UpdateLayout()
    $table = $card.FindName('Fields')
    $item = $table.Items[$index]
    $column = $table.Columns[1]
    $table.ScrollIntoView($item, $column)
    $editor.UpdateLayout()
    $field = $column.GetCellContent($item)
    return $field.ContentTemplate.FindName($name, $field)
}

function Find-ModelingVisual($root, [scriptblock]$matches) {
    $pending = [Collections.Generic.Queue[Windows.DependencyObject]]::new()
    $pending.Enqueue($root)
    while ($pending.Count -gt 0) {
        $visual = $pending.Dequeue()
        if (& $matches $visual) {
            return $visual
        }
        for ($i = 0; $i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($visual); $i++) {
            $pending.Enqueue([Windows.Media.VisualTreeHelper]::GetChild($visual, $i))
        }
    }
}

function Test-ModelingColumnResize($editor, $table) {
    $header = Find-ModelingVisual $table {
        param($element)
        $element -is [Windows.Controls.Primitives.DataGridColumnHeader] -and $element.Column -eq $table.Columns[0]
    }
    Assert ($null -ne $header) 'The first table header is missing.'
    $grip = $header.Template.FindName('PART_RightHeaderGripper', $header)
    Assert ($grip.IsVisible -and $grip.Cursor -eq [Windows.Input.Cursors]::SizeWE) 'The shared column resize handle is missing.'
    $label = $table.Columns[0]
    $value = $table.Columns[1]
    $labelWidth = $label.Width
    $valueWidth = $value.Width
    $before = $label.ActualWidth
    $grip.RaiseEvent([Windows.Controls.Primitives.DragStartedEventArgs]::new(0, 0))
    $grip.RaiseEvent([Windows.Controls.Primitives.DragDeltaEventArgs]::new(12, 0))
    $grip.RaiseEvent([Windows.Controls.Primitives.DragCompletedEventArgs]::new(12, 0, $false))
    $editor.UpdateLayout()
    Assert ($label.ActualWidth -gt $before) 'Dragging the column separator did not move it.'
    $label.Width = $labelWidth
    $value.Width = $valueWidth
    [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
}

function Test-ConstructionCommit($editor, [string]$json, [string]$lua) {
    $palette = $editor.FindName('ModelingTools')
    $card = $editor.FindName('ModelingDraft')
    $scene = $editor.FindName('Scene')
    $tree = $editor.FindName('Constructions')
    $root = $tree.FindName('TemplateRoot')
    $viewport = $scene.FindName('AcceptedGeometry')
    $edges = $scene.FindName('AcceptedEdges')
    $selectedEdges = $scene.FindName('SelectedEdges')
    $preview = $scene.FindName('DraftGeometry')
    $draftEdges = $scene.FindName('DraftEdges')
    $solidColor = [Windows.Media.ColorConverter]::ConvertFromString('#F5F5F5')
    $solidEdgeColor = [Windows.Media.ColorConverter]::ConvertFromString('#303030')
    $draftEdgeColor = [Windows.Media.ColorConverter]::ConvertFromString('#FF36FF')
    $blockButton = $palette.FindName('CreateBlockButton')
    $apply = $card.FindName('ApplyButton')
    $cancel = $card.FindName('CancelButton')
    $sources = $editor.FindName('SourcesPane')
    $luaView = $sources.FindName('LuaSource')
    $code = $luaView.FindName('Code')
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $edit = $editor.GetType().GetMethod('EditBlock', $flags)
    $sync = $sources.GetType().GetMethod('SynchronizeLua', $flags)
    $original = $code.Text
    $jsonHash = (Get-FileHash -LiteralPath $json).Hash

    Click-ModelingButton $blockButton
    $first = Get-ModelingField $editor $card 0
    $first.Text = '0'
    Assert (-not $apply.IsEnabled) 'Apply remained active for an invalid width.'
    $first.Text = '910'
    Assert $apply.IsEnabled 'Apply did not recover when the input became valid.'
    Invoke-ModelingKey $first Escape
    Assert (-not $card.IsVisible -and -not $preview.Content -and $root.Items.Count -eq 0 -and
        $code.Text -ceq $original) 'Escape left a construction after canceling creation.'

    Click-ModelingButton $blockButton
    $first = Get-ModelingField $editor $card 0
    $first.Text = '1000'
    (Get-ModelingField $editor $card 1).Text = '300'
    (Get-ModelingField $editor $card 2).Text = '500'
    $baseZ = Get-ModelingField $editor $card 5
    $baseZ.Text = '35,25'
    Invoke-ModelingKey $baseZ Enter
    $created = $code.Text
    Assert ($created -cmatch 'local block_1 = CreateBlock\(1000, 300, 500, Placement3D\(Point3D\(0, 0, 35\.25\)' -and
        $created -match 'detailedGeometry:AddSolid\(block_1\)' -and $created -match 'Style.SetDetailedGeometry\(detailedGeometry\)' -and
        $root.Items.Count -eq 1 -and $tree.SelectedItem.Node.Name -ceq 'block_1' -and -not $card.IsVisible -and -not $preview.Content -and
        $viewport.Content.Children.Count -eq 1 -and $viewport.Content.Bounds.SizeX -eq 1000 -and
        $viewport.Content.Bounds.SizeY -eq 300 -and $viewport.Content.Bounds.SizeZ -eq 500 -and
        $viewport.Content.Bounds.Z -eq 35.25 -and [IO.File]::ReadAllText($lua) -ceq $created) 'Enter did not publish and save the block with a decimal point.'
    $editor.UpdateLayout()
    $item = $root.ItemContainerGenerator.ContainerFromIndex(0)
    $icon = Find-ModelingVisual $item {
        param($element)
        $element -is [Windows.Controls.Image] -and $element.Name -eq 'ToolIcon'
    }
    Assert ($root.Items[0].Caption -ceq 'Параллелепипед' -and $icon.IsVisible -and
        $icon.Source -eq $blockButton.Content.Source -and $icon.Parent.ToolTip -ceq 'block_1') 'The block row does not show the modeling icon and caption.'
    $id = $root.Items[0].Node.Id

    [void]$edit.Invoke($editor, @($id))
    Assert ($viewport.Content.Children.Count -eq 0 -and $edges.Points.Count -eq 0 -and $selectedEdges.Points.Count -eq 0 -and
        $preview.Content.Bounds.SizeX -eq 1000 -and $preview.Content.Material.Brush.Opacity -eq 0.5 -and
        $draftEdges.Color -eq $draftEdgeColor -and $draftEdges.Points.Count -eq 24) 'Editing shows the accepted body together with its draft.'
    (Get-ModelingField $editor $card 0).Text = '760'
    Click-ModelingButton $cancel
    Assert ($root.Items[0].Node.Id -eq $id -and $tree.SelectedItem.Node.Id -eq $id -and
        $viewport.Content.Bounds.SizeX -eq 1000 -and $code.Text -ceq $created -and [IO.File]::ReadAllText($lua) -ceq $created -and
        $edges.Points.Count -eq 0 -and $selectedEdges.Points.Count -eq 24 -and
        -not $preview.Content -and $draftEdges.Points.Count -eq 0 -and -not $card.IsVisible) 'Cancel did not restore the accepted size, edges and selection.'

    [void]$edit.Invoke($editor, @($id))
    (Get-ModelingField $editor $card 0).Text = '870'
    $newer = "-- Соседний комментарий`r`n" + $created
    $code.Text = $newer
    Click-ModelingButton $apply
    Assert ($card.IsVisible -and $card.FindName('DraftError').Text -match 'Lua изменился' -and
        $code.Text -ceq $newer -and $preview.Content.Bounds.SizeX -eq 870) 'A Lua conflict closed the card, discarded the draft or overwrote Lua.'
    Invoke-ModelingKey (Get-ModelingField $editor $card 0) Escape
    Assert ($code.Text -ceq $newer -and $viewport.Content.Bounds.SizeX -eq 1000) 'Escape overwrote manual Lua edits.'

    [void]$edit.Invoke($editor, @($id))
    (Get-ModelingField $editor $card 0).Text = '640'
    $external = "-- Внешняя правка`r`n" + $created
    [IO.File]::WriteAllText($lua, $external)
    Click-ModelingButton $apply
    Assert ($card.IsVisible -and $card.FindName('DraftError').Text -match 'Не удалось сохранить' -and
        $code.Text -ceq $newer -and [IO.File]::ReadAllText($lua) -ceq $external -and
        $preview.Content.Bounds.SizeX -eq 640 -and $root.Items[0].Node.Id -eq $id) 'A failed save changed the file or lost the draft.'
    [IO.File]::WriteAllText($lua, $created)
    Invoke-ModelingKey (Get-ModelingField $editor $card 0) Enter
    $updated = $newer.Replace('CreateBlock(1000,', 'CreateBlock(640,')
    Assert ($code.Text -ceq $updated -and [IO.File]::ReadAllText($lua) -ceq $updated -and
        $root.Items.Count -eq 1 -and $root.Items[0].Node.Id -eq $id -and
        $viewport.Content.Bounds.SizeX -eq 640 -and $viewport.Content.Bounds.Z -eq 35.25 -and
        $viewport.Content.Children[0].Material.Brush.Color -eq $solidColor -and
        $viewport.Content.Children[0].Material.Brush.Opacity -eq 1 -and -not $preview.Content) 'Enter did not replace the draft with the opaque body or preserve its node and placement.'
    Assert ($tree.SelectedItem.Node.Id -eq $id -and $edges.Points.Count -eq 0 -and $draftEdges.Points.Count -eq 0 -and
        $selectedEdges.Points.Count -eq 24 -and $selectedEdges.Color -eq $draftEdgeColor -and
        $selectedEdges.Thickness -eq 1.25 -and $selectedEdges.Thickness -eq $edges.Thickness -and
        $selectedEdges.Thickness -eq $draftEdges.Thickness) 'Enter did not leave a single magenta outline with the standard edge thickness.'

    Click-ModelingButton $blockButton
    (Get-ModelingField $editor $card 3).Text = '2500'
    Click-ModelingButton $apply
    Assert ([IO.File]::ReadAllText($lua) -ceq $code.Text -and $code.Text -cmatch 'local block_2 = CreateBlock') 'Apply did not save the second block.'
    Click-ModelingButton $blockButton
    Click-ModelingButton $apply
    $final = $code.Text
    $geometry = $final.IndexOf('local detailedGeometry = ModelGeometry()')
    $publication = $final.IndexOf('Style.SetDetailedGeometry(detailedGeometry)')
    Assert ($root.Items.Count -eq 3 -and $viewport.Content.Children.Count -eq 3 -and
        $geometry -ge 0 -and @([regex]::Matches($final, 'ModelGeometry\(\)')).Count -eq 1 -and
        @([regex]::Matches($final, 'Style\.SetDetailedGeometry\(')).Count -eq 1) 'The blocks do not share a single publication.'
    Assert ($edges.Points.Count -eq 48 -and $edges.Color -eq $solidEdgeColor -and
        $selectedEdges.Points.Count -eq 24) 'Selecting the new block did not leave the other two blocks with their usual edges.'
    foreach ($number in 1..3) {
        $declaration = $final.IndexOf("local block_$number = CreateBlock")
        $addSolid = $final.IndexOf("detailedGeometry:AddSolid(block_$number)")
        Assert ($declaration -ge 0 -and $declaration -lt $geometry -and $geometry -lt $addSolid -and
            $addSolid -lt $publication -and @([regex]::Matches($final, "detailedGeometry:AddSolid\(block_$number\)")).Count -eq 1) "Block $number was not declared and collected in order."
    }
    [void]$edit.Invoke($editor, @($id))
    Assert ($viewport.Content.Children.Count -eq 2 -and $edges.Points.Count -eq 24 -and $selectedEdges.Points.Count -eq 24 -and
        $viewport.Content.Bounds.Z -eq 0 -and $preview.Content.Bounds.Z -eq 35.25 -and
        $preview.Content.Bounds.SizeX -eq 640) 'Editing one body hid other bodies or kept its original visible.'
    Click-ModelingButton $cancel
    Assert ($viewport.Content.Children.Count -eq 3 -and $edges.Points.Count -eq 48 -and $selectedEdges.Points.Count -eq 24 -and
        -not $preview.Content -and $code.Text -ceq $final) 'Cancel did not restore the whole scene.'
    Assert ([IO.File]::ReadAllText($lua) -ceq $final -and
        (Get-FileHash -LiteralPath $json).Hash -eq $jsonHash) 'Applying the draft did not save only the Lua file.'
    Assert (@([regex]::Matches($final, 'CreateBlock\(100, 100, 100\)')).Count -eq 1) 'The default block does not use the unplaced STDL call.'

    Test-ConstructionSelectionAndFit $editor $json $lua
    Test-ReopenStyleTemplate $editor $json $lua

    $existing = @(
        'local legacy = CreateBlock(800, 300, 500)',
        'local globe = CreateSphere(20)',
        'local block_2 = 42'
    ) -join "`r`n"
    $code.Text = $existing
    [void]$sync.Invoke($sources, $null)
    Click-ModelingButton $blockButton
    Click-ModelingButton $apply
    Assert ($code.Text.StartsWith($existing) -and $code.Text -cmatch 'local block_3 = CreateBlock' -and
        $code.Text -cmatch 'detailedGeometry:AddSolid\(legacy\)' -and
        $code.Text -cmatch 'detailedGeometry:AddSolid\(globe\)') 'Manual names, primitive numbering or existing solids were lost.'
    $code.Text = $original
    Save-Source $luaView
    [void]$sync.Invoke($sources, $null)
}

function Test-ModelingActions($editor, [string]$json, [string]$lua) {
    $tree = $editor.FindName('Constructions')
    $root = $tree.FindName('TemplateRoot')
    $status = $editor.FindName('ConstructionSourceStatus')
    $palette = $editor.FindName('ModelingTools')
    $tabs = $editor.FindName('ConstructionTabs')
    $remove = $editor.FindName('RemoveConstructionButton')
    $undo = $editor.FindName('UndoModelingButton')
    $redo = $editor.FindName('RedoModelingButton')
    $card = $editor.FindName('ModelingDraft')
    $geometry = $editor.FindName('Scene').FindName('AcceptedGeometry')
    $sources = $editor.FindName('SourcesPane')
    $view = $sources.FindName('LuaSource')
    $code = $view.FindName('Code')
    $parameters = $sources.FindName('ParametersSource').FindName('Code')
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $sync = $sources.GetType().GetMethod('SynchronizeLua', $flags)
    $historyFrom = $editor.GetType().GetMethod('CanMoveHistoryFrom', $flags)
    $original = $code.Text
    $jsonText = $parameters.Text
    $jsonHash = (Get-FileHash -LiteralPath $json).Hash
    $newline = [Environment]::NewLine
    $neighbor = "-- Соседний комментарий$newline"
    $code.Text = $neighbor
    Save-Source $view
    [void]$sync.Invoke($sources, $null)
    Assert-ActionIcon $remove 'RemoveConstructionIcon'
    Assert-ActionIcon $undo 'UndoModelingIcon'
    Assert-ActionIcon $redo 'RedoModelingIcon'
    $new = $editor.FindName('NewStyleButton')
    $openButton = $editor.FindName('OpenStyleButton')
    Assert ($undo.IsVisible -and $undo.Parent -eq $new.Parent -and $undo.Parent -eq $openButton.Parent -and
        $undo.Parent.Children[0] -eq $undo -and $undo.Parent.Children[1] -eq $redo) 'Undo and redo are not the first commands in the top toolbar.'
    $treeWidth = $tabs.ActualWidth
    Move-PaneSplitter $editor 'ConstructionSplitter' -1000 0
    $tab = $tabs.Items[0]
    $tabRight = $tab.TranslatePoint([Windows.Point]::new($tab.ActualWidth, 0), $tabs).X
    $removeLeft = $remove.TranslatePoint([Windows.Point]::new(0, 0), $tabs).X
    $removeRight = $remove.TranslatePoint([Windows.Point]::new($remove.ActualWidth, 0), $tabs)
    $strip = $tabs.Template.FindName('TabStripBackground', $tabs)
    Assert ($remove.IsVisible -and $tabs.Tag -eq $remove -and $removeLeft -ge $tabRight - 1 -and
        [Math]::Abs($removeRight.X - $tabs.ActualWidth) -le 1 -and
        $removeRight.Y + $remove.ActualHeight -le $strip.ActualHeight + 1) 'Delete is not aligned to the right of the tree tab at minimum width.'
    Move-PaneSplitter $editor 'ConstructionSplitter' ($treeWidth - $tabs.ActualWidth) 0
    Assert (-not $remove.IsEnabled -and -not $undo.IsEnabled -and -not $redo.IsEnabled) 'An empty model exposes a history or deletion command.'

    Click-ModelingButton $palette.FindName('CreateBlockButton')
    Click-ModelingButton $card.FindName('ApplyButton')
    $created = $code.Text
    Assert ($undo.IsEnabled -and $remove.IsEnabled -and -not $code.Document.UndoStack.CanUndo) 'An accepted modeling change entered the local text undo stack.'
    $root.IsSelected = $true
    Select-ModelingNode $editor $root 'block_1'
    $width = Get-ModelingField $editor $card 0
    $width.Text = '260'
    Assert (-not $undo.IsEnabled -and -not $remove.IsEnabled) 'A modeling action could discard an edited draft.'
    Invoke-ModelingKey $width Enter
    $edited = $code.Text
    Assert ($edited -cmatch 'CreateBlock\(260,' -and $undo.IsEnabled) 'The accepted edit did not become undoable.'

    $sources.SelectedIndex = 1
    Update-SourceLayout $sources
    Assert (-not $historyFrom.Invoke($editor, @($code.TextArea, $false)) -and
        $historyFrom.Invoke($editor, @($root, $false))) 'Ctrl+Z did not distinguish Lua input from the modeling tree.'
    $code.Document.Insert($code.Document.TextLength, '-- локальный ввод')
    Assert (-not $undo.IsEnabled -and $code.Document.UndoStack.CanUndo) 'Modeling undo can overwrite manual Lua.'
    $code.Document.UndoStack.Undo()
    Assert ($undo.IsEnabled -and $code.Text -ceq $edited) 'Local text undo did not stop at the committed model.'

    $sources.SelectedIndex = 0
    Update-SourceLayout $sources
    $parameters.Document.Insert($parameters.Document.TextLength, ' ')
    $pending = $parameters.Text
    Assert (-not $historyFrom.Invoke($editor, @($parameters.TextArea, $false))) 'Ctrl+Z captured the parameters editor.'
    [IO.File]::WriteAllText($lua, $edited + '-- внешняя правка')
    Click-ModelingButton $undo
    Assert ($undo.IsEnabled -and $code.Text -ceq $edited -and $status.Text -match 'Не удалось сохранить') 'A failed undo consumed the history or changed the buffer.'
    [IO.File]::WriteAllText($lua, $edited)
    Click-ModelingButton $undo
    Assert ($code.Text -ceq $created -and [IO.File]::ReadAllText($lua) -ceq $created -and
        $geometry.Content.Bounds.SizeX -eq 100 -and $parameters.Text -ceq $pending -and
        (Get-FileHash -LiteralPath $json).Hash -eq $jsonHash) 'Undo did not restore the accepted width while preserving unsaved JSON.'
    $parameters.Document.UndoStack.Undo()
    Assert ($parameters.Text -ceq $jsonText) 'Modeling undo corrupted the local JSON undo stack.'

    Assert ($redo.IsEnabled -and $historyFrom.Invoke($editor, @($root, $true)) -and
        -not $historyFrom.Invoke($editor, @($parameters.TextArea, $true))) 'Ctrl+Y did not distinguish the source editor from the modeling tree.'
    Click-ModelingButton $redo
    Assert ($code.Text -ceq $edited -and [IO.File]::ReadAllText($lua) -ceq $edited -and
        $geometry.Content.Bounds.SizeX -eq 260 -and $tree.SelectedItem.Node.Name -ceq 'block_1') 'Redo did not restore the accepted size and selected body.'
    Click-ModelingButton $undo
    Click-ModelingButton $remove
    $deleted = $code.Text
    Assert (-not $redo.IsEnabled -and -not $card.IsVisible -and -not $remove.IsEnabled -and $root.Items.Count -eq 0 -and
        $geometry.Content.Children.Count -eq 0 -and $code.Text.StartsWith($neighbor) -and
        $code.Text -cnotmatch 'block_1' -and [IO.File]::ReadAllText($lua) -ceq $code.Text) 'Deleting a lone body left geometry, references or changed nearby Lua.'
    Click-ModelingButton $undo
    Assert ($code.Text -ceq $created -and $geometry.Content.Children.Count -eq 1) 'Undo did not restore the deleted body.'
    Click-ModelingButton $undo
    Assert ($code.Text -ceq $neighbor -and -not $undo.IsEnabled -and
        $geometry.Content.Children.Count -eq 0) 'Undo popped more than one modeling operation.'

    [IO.File]::WriteAllText($lua, $neighbor + '-- внешняя правка')
    Click-ModelingButton $redo
    Assert ($redo.IsEnabled -and $code.Text -ceq $neighbor -and
        $status.Text -match 'Не удалось сохранить') 'A failed redo consumed its history or changed the Lua buffer.'
    [IO.File]::WriteAllText($lua, $neighbor)
    Click-ModelingButton $redo
    Assert ($code.Text -ceq $created -and [IO.File]::ReadAllText($lua) -ceq $created -and
        $tree.SelectedItem.Node.Name -ceq 'block_1' -and $geometry.Content.Children.Count -eq 1) 'The first redo did not restore creation.'
    Click-ModelingButton $redo
    Assert ($code.Text -ceq $deleted -and [IO.File]::ReadAllText($lua) -ceq $deleted -and
        $root.IsSelected -and $geometry.Content.Children.Count -eq 0 -and -not $redo.IsEnabled) 'The second redo did not replay deletion.'
    Click-ModelingButton $undo
    Click-ModelingButton $undo

    $boolean = (@(
        'local width = 450',
        'local left = CreateBlock(width, 20, 30)',
        'local right = CreateBlock(4, 5, 6)',
        'local note = 7',
        'local function keep() return note end',
        'local result = Subtract(left, right)',
        'local g = ModelGeometry()',
        'g:AddSolid(right)',
        'g:AddSolid(result) -- оставить комментарий',
        'g:AddSolid(result)',
        'Style.SetDetailedGeometry(g)'
    ) -join $newline) + $newline
    $code.Text = $boolean
    Save-Source $view
    [void]$sync.Invoke($sources, $null)
    Assert (-not $redo.IsEnabled) 'Saving manual Lua did not clear the redo branch.'
    foreach ($case in @(@{Name = 'width'; Dependent = 'left'}, @{Name = 'left'; Dependent = 'result'},
        @{Name = 'note'; Dependent = 'фрагменте Lua'})) {
        Select-ModelingNode $editor $root $case.Name
        Assert $remove.IsEnabled 'The selected node cannot report why it is used.'
        Click-ModelingButton $remove
        Assert ($status.Text.Contains($case.Dependent) -and $code.Text -ceq $boolean -and
            [IO.File]::ReadAllText($lua) -ceq $boolean -and -not $undo.IsEnabled) 'Deleting a used node changed Lua or failed to name its reference.'
    }

    Select-ModelingNode $editor $root 'result'
    Click-ModelingButton $remove
    $expected = $boolean.Replace("local result = Subtract(left, right)$newline", '')
    $expected = $expected.Replace('g:AddSolid(result) -- оставить комментарий', 'g:AddSolid(left) -- оставить комментарий')
    $expected = $expected.Replace("g:AddSolid(result)$newline", '')
    Assert ($code.Text -ceq $expected -and [IO.File]::ReadAllText($lua) -ceq $expected -and
        $geometry.Content.Children.Count -eq 2 -and $root.Items.Node.Name -cnotcontains 'result') 'Deleting a result lost its operands or touched adjacent Lua.'
    Click-ModelingButton $undo
    Assert ($tree.SelectedItem.Node.Name -ceq 'result' -and $tree.SelectedItem.Inputs.Count -eq 2) 'Undo did not restore the operands and selection.'
    Click-ModelingButton $redo
    Assert ($root.IsSelected -and $code.Text -ceq $expected -and [IO.File]::ReadAllText($lua) -ceq $expected -and
        $geometry.Content.Children.Count -eq 2) 'Redo did not restore the published operands after deleting their operation.'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $arguments = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    Assert ($open.Invoke($editor, $arguments) -and -not $undo.IsEnabled -and -not $redo.IsEnabled -and $code.Text -ceq $expected -and
        $geometry.Content.Children.Count -eq 2) 'Reopening did not restore the deletion or reset modeling history.'
    $code.Text = $original
    Save-Source $view
    [void]$sync.Invoke($sources, $null)
    Test-TemplateHistory ($editor.GetType().Assembly)
}

function Test-TemplateHistory([Reflection.Assembly]$assembly) {
    $type = $assembly.GetType('LibraryComponentEditor.Files.TemplateHistory', $true)
    $fileType = $assembly.GetType('LibraryComponentEditor.Files.TemplateFile', $true)
    $scriptFile = [Enum]::Parse($fileType, 'Script')
    $parametersFile = [Enum]::Parse($fileType, 'Parameters')
    $history = [Activator]::CreateInstance($type, $true)
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $record = $type.GetMethod('Record', $flags)
    $canUndo = $type.GetMethod('CanUndo', $flags)
    $canRedo = $type.GetMethod('CanRedo', $flags)
    $changeAt = $type.GetMethod('GetChange', $flags)
    $move = $type.GetMethod('MoveChange', $flags)

    $current = 'Lua 0'
    foreach ($step in 1..101) {
        $next = "Lua $step"
        [void]$record.Invoke($history, @($scriptFile, $current, $next, $null, $null))
        $current = $next
    }
    for ($step = 101; $step -gt 1; $step--) {
        Assert ($canUndo.Invoke($history, @($scriptFile, $current))) "History lost step $step before reaching 100 undos."
        $change = $changeAt.Invoke($history, @($false))
        Assert ($change.Item1 -eq $scriptFile -and $change.Item2 -ceq "Lua $($step - 1)") 'Undo did not retain the most recent steps in order.'
        [void]$move.Invoke($history, @($false))
        $current = $change.Item2
    }
    Assert (-not $canUndo.Invoke($history, @($scriptFile, $current))) 'History retained more than 100 steps.'
    foreach ($step in 2..101) {
        Assert ($canRedo.Invoke($history, @($scriptFile, $current))) "History lost redo step $step."
        $change = $changeAt.Invoke($history, @($true))
        Assert ($change.Item2 -ceq "Lua $step") 'Redo did not replay the retained steps in order.'
        [void]$move.Invoke($history, @($true))
        $current = $change.Item2
    }
    Assert (-not $canRedo.Invoke($history, @($scriptFile, $current))) 'History retained a step beyond the latest change.'

    # Each string occupies 24 MiB in UTF-16. Two steps with three states need 72 MiB.
    $first = [string]::new([char]'a', 12MB)
    $second = [string]::new([char]'b', 12MB)
    $third = [string]::new([char]'c', 12MB)
    [void]$record.Invoke($history, @($scriptFile, $first, $second, $null, $null))
    [void]$record.Invoke($history, @($scriptFile, $second, $third, $null, $null))
    Assert ($canUndo.Invoke($history, @($scriptFile, $third)) -and
        [object]::ReferenceEquals($changeAt.Invoke($history, @($false)).Item2, $second)) 'The memory limit discarded the latest undoable step.'
    [void]$move.Invoke($history, @($false))
    Assert (-not $canUndo.Invoke($history, @($scriptFile, $second))) 'History retained the oldest step above 64 MiB.'

    [void]$record.Invoke($history, @($scriptFile, $first, $second, $null, $null))
    [void]$record.Invoke($history, @($parametersFile, $second, $third, $null, $null))
    Assert ($canUndo.Invoke($history, @($parametersFile, $third))) 'The latest parameters edit did not fit the joint budget.'
    [void]$move.Invoke($history, @($false))
    Assert (-not $canUndo.Invoke($history, @($scriptFile, $second))) 'The two sources used separate memory budgets.'

    $tooLarge = [string]::new([char]'d', 21MB)
    [void]$record.Invoke($history, @($scriptFile, $third, $tooLarge, $null, $null))
    Assert (-not $canUndo.Invoke($history, @($scriptFile, $tooLarge))) 'A single step exceeded the 64 MiB history budget.'
}

function Test-TemplateUndo($editor, [string]$json, [string]$lua) {
    $undo = $editor.FindName('UndoModelingButton')
    $redo = $editor.FindName('RedoModelingButton')
    $tabs = $editor.FindName('InspectorTabs')
    $description = $editor.FindName('StyleMetadataEditor').FindName('MetadataDescriptionInput')
    $metaBefore = $description.Text
    $parameters = $editor.FindName('ParameterLists')
    $groups = $parameters.FindName('GroupList')
    $ports = $editor.FindName('Ports')
    $portList = $ports.FindName('PortList')
    $sources = $editor.FindName('SourcesPane')
    $jsonCode = $sources.FindName('ParametersSource').FindName('Code')
    $luaCode = $sources.FindName('LuaSource').FindName('Code')
    $initialJson = [IO.File]::ReadAllText($json)
    $initialLua = [IO.File]::ReadAllText($lua)
    Assert (-not $undo.IsEnabled) 'A reopened template kept stale history.'

    $description.Text = 'Проверка отмены метаданных'
    $metadataJson = [IO.File]::ReadAllText($json)
    Assert ($undo.IsEnabled -and $jsonCode.Text -ceq $metadataJson -and $metadataJson -cne $initialJson) 'The metadata edit did not become undoable or refresh JSON.'

    $palette = $editor.FindName('ModelingTools')
    $card = $editor.FindName('ModelingDraft')
    Click-ModelingButton $palette.FindName('CreateBlockButton')
    Click-ModelingButton $card.FindName('ApplyButton')
    $modeledLua = [IO.File]::ReadAllText($lua)

    $tabs.SelectedIndex = 1
    $editor.UpdateLayout()
    $groupActions = $parameters.FindName('GroupActions')
    $addGroup = $groupActions.Template.FindName('ActionRow', $groupActions).Children[0]
    Invoke-EntryDialog $editor $addGroup {
        param($dialog)
        $dialog.FindName('NameInput').Text = 'UndoGroup'
        $dialog.FindName('DisplayNameInput').Text = 'Группа для отмены'
        Invoke-ParameterButton $dialog.FindName('SaveButton')
    }
    $groupJson = [IO.File]::ReadAllText($json)
    Assert ($groups.Items.Count -eq 1 -and $groupJson -cne $metadataJson) 'The group edit was not saved.'

    $tabs.SelectedIndex = 2
    $editor.UpdateLayout()
    $portActions = $ports.FindName('PortActions')
    $addPort = $portActions.Template.FindName('ActionRow', $portActions).Children[0]
    Invoke-EditorDialog $editor $addPort 'LibraryComponentEditor.PortWindow' {
        param($dialog)
        $dialog.FindName('NameInput').Text = 'UndoPort'
        $dialog.FindName('DisplayNameInput').Text = 'Порт для отмены'
        Invoke-ParameterButton $dialog.FindName('AddCategoryButton')
        (Get-CategoryControl $dialog 0 'CategoryInput').SelectedValue = 'DomesticColdWater'
        Invoke-ParameterButton $dialog.FindName('SaveButton')
    }
    $portJson = [IO.File]::ReadAllText($json)
    Assert ($undo.IsEnabled -and $portList.Items.Count -eq 1 -and $portJson -cne $groupJson) 'The port edit did not become the latest undoable action.'

    $jsonCode.Document.Insert($jsonCode.Document.TextLength, ' ')
    Assert (-not $undo.IsEnabled -and [IO.File]::ReadAllText($json) -ceq $portJson) 'Undo could overwrite unsaved JSON.'
    $jsonCode.Document.UndoStack.Undo()
    $external = $portJson + ' '
    [IO.File]::WriteAllText($json, $external)
    Click-ModelingButton $undo
    Assert ($undo.IsEnabled -and $portList.Items.Count -eq 1 -and [IO.File]::ReadAllText($json) -ceq $external) 'Undo overwrote an external change or consumed the step on failure.'
    [IO.File]::WriteAllText($json, $portJson)
    Click-ModelingButton $undo
    Assert ($portList.Items.Count -eq 0 -and $tabs.SelectedIndex -eq 2 -and $jsonCode.Text -ceq $groupJson -and
        [IO.File]::ReadAllText($json) -ceq $groupJson -and $luaCode.Text -ceq $modeledLua) 'Undo did not restore the port list and exact JSON while preserving Lua.'
    Click-ModelingButton $undo
    Assert ($groups.Items.Count -eq 0 -and $jsonCode.Text -ceq $metadataJson -and
        [IO.File]::ReadAllText($json) -ceq $metadataJson) 'Undo did not restore the parameters tab.'
    Click-ModelingButton $undo
    Assert ($luaCode.Text -ceq $initialLua -and [IO.File]::ReadAllText($lua) -ceq $initialLua -and
        [IO.File]::ReadAllText($json) -ceq $metadataJson) 'Undo did not return to the preceding Lua step.'
    Click-ModelingButton $undo
    Assert (-not $undo.IsEnabled -and $description.Text -ceq $metaBefore -and $jsonCode.Text -ceq $initialJson -and
        [IO.File]::ReadAllText($json) -ceq $initialJson) 'Undo did not restore the metadata and exhaust the shared history.'
    Click-ModelingButton $redo
    Assert ($jsonCode.Text -ceq $metadataJson -and $luaCode.Text -ceq $initialLua) 'Redo did not start with the metadata edit.'
    Click-ModelingButton $redo
    Assert ($luaCode.Text -ceq $modeledLua -and [IO.File]::ReadAllText($lua) -ceq $modeledLua) 'Redo skipped the model creation.'
    Click-ModelingButton $redo
    Assert ($groups.SelectedItem.Name -ceq 'UndoGroup' -and [IO.File]::ReadAllText($json) -ceq $groupJson) 'Redo did not restore the group and its selection.'
    Click-ModelingButton $redo
    Assert ($portList.SelectedItem.Name -ceq 'UndoPort' -and $jsonCode.Text -ceq $portJson -and
        [IO.File]::ReadAllText($json) -ceq $portJson -and -not $redo.IsEnabled) 'Redo did not restore the port and its selection.'
    foreach ($step in 1..4) { Click-ModelingButton $undo }
    Assert ($jsonCode.Text -ceq $initialJson -and $luaCode.Text -ceq $initialLua) 'Undo did not restore the files after replaying all steps.'
    $description.Text = 'Новая ветка'
    Assert (-not $redo.IsEnabled) 'A new metadata edit did not clear the redo branch.'
    Click-ModelingButton $undo
    $tabs.SelectedIndex = 0
}

function Select-ModelingNode($editor, $root, [string]$name) {
    $editor.UpdateLayout()
    $row = $root.Items | Where-Object { $_.Node.Name -ceq $name }
    Assert ($null -ne $row) "No row for $name."
    $item = $root.ItemContainerGenerator.ContainerFromItem($row)
    Assert ($null -ne $item) "No tree container for $name."
    $item.IsSelected = $true
}

function Test-ConstructionSelectionAndFit($editor, [string]$json, [string]$lua) {
    $tree = $editor.FindName('Constructions')
    $root = $tree.FindName('TemplateRoot')
    $inspector = $editor.FindName('InspectorTabs')
    $card = $editor.FindName('ModelingDraft')
    $scene = $editor.FindName('Scene')
    $viewport = $scene.FindName('Viewport')
    $geometry = $scene.FindName('AcceptedGeometry')
    $edges = $scene.FindName('AcceptedEdges')
    $outline = $scene.FindName('SelectedEdges')
    $draftEdges = $scene.FindName('DraftEdges')
    $draft = $scene.FindName('DraftGeometry')
    $fit = $scene.FindName('FitModelButton')
    $editColor = [Windows.Media.ColorConverter]::ConvertFromString('#FF36FF')
    $luaView = $editor.FindName('SourcesPane').FindName('LuaSource')
    $code = $luaView.FindName('Code')
    $saved = $code.Text
    $jsonHash = (Get-FileHash -LiteralPath $json).Hash
    $editor.UpdateLayout()
    $root.ItemContainerGenerator.ContainerFromIndex(0).IsSelected = $true
    Assert ($card.IsVisible -and $inspector.IsVisible -and $draft.Content.Bounds.SizeX -eq 640 -and
        $draftEdges.Points.Count -eq 24 -and $draftEdges.Color -eq $editColor -and
        $outline.Points.Count -eq 0) 'Tree selection did not open the body editor and highlight its preview.'
    $root.IsSelected = $true
    Assert ($inspector.IsVisible -and -not $card.IsVisible -and $geometry.Content.Children.Count -eq 3 -and
        $edges.Points.Count -eq 72 -and $outline.Points.Count -eq 0) 'Selecting the root did not restore the accepted scene and its usual edges.'

    $code.Text = $saved + "`r`n-- несохранённый комментарий"
    $pending = $code.Text
    $pane = $editor.FindName('ConstructionPane')
    $paneWidth = $pane.ActualWidth
    Test-FitAcceptedBodies $fit $viewport $geometry
    $wide = $viewport.ActualWidth
    Move-PaneSplitter $editor 'ConstructionSplitter' 1000 0
    Assert ($viewport.ActualWidth -lt $wide - 20) 'The fit test did not reach a narrow viewport.'
    Test-FitAcceptedBodies $fit $viewport $geometry
    Move-PaneSplitter $editor 'ConstructionSplitter' ($paneWidth - $pane.ActualWidth) 0
    Test-FitAcceptedBodies $fit $viewport $geometry
    Assert ($root.IsSelected -and $code.Text -ceq $pending -and
        [IO.File]::ReadAllText($lua) -ceq $saved -and (Get-FileHash -LiteralPath $json).Hash -eq $jsonHash) 'Fit changed selection, source text or template files.'

    $target = [Windows.Media.Media3D.Point3D]::new(2500, 0, 50)
    $pickPoint = [HelixToolkit.Wpf.Viewport3DHelper]::Point3DtoPoint2D($viewport.Viewport, $target)
    $pick = $scene.GetType().GetMethod('SelectAt', [Reflection.BindingFlags]'Instance, NonPublic')
    [void]$pick.Invoke($scene, @($pickPoint))
    $editor.UpdateLayout()
    $selectedX = @($draftEdges.Points | ForEach-Object X | Sort-Object -Unique)
    Assert ($tree.SelectedItem.Node.Name -ceq 'block_2' -and $card.IsVisible -and $inspector.IsVisible -and
        $geometry.Content.Children.Count -eq 2 -and $draftEdges.Points.Count -eq 24 -and
        $draftEdges.Color -eq $editColor -and $outline.Points.Count -eq 0 -and
        ($selectedX -join '|') -ceq '2450|2550') 'Scene selection did not open the second body for editing directly.'

    $field = Get-ModelingField $editor $card 0
    $field.Text = '120'
    Invoke-ConfirmationDialog $editor { $root.IsSelected = $true } 'Несохранённое построение' 'CancelButton' 'Отбросить'
    Assert ($tree.SelectedItem.Node.Name -ceq 'block_2' -and $card.IsVisible -and
        $field.Text -ceq '120' -and $code.Text -ceq $pending) 'Declining to change selection lost the edit draft.'
    Invoke-ModelingKey $field Escape
    Assert ($tree.SelectedItem.Node.Name -ceq 'block_2' -and $code.Text -ceq $pending -and -not $card.IsVisible -and
        $geometry.Content.Children[1].Bounds.SizeX -eq 100 -and $outline.Color -eq $editColor) 'Cancel did not restore the selected body and preserve Lua.'
    [void]$pick.Invoke($scene, @($pickPoint))
    (Get-ModelingField $editor $card 0).Text = '160'
    Click-ModelingButton $card.FindName('ApplyButton')
    $edited = $pending.Replace('local block_2 = CreateBlock(100,', 'local block_2 = CreateBlock(160,')
    Assert ($code.Text -ceq $edited -and [IO.File]::ReadAllText($lua) -ceq $edited -and
        $geometry.Content.Children[1].Bounds.SizeX -eq 160 -and -not $card.IsVisible) 'Editing selection modified the wrong Lua call.'

    $code.Text = $edited.Replace('local block_2 = CreateBlock(160,', 'local block_2 = CreateBlock(175,')
    Save-Source $luaView
    Reset-SceneCamera $viewport
}

function Test-FitAcceptedBodies($fit, $viewport, $geometry) {
    $camera = $viewport.Camera
    $before = $camera.LookDirection
    Click-ModelingButton $fit
    $after = $camera.LookDirection
    $dot = [Windows.Media.Media3D.Vector3D]::DotProduct($before, $after) / ($before.Length * $after.Length)
    $bounds = $geometry.Content.Bounds
    $center = [Windows.Media.Media3D.Point3D]::new(
        $bounds.X + $bounds.SizeX / 2, $bounds.Y + $bounds.SizeY / 2, $bounds.Z + $bounds.SizeZ / 2)
    $target = [Windows.Media.Media3D.Point3D]::Add($camera.Position, $after)
    Assert ($fit.IsEnabled -and $dot -gt 0.999999 -and ($target - $center).Length -lt 0.001) 'Fit changed direction or did not use only model bounds.'
    foreach ($x in $bounds.X, ($bounds.X + $bounds.SizeX)) {
        foreach ($y in $bounds.Y, ($bounds.Y + $bounds.SizeY)) {
            foreach ($z in $bounds.Z, ($bounds.Z + $bounds.SizeZ)) {
                $corner = [Windows.Media.Media3D.Point3D]::new($x, $y, $z)
                $point = [HelixToolkit.Wpf.Viewport3DHelper]::Point3DtoPoint2D($viewport.Viewport, $corner)
                Assert ($point.X -ge 0 -and $point.X -le $viewport.Viewport.ActualWidth -and
                    $point.Y -ge 0 -and $point.Y -le $viewport.Viewport.ActualHeight) "Fit clipped the model corner $corner."
            }
        }
    }
}
