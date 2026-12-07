function Save-Source($view) {
    $save = [Windows.Input.ApplicationCommands]::Save
    Assert ($save.CanExecute($null, $view)) 'The source editor did not enable the Save command.'
    $save.Execute($null, $view)
}

function Invoke-SourceConfirmation($editor, [scriptblock]$action, [bool]$closing, [string]$buttonName) {
    Invoke-ModalEditorAction $editor $action 'LibraryComponentEditor.ConfirmationWindow' {
        param($dialog)
        Assert-LceLogo $dialog
        $cancel = $dialog.FindName('CancelButton')
        $accept = $dialog.FindName('ConfirmButton')
        $alternate = $dialog.FindName('AlternateButton')
        $message = $dialog.FindName('MessageText').Text
        Assert ($dialog.Background.Color -eq $editor.Background.Color -and
            $cancel.Content -ceq 'Отмена' -and $cancel.IsDefault -and $cancel.IsCancel) 'Incorrect LCE confirmation for source changes.'
        if ($closing) {
            Assert ($dialog.Title -ceq 'Несохранённые изменения' -and
                $message -ceq 'Вы хотите сохранить изменения исходного кода?' -and
                $accept.Content -ceq 'Сохранить' -and $alternate.IsVisible -and
                $alternate.Content -ceq 'Не сохранять') 'Incorrect close confirmation.'
        } else {
            Assert ($dialog.Title -ceq 'parameters.json' -and
                $message -ceq 'Удалить все несохраненные изменения?' -and
                $accept.Content -ceq 'Удалить' -and -not $alternate.IsVisible) 'Incorrect delete confirmation.'
        }
        $button = $dialog.FindName($buttonName)
        $click = $button.GetType().GetMethod('OnClick', [Reflection.BindingFlags]'Instance, NonPublic')
        [void]$click.Invoke($button, $null)
        Assert ($dialog.DialogResult -eq ($buttonName -ne 'CancelButton')) 'The source confirmation returned the wrong result.'
    }
}

