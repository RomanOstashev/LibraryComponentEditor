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
    Submit-ModelingBody $editor $card
    $modeledLua = [IO.File]::ReadAllText($lua)

    $tabs.SelectedIndex = 1
    $editor.UpdateLayout()
    $groupActions = $parameters.FindName('GroupActions')
    $addGroup = $groupActions.Template.FindName('ActionRow', $groupActions).Children[0]
    Invoke-EntryDialog $editor $addGroup {
        param($dialog)
        $dialog.FindName('IdentityFields').FindName('NameInput').Text = 'UndoGroup'
        $dialog.FindName('IdentityFields').FindName('DisplayNameInput').Text = 'Группа для отмены'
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
        $dialog.FindName('IdentityFields').FindName('NameInput').Text = 'UndoPort'
        $dialog.FindName('IdentityFields').FindName('DisplayNameInput').Text = 'Порт для отмены'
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
