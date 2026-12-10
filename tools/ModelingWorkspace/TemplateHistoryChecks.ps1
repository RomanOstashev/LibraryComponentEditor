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
