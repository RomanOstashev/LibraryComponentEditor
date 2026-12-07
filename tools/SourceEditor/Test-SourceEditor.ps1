function Save-Source($view) {
    $save = [Windows.Input.ApplicationCommands]::Save
    Assert ($save.CanExecute($null, $view)) 'The source editor did not enable the Save command.'
    $save.Execute($null, $view)
}

function Invoke-SourceCloseDialog($editor, [string]$buttonName) {
    Invoke-ConfirmationDialog $editor { $editor.Close() } 'Несохранённые изменения' $buttonName `
        'Сохранить' 'Вы хотите сохранить изменения исходного кода?' 'Не сохранять'
}

function Invoke-SourceDiscardDialog($editor, $discard, [string]$buttonName) {
    Invoke-ConfirmationDialog $editor { $discard.Command.Execute($discard.CommandParameter, $discard.CommandTarget) } `
        'parameters.json' $buttonName 'Удалить' 'Удалить все несохраненные изменения?'
}

function Update-SourceLayout($tabs) {
    $tabs.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
    $tabs.UpdateLayout()
}

function Test-SourceEditor($editor, [string]$json, [string]$lua) {
    $tabs = $editor.FindName('SourcesPane')
    Test-SourceToolbar $editor $tabs $json
    Test-JsonSource $editor $tabs $json
    Test-LuaSource $tabs $lua
}

function Test-SourceToolbar($editor, $tabs, [string]$json) {
    Assert ((($tabs.Items | ForEach-Object Header) -join '|') -ceq 'Параметры|Скрипт') 'Unexpected source tabs.'
    $tabs.SelectedIndex = 0
    Update-SourceLayout $tabs
    $jsonView = $tabs.FindName('ParametersSource')
    $jsonEditor = $jsonView.FindName('Code')
    $luaView = $tabs.FindName('LuaSource')
    Assert ($jsonEditor.IsVisible -and -not $jsonEditor.IsReadOnly) 'The JSON editor is hidden or read-only.'
    Assert ($jsonEditor.ShowLineNumbers -and $jsonEditor.SyntaxHighlighting.Name -eq 'JSON') 'Missing JSON highlighting or line numbers.'
    Assert ($jsonEditor.Text -ceq [IO.File]::ReadAllText($json)) 'The JSON editor did not show the current file.'

    $save = $tabs.FindName('SourceSaveButton')
    $discard = $tabs.FindName('SourceDiscardButton')
    Assert ($save.IsVisible -and -not $save.IsEnabled -and -not $discard.IsVisible) 'The clean source shows an active edit command.'
    Assert ($save.ToolTip -ceq 'Сохранить' -and $save.Content.Source.PixelWidth -eq 32 -and
        $save.Content.Source.PixelHeight -eq 32 -and $save.Content.Height -eq 16 -and
        $save.Content.Source.ToString().EndsWith('/Icons/Save.png')) 'Missing the source save icon or tooltip.'
    Assert ($discard.ToolTip -ceq 'Удалить все изменения' -and $discard.Content.Height -eq 24 -and
        $discard.Content.Source.ToString().EndsWith('/Icons/ModelFilter/Delete.png')) 'Missing the source discard icon or tooltip.'

    $before = $jsonEditor.Text
    $jsonEditor.Text = '{'
    Update-SourceLayout $tabs
    Assert ($save.IsEnabled -and $discard.IsVisible -and
        $save.CommandTarget -eq $jsonView -and $discard.CommandTarget -eq $jsonView) 'Header commands did not follow JSON changes.'
    $lastTab = $tabs.Items[1]
    $regularTabHeight = $editor.FindName('WorkTabs').Items[0].ActualHeight
    Assert ($tabs.Items[0].ActualHeight -eq $regularTabHeight -and
        $lastTab.ActualHeight -eq $regularTabHeight) 'The source toolbar stretched the tabs.'
    $lastTabRight = $lastTab.TranslatePoint([Windows.Point]::new($lastTab.ActualWidth, 0), $tabs).X
    $discardLeft = $discard.TranslatePoint([Windows.Point]::new(0, 0), $tabs).X
    $saveRight = $save.TranslatePoint([Windows.Point]::new($save.ActualWidth, 0), $tabs).X
    $saveTop = $save.TranslatePoint([Windows.Point]::new(0, 0), $tabs).Y
    Assert ($discardLeft -ge $lastTabRight -and [Math]::Abs($saveRight - $tabs.ActualWidth) -le 1 -and
        $saveTop -lt $lastTab.ActualHeight) 'The source commands are not aligned to the right of the tabs.'
    $tabs.SelectedIndex = 1
    Update-SourceLayout $tabs
    Assert ($save.CommandTarget -eq $luaView -and $discard.CommandTarget -eq $luaView) 'The header still targets JSON after switching to Lua.'
    Assert (-not $save.IsEnabled -and -not $discard.IsVisible) 'The clean Lua tab inherited active commands.'
    $tabs.SelectedIndex = 0
    Update-SourceLayout $tabs
    Assert ($discard.IsVisible -and $discard.CommandTarget -eq $jsonView) 'Switching tabs lost the JSON discard command.'
    $jsonEditor.Text = $before
}

