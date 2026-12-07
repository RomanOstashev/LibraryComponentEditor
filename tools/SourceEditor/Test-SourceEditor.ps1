function Save-Source($view) {
    $save = [Windows.Input.ApplicationCommands]::Save
    Assert ($save.CanExecute($null, $view)) 'The source editor did not enable the Save command.'
    $save.Execute($null, $view)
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

    $before = $jsonEditor.Text
    $jsonEditor.Text = '{'
    Save-Source $jsonView
    Assert ($jsonView.FindName('SourceStatus').Text -and $jsonEditor.Text -ceq '{' -and
        [IO.File]::ReadAllText($json) -ceq $before) 'An invalid JSON draft replaced the original file.'

    $raw = $before | ConvertFrom-Json
    $raw.metadata.defaultName = 'Из редактора кода'
    $raw.styleParameters = @([pscustomobject]@{ name = 'FromCode'; text = 'Из JSON'; params = @() })
    $raw.ports = @([pscustomobject]@{ name = 'FromCodePort'; text = 'Порт из JSON' })
    $jsonEditor.Text = $raw | ConvertTo-Json -Depth 8
    Save-Source $jsonView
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