function Test-SourceEditor($editor, [string]$json, [string]$lua) {
    $tabs = $editor.FindName('SourcesPane')
    $metadata = $editor.FindName('StyleMetadataEditor').FindName('MetadataNameInput')
    Assert ((($tabs.Items | ForEach-Object Header) -join '|') -ceq 'Параметры|Скрипт') 'Unexpected source tabs.'
    $tabs.SelectedIndex = 0
    $editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
    $editor.UpdateLayout()
    $jsonView = $editor.FindName('ParametersSource')
    $jsonEditor = $jsonView.FindName('Code')
    $luaView = $editor.FindName('LuaSource')
    $luaEditor = $luaView.FindName('Code')
    Assert ($jsonEditor.IsVisible -and -not $jsonEditor.IsReadOnly) 'The JSON editor is hidden or read-only.'
    Assert ($jsonEditor.ShowLineNumbers -and $jsonEditor.SyntaxHighlighting.Name -eq 'JSON') 'Missing JSON highlighting or line numbers.'
    Assert ($jsonEditor.Text -ceq [IO.File]::ReadAllText($json)) 'The JSON editor did not show the current file.'

    $save = $editor.FindName('SourceSaveButton')
    $discard = $editor.FindName('SourceDiscardButton')
    Assert ($save.IsVisible -and -not $save.IsEnabled -and -not $discard.IsVisible) 'The clean source shows an active edit command.'
    Assert ($save.ToolTip -ceq 'Сохранить' -and $save.Content.Source.PixelWidth -eq 32 -and
        $save.Content.Source.PixelHeight -eq 32 -and $save.Content.Height -eq 16 -and
        $save.Content.Source.ToString().EndsWith('/Icons/Save.png')) 'Missing the source save icon or tooltip.'
    Assert ($discard.ToolTip -ceq 'Удалить все изменения' -and $discard.Content.Height -eq 24 -and
        $discard.Content.Source.ToString().EndsWith('/Icons/ModelFilter/Delete.png')) 'Missing the source discard icon or tooltip.'

    $before = $jsonEditor.Text
    $jsonEditor.Text = '{'
    $editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
    $editor.UpdateLayout()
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
    $editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
    Assert ($save.CommandTarget -eq $luaView -and $discard.CommandTarget -eq $luaView) 'The header still targets JSON after switching to Lua.'
    Assert (-not $save.IsEnabled -and -not $discard.IsVisible) 'The clean Lua tab inherited active commands.'
    Invoke-SourceConfirmation $editor { $editor.Close() } $true 'CancelButton'
    Assert ($editor.IsVisible -and $jsonEditor.Text -ceq '{') 'Canceling the close did not keep the editor and draft.'
    Invoke-SourceConfirmation $editor { $editor.Close() } $true 'ConfirmButton'
    Assert ($editor.IsVisible -and $tabs.SelectedIndex -eq 0 -and $jsonEditor.Text -ceq '{' -and
        [IO.File]::ReadAllText($json) -ceq $before) 'Failed save on close did not keep the draft and select its tab.'
    $editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
    Assert ($discard.IsVisible -and $discard.CommandTarget -eq $jsonView) 'Switching tabs lost the JSON discard command.'
    Save-Source $jsonView
    Assert ($jsonView.FindName('SourceStatus').Text -and $jsonEditor.Text -ceq '{' -and
        [IO.File]::ReadAllText($json) -ceq $before) 'An invalid JSON draft replaced the original file.'
    $discardAction = { $discard.Command.Execute($discard.CommandParameter, $discard.CommandTarget) }
    Invoke-SourceConfirmation $editor $discardAction $false 'CancelButton'
    Assert ($jsonEditor.Text -ceq '{') 'Canceling the discard changed the draft.'
    Invoke-SourceConfirmation $editor $discardAction $false 'ConfirmButton'
    Assert ($jsonEditor.Text -ceq $before -and [IO.File]::ReadAllText($json) -ceq $before) 'Discard did not restore the saved source.'

    $raw = $before | ConvertFrom-Json
    $raw.metadata.defaultName = 'Из редактора кода'
    $raw.styleParameters = @([pscustomobject]@{ name = 'FromCode'; text = 'Из JSON'; params = @() })
    $raw.ports = @([pscustomobject]@{ name = 'FromCodePort'; text = 'Порт из JSON' })
    $jsonEditor.Text = $raw | ConvertTo-Json -Depth 8
    $save.Command.Execute($save.CommandParameter, $save.CommandTarget)
    $editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
    Assert (-not $discard.IsVisible) 'The discard command remained visible after saving.'
    Assert ($metadata.Text -ceq 'Из редактора кода' -and
        $editor.FindName('ParameterLists').FindName('GroupList').Items[0].Name -eq 'FromCode' -and
        $editor.FindName('Ports').FindName('PortList').Items[0].Name -eq 'FromCodePort' -and
        [IO.File]::ReadAllText($json) -ceq $jsonEditor.Text) 'Saving JSON did not refresh the inspector.'
    $jsonEditor.Text = $before
    Save-Source $jsonView

    $metadata.Text = 'Из инспектора'
    $jsonEditor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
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

    $tabs.SelectedIndex = 1
    $editor.UpdateLayout()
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
        $editor.FindName('ParametersSource').FindName('Code').Text = $jsonDraft
        $editor.FindName('LuaSource').FindName('Code').Text = $luaDraft
        $editor.FindName('SourcesPane').SelectedIndex = 1

        $buttonName = if ($saveChanges) { 'ConfirmButton' } else { 'AlternateButton' }
        Invoke-SourceConfirmation $editor { $editor.Close() } $true $buttonName
        Assert (-not $editor.IsVisible) "The editor stayed open after $buttonName."
        $expectedJson = if ($saveChanges) { $jsonDraft } else { $originalJson }
        $expectedLua = if ($saveChanges) { $luaDraft } else { '' }
        Assert ([IO.File]::ReadAllText($json) -ceq $expectedJson -and
            [IO.File]::ReadAllText($lua) -ceq $expectedLua) "Closing with $buttonName handled the source files incorrectly."
    } finally {
        [IO.Directory]::Delete($directory, $true)
    }
}