function Test-JsonSource($editor, $tabs, [string]$json) {
    $metadata = $editor.FindName('StyleMetadataEditor').FindName('MetadataNameInput')
    $jsonView = $tabs.FindName('ParametersSource')
    $jsonEditor = $jsonView.FindName('Code')
    $save = $tabs.FindName('SourceSaveButton')
    $discard = $tabs.FindName('SourceDiscardButton')
    $before = $jsonEditor.Text
    $jsonEditor.Text = '{'
    $tabs.SelectedIndex = 1
    Update-SourceLayout $tabs
    Invoke-SourceCloseDialog $editor 'CancelButton'
    Assert ($editor.IsVisible -and $jsonEditor.Text -ceq '{') 'Canceling the close did not keep the editor and draft.'
    Invoke-SourceCloseDialog $editor 'ConfirmButton'
    Assert ($editor.IsVisible -and $tabs.SelectedIndex -eq 0 -and $jsonEditor.Text -ceq '{' -and
        [IO.File]::ReadAllText($json) -ceq $before) 'Failed save on close did not keep the draft and select its tab.'
    Update-SourceLayout $tabs
    Assert ($discard.IsVisible -and $discard.CommandTarget -eq $jsonView) 'Switching tabs lost the JSON discard command.'
    Save-Source $jsonView
    Assert ($jsonView.FindName('SourceStatus').Text -and $jsonEditor.Text -ceq '{' -and
        [IO.File]::ReadAllText($json) -ceq $before) 'An invalid JSON draft replaced the original file.'
    Invoke-SourceDiscardDialog $editor $discard 'CancelButton'
    Assert ($jsonEditor.Text -ceq '{') 'Canceling the discard changed the draft.'
    Invoke-SourceDiscardDialog $editor $discard 'ConfirmButton'
    Assert ($jsonEditor.Text -ceq $before -and [IO.File]::ReadAllText($json) -ceq $before) 'Discard did not restore the saved source.'

    $raw = $before | ConvertFrom-Json
    $raw.metadata.defaultName = 'Из редактора кода'
    $raw.styleParameters = @([pscustomobject]@{ name = 'FromCode'; text = 'Из JSON'; params = @() })
    $raw.ports = @([pscustomobject]@{ name = 'FromCodePort'; text = 'Порт из JSON' })
    $jsonEditor.Text = $raw | ConvertTo-Json -Depth 8
    $save.Command.Execute($save.CommandParameter, $save.CommandTarget)
    Update-SourceLayout $tabs
    Assert (-not $discard.IsVisible) 'The discard command remained visible after saving.'
    Assert ($metadata.Text -ceq 'Из редактора кода' -and
        $editor.FindName('ParameterLists').FindName('GroupList').Items[0].Name -eq 'FromCode' -and
        $editor.FindName('Ports').FindName('PortList').Items[0].Name -eq 'FromCodePort' -and
        [IO.File]::ReadAllText($json) -ceq $jsonEditor.Text) 'Saving JSON did not refresh the inspector.'
    $jsonEditor.Text = $before
    Save-Source $jsonView

    $metadata.Text = 'Из инспектора'
    Update-SourceLayout $tabs
    Assert (($jsonEditor.Text | ConvertFrom-Json).metadata.defaultName -ceq 'Из инспектора') 'A form edit did not refresh the source.'
    $lastSaved = $jsonEditor.Text
    $jsonEditor.Text = $lastSaved + [Environment]::NewLine
    $draft = $jsonEditor.Text
    $metadata.Text = 'Новое значение на диске'
    Save-Source $jsonView
    Assert ($jsonEditor.Text -ceq $draft -and $jsonView.FindName('SourceStatus').Text -and
        ([IO.File]::ReadAllText($json) | ConvertFrom-Json).metadata.defaultName -ceq 'Новое значение на диске') 'A stale draft overwrote the current document.'
    $jsonEditor.Text = $lastSaved
    $tabs.SelectedIndex = 1
    $tabs.SelectedIndex = 0
    $jsonEditor.Text = $before
    Save-Source $jsonView
}

