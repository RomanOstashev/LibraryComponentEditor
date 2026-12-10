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
    Assert (@($palette.Content.Child.Children | Where-Object { $_ -is [Windows.Controls.TextBlock] }).Count -eq 0) 'The modeling palette displays group headings.'
    foreach ($name in 'Tools', 'Actions') {
        $items = $palette.FindName($name)
        $panel = $items.ItemsPanel.LoadContent()
        Assert ($panel -is [Windows.Controls.Primitives.UniformGrid] -and $panel.Columns -eq 5) "$name does not use a five-column palette."
    }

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
