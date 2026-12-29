function Test-ModelingActions($editor, [string]$json, [string]$lua) {
    $tree = $editor.FindName('Constructions')

    $status = $editor.FindName('ConstructionSourceStatus')
    $palette = $editor.FindName('ModelingTools')
    $tabs = $editor.FindName('ConstructionTabs')
    $collapse = $editor.FindName('CollapseConstructionButton')
    $expand = $editor.FindName('ExpandConstructionButton')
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
    Assert ($null -eq $editor.FindName('RemoveConstructionButton')) 'Delete construction is still in the tree toolbar.'
    $canRemove = $editor.GetType().GetProperty('CanRemoveSelectedConstruction', $flags)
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
    $collapseLeft = $collapse.TranslatePoint([Windows.Point]::new(0, 0), $tabs).X
    $expandRight = $expand.TranslatePoint([Windows.Point]::new($expand.ActualWidth, 0), $tabs)
    $strip = $tabs.Template.FindName('TabStripBackground', $tabs)
    Assert ($collapse.IsVisible -and $expand.IsVisible -and $collapse.Parent -eq $tabs.Tag -and $collapseLeft -ge $tabRight - 1 -and
        [Math]::Abs($expandRight.X - $tabs.ActualWidth) -le 1 -and
        $expandRight.Y + $expand.ActualHeight -le $strip.ActualHeight + 1) 'Expand and collapse are not aligned to the right of the tree tab at minimum width.'
    Move-PaneSplitter $editor 'ConstructionSplitter' ($treeWidth - $tabs.ActualWidth) 0
    Assert (-not ($canRemove.GetValue($editor)) -and -not $undo.IsEnabled -and -not $redo.IsEnabled) 'An empty model exposes a history or deletion command.'

    Click-ModelingButton $palette.FindName('CreateBlockButton')
    Submit-ModelingBody $editor $card
    $created = $code.Text
    Assert ($created -notmatch 'Placement3D') 'Creating with default placement should omit the optional Placement3D.'
    Assert ($undo.IsEnabled -and ($canRemove.GetValue($editor)) -and -not $code.Document.UndoStack.CanUndo) 'An accepted modeling change entered the local text undo stack.'
    Clear-ConstructionSelection $tree
    Select-ModelingNode $editor $tree 'block_1'
    $width = Get-ModelingField $editor $card 0
    $width.Text = '260'
    Assert (-not $undo.IsEnabled -and -not ($canRemove.GetValue($editor))) 'A modeling action could discard an edited draft.'
    Invoke-ModelingKey $width Enter
    $edited = $code.Text
    Assert ($edited -cmatch 'CreateBlock\(260,' -and $undo.IsEnabled) 'The accepted edit did not become undoable.'

    $sources.SelectedIndex = 1
    Update-SourceLayout $sources
    Assert (-not $historyFrom.Invoke($editor, @($code.TextArea, $false)) -and
        $historyFrom.Invoke($editor, @($tree, $false))) 'Ctrl+Z did not distinguish Lua input from the modeling tree.'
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

    Assert ($redo.IsEnabled -and $historyFrom.Invoke($editor, @($tree, $true)) -and
        -not $historyFrom.Invoke($editor, @($parameters.TextArea, $true))) 'Ctrl+Shift+Z did not distinguish the source editor from the modeling tree.'
    Invoke-LceShortcut $editor $tree Y Control $false
    Assert ($code.Text -ceq $created -and $redo.IsEnabled) 'The retired Ctrl+Y still repeats a template action.'
    Invoke-LceShortcut $editor $tree Z "Control, Shift"
    Assert ($code.Text -ceq $edited -and [IO.File]::ReadAllText($lua) -ceq $edited -and
        $geometry.Content.Bounds.SizeX -eq 260 -and $tree.SelectedItem.Node.Name -ceq 'block_1') 'Redo did not restore the accepted size and selected body.'
    Click-ModelingButton $undo
    Invoke-ModelingKey $tree Delete
    $deleted = $code.Text
    Assert (-not $redo.IsEnabled -and -not $card.IsVisible -and -not ($canRemove.GetValue($editor)) -and $tree.Items.Count -eq 0 -and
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
        $null -eq $tree.SelectedItem -and $geometry.Content.Children.Count -eq 0 -and -not $redo.IsEnabled) 'The second redo did not replay deletion.'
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
    foreach ($name in @('width', 'left')) {
        Select-ModelingNode $editor $tree $name
        Assert ($canRemove.GetValue($editor)) 'The selected node cannot be removed.'
        Invoke-ConfirmationDialog $editor { Invoke-ModelingKey $tree Delete } 'Удаление построения' 'CancelButton' 'Удалить'
        Assert ($code.Text -ceq $boolean -and [IO.File]::ReadAllText($lua) -ceq $boolean -and
            -not $undo.IsEnabled) 'Cancelling cascade deletion changed Lua or history.'
    }
    Select-ModelingNode $editor $tree 'note'
    Invoke-ModelingKey $tree Delete
    Assert ($status.Text.Contains('фрагменте Lua') -and $code.Text -ceq $boolean -and
        -not $undo.IsEnabled) 'Deletion did not protect an unrecognized Lua reference.'

    Select-ModelingNode $editor $tree 'width'
    Invoke-ConfirmationDialog $editor { Invoke-ModelingKey $tree Delete } 'Удаление построения' 'ConfirmButton' 'Удалить'
    $cascade = $code.Text
    Assert ($cascade -cnotmatch 'local width|local left|local result|AddSolid\(left\)|AddSolid\(result\)' -and
        $cascade.Contains('g:AddSolid(right)') -and $cascade.Contains('local function keep() return note end') -and
        $cascade.Contains('-- оставить комментарий') -and [IO.File]::ReadAllText($lua) -ceq $cascade -and
        $geometry.Content.Children.Count -eq 1) 'Cascade deletion did not remove transitive dependents while preserving independent geometry and Lua.'
    Click-ModelingButton $undo
    Assert ($code.Text -ceq $boolean -and [IO.File]::ReadAllText($lua) -ceq $boolean -and
        -not $undo.IsEnabled) 'One undo did not recover the complete cascade.'
    Click-ModelingButton $redo
    Assert ($code.Text -ceq $cascade -and $geometry.Content.Children.Count -eq 1) 'Redo did not replay the complete cascade.'
    Click-ModelingButton $undo

    Select-ModelingNode $editor $tree 'result'
    Invoke-ModelingKey $tree Delete
    $expected = $boolean.Replace("local result = Subtract(left, right)$newline", '')
    $expected = $expected.Replace('g:AddSolid(result) -- оставить комментарий', 'g:AddSolid(left) -- оставить комментарий')
    $expected = $expected.Replace("g:AddSolid(result)$newline", '')
    Assert ($code.Text -ceq $expected -and [IO.File]::ReadAllText($lua) -ceq $expected -and
        $geometry.Content.Children.Count -eq 2 -and $tree.Items.Node.Name -cnotcontains 'result') 'Deleting a result lost its operands or touched adjacent Lua.'
    Click-ModelingButton $undo
    Assert ($tree.SelectedItem.Node.Name -ceq 'result' -and $tree.SelectedItem.Inputs.Count -eq 2) 'Undo did not restore the operands and selection.'
    Click-ModelingButton $redo
    Assert ($null -eq $tree.SelectedItem -and $code.Text -ceq $expected -and [IO.File]::ReadAllText($lua) -ceq $expected -and
        $geometry.Content.Children.Count -eq 2) 'Redo did not restore the published operands after deleting their operation.'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $arguments = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    Assert ($open.Invoke($editor, $arguments) -and -not $undo.IsEnabled -and -not $redo.IsEnabled -and $code.Text -ceq $expected -and
        $geometry.Content.Children.Count -eq 2) 'Reopening did not restore the deletion or reset modeling history.'
    $code.Text = $original
    Save-Source $view
    [void]$sync.Invoke($sources, $null)
}