function Test-LuaSource($tabs, [string]$lua) {
    $luaView = $tabs.FindName('LuaSource')
    $luaEditor = $luaView.FindName('Code')
    $tabs.SelectedIndex = 1
    Update-SourceLayout $tabs
    Assert ($luaEditor.IsVisible -and -not $luaEditor.IsReadOnly -and $luaEditor.SyntaxHighlighting.Name -eq 'Lua' -and
        $luaEditor.Text -ceq '') 'The Lua source did not open.'
    $luaEditor.Text = "-- Проверка`r`nlocal x = )"
    Save-Source $luaView
    $luaStatus = $luaView.FindName('SourceStatus').Text
    Assert ([IO.File]::ReadAllText($lua) -ceq $luaEditor.Text) "Saving Lua with a syntax error did not preserve the text. Status: $luaStatus"
    Assert ($luaStatus -match 'Строка 2') "Expected a Lua diagnostic on line 2. Status: $luaStatus"

    $luaEditor.Text = "-- Проверка`r`nlocal x <const> = 1`r`nreturn x"
    Save-Source $luaView
    $luaStatus = $luaView.FindName('SourceStatus').Text
    Assert (-not $luaStatus) "Valid Lua 5.4 syntax caused a diagnostic: $luaStatus"
    Assert ([IO.File]::ReadAllText($lua) -ceq $luaEditor.Text) 'Valid Lua was not saved.'
    $luaEditor.Text = ''
    Save-Source $luaView
    $tabs.SelectedIndex = 0
}

function Test-CloseWithSourceChanges($editor, [bool]$saveChanges) {
    $directory = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString()))).FullName
    try {
        Invoke-NewStyleDialog $editor {
            param($dialog)
            $dialog.FindName('StyleNameInput').Text = 'Close test'
            $dialog.FindName('FolderInput').Text = $directory
            $dialog.FindName('CreateButton').RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
            Assert ($dialog.DialogResult -eq $true) 'Could not create a template for the close test.'
        }
        $json = Join-Path $directory 'parameters.json'
        $lua = Join-Path $directory 'script.lua'
        $originalJson = [IO.File]::ReadAllText($json)
        $jsonDraft = $originalJson + [Environment]::NewLine
        $luaDraft = 'return 1'
        $tabs = $editor.FindName('SourcesPane')
        $tabs.FindName('ParametersSource').FindName('Code').Text = $jsonDraft
        $tabs.FindName('LuaSource').FindName('Code').Text = $luaDraft
        $tabs.SelectedIndex = 1

        $buttonName = if ($saveChanges) { 'ConfirmButton' } else { 'AlternateButton' }
        Invoke-SourceCloseDialog $editor $buttonName
        Assert (-not $editor.IsVisible) "The editor stayed open after $buttonName."
        $expectedJson = if ($saveChanges) { $jsonDraft } else { $originalJson }
        $expectedLua = if ($saveChanges) { $luaDraft } else { '' }
        Assert ([IO.File]::ReadAllText($json) -ceq $expectedJson -and
            [IO.File]::ReadAllText($lua) -ceq $expectedLua) "Closing with $buttonName handled the source files incorrectly."
    } finally {
        [IO.Directory]::Delete($directory, $true)
    }
}
