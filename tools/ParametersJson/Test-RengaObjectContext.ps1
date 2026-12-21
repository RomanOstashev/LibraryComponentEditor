function Test-RengaObjectContext($editor, [string]$root) {
    $fixture = Join-Path $root 'object-context'
    [IO.Directory]::CreateDirectory($fixture) | Out-Null
    $json = Join-Path $fixture 'parameters.json'
    $lua = Join-Path $fixture 'script.lua'
    $savedJson = '{"metadata":{"defaultName":"Object context"},"ports":[]}'
    $savedLua = "-- Style.SetSymbolGeometry(ModelGeometry()) is only a comment.`r`nlocal dimension = 40"
    [IO.File]::WriteAllText($json, $savedJson)
    [IO.File]::WriteAllText($lua, $savedLua)

    Open-TestStyleTemplate $editor $fixture
    $metadata = $editor.FindName('StyleMetadataEditor')
    $type = $metadata.FindName('ObjectTypeInput')
    $available = $metadata.FindName('ObjectTypeCapabilities')
    $warning = $metadata.FindName('ObjectTypeWarning')
    Assert ($type.SelectedItem.Id -ceq 'Equipment' -and
        $available.Text -cmatch 'условное отображение' -and $available.Text -cnotmatch 'символьное') 'Wrong default equipment context.'
    Assert ([IO.File]::ReadAllText($lua) -ceq $savedLua) 'Opening a legacy template changed script.lua.'

    $lights = $type.Items | Where-Object Id -CEQ 'LightingFixture'
    $equipment = $type.SelectedItem
    $type.SelectedItem = $lights
    Assert ($available.Text -cmatch 'символьное отображение' -and $available.Text -cnotmatch 'условное' -and
        -not $warning.Text) 'A light fixture has wrong capabilities or a Lua comment triggered a warning.'
    $lightLua = "-- LCE: RengaObjectType=LightingFixture`r`n$savedLua"
    $equipmentLua = $lightLua.Replace('=LightingFixture', '=Equipment')
    Assert ([IO.File]::ReadAllText($lua) -ceq $lightLua -and
        [IO.Directory]::GetFileSystemEntries($fixture).Length -eq 2) 'Type was not stored in the only changed header.'

    $sources = $editor.FindName('SourcesPane')
    $jsonSource = $sources.FindName('ParametersSource')
    $luaSource = $sources.FindName('LuaSource')
    $jsonEditor = $jsonSource.FindName('Code')
    $luaEditor = $luaSource.FindName('Code')
    $draftJson = '{"metadata":{"defaultName":"Object context"},"ports":[{"name":"Air","portRole":"TransitPort"}]}'
    $draftLua = $lightLua + "`r`nStyle.SetSymbolGeometry(ModelGeometry())"
    $jsonEditor.Text = $draftJson
    $luaEditor.Text = $draftLua
    $type.SelectedItem = $equipment
    Assert ($type.SelectedItem -eq $lights -and $warning.Text -cmatch 'Сохраните или отмените правки Lua' -and
        $luaEditor.Text -ceq $draftLua -and [IO.File]::ReadAllText($lua) -ceq $lightLua) 'Changing object type overwrote or saved an unsaved Lua draft.'

    $luaEditor.Text = $lightLua
    $type.SelectedItem = $equipment
    Assert ($warning.Text -cmatch 'Черновик parameters.json:.*роль порта' -and
        [IO.File]::ReadAllText($lua) -ceq $equipmentLua -and
        [IO.File]::ReadAllText($json) -ceq $savedJson -and $jsonEditor.Text -ceq $draftJson) 'The type change lost the compatibility warning or saved the JSON draft.'

    $jsonEditor.Text = $savedJson
    Click-ModelingButton $editor.FindName('UndoModelingButton')
    Assert ($type.SelectedItem -eq $lights -and [IO.File]::ReadAllText($lua) -ceq $lightLua) 'Undo did not restore the type.'
    Click-ModelingButton $editor.FindName('RedoModelingButton')
    Assert ($type.SelectedItem -eq $equipment -and [IO.File]::ReadAllText($lua) -ceq $equipmentLua) 'Redo did not restore the type.'

    $luaEditor.Text = $draftLua
    Save-Source $luaSource
    Assert ($type.SelectedItem -eq $lights) 'Changing the Lua header manually did not update Metadata.'
    $type.SelectedItem = $equipment
    Assert ($warning.Text -cmatch 'символьное отображение' -and
        [IO.File]::ReadAllText($lua) -ceq $draftLua.Replace('=LightingFixture', '=Equipment')) 'Changing the type rewrote Lua statements or lost the warning.'

    $type.SelectedItem = $lights
    Open-TestStyleTemplate $editor $fixture
    Assert ($type.SelectedItem -eq $lights -and $jsonEditor.Text -ceq $savedJson -and
        $luaEditor.Text -ceq [IO.File]::ReadAllText($lua)) 'Reopening did not restore the saved type and sources.'

    Test-ObjectContextSourceChanges $editor $lua $equipmentLua $lightLua
    Test-ObjectContextCompatibility $editor $fixture $equipmentLua $lightLua $savedJson
    Test-ObjectContextProtectedFirstLine $editor $fixture $lua
}

function Test-ObjectContextSourceChanges($editor, [string]$lua, [string]$equipmentLua, [string]$lightLua) {
    $metadata = $editor.FindName('StyleMetadataEditor')
    $type = $metadata.FindName('ObjectTypeInput')
    $warning = $metadata.FindName('ObjectTypeWarning')
    $equipment = $type.Items | Where-Object Id -CEQ 'Equipment'
    $lights = $type.Items | Where-Object Id -CEQ 'LightingFixture'
    $sources = $editor.FindName('SourcesPane')
    $luaSource = $sources.FindName('LuaSource')
    $luaEditor = $luaSource.FindName('Code')

    $luaEditor.Text = $equipmentLua.Replace('=Equipment', '=UnknownObject')
    Save-Source $luaSource
    Assert ($null -eq $type.SelectedItem -and $warning.Text -cmatch 'Неизвестный тип') 'An invalid header did not report the read error.'
    $type.SelectedItem = $equipment
    Assert ($type.SelectedItem -eq $equipment -and -not $warning.Text -and
        [IO.File]::ReadAllText($lua) -ceq $equipmentLua) 'Choosing Equipment could not directly repair an invalid header.'
    $luaEditor.Text = $equipmentLua.Replace('=Equipment', '=UnknownObject')
    Save-Source $luaSource
    $luaEditor.Text = $equipmentLua
    Save-Source $luaSource
    Assert ($type.SelectedItem -eq $equipment -and -not $warning.Text) 'A manually repaired header kept the old read error.'

    $sources.SelectedIndex = 0
    [IO.File]::WriteAllText($lua, $lightLua)
    $sources.SelectedIndex = 1
    Assert ($type.SelectedItem -eq $lights -and $luaEditor.Text -ceq $lightLua) 'Reloading externally edited Lua did not refresh Metadata.'

    $sources.SelectedIndex = 0
    $draft = $lightLua + "`r`n-- local draft"
    $luaEditor.Text = $draft
    [IO.File]::WriteAllText($lua, $equipmentLua)
    $sources.SelectedIndex = 1
    Assert ($luaEditor.Text -ceq $draft -and [IO.File]::ReadAllText($lua) -ceq $equipmentLua -and
        $type.SelectedItem -eq $lights -and $luaSource.FindName('SourceStatus').Text -cmatch 'Файл изменился на диске') 'A reload replaced the draft or silently switched Metadata.'

    $luaEditor.Text = $lightLua
    $sources.SelectedIndex = 0
    $sources.SelectedIndex = 1
    Assert ($type.SelectedItem -eq $equipment -and $luaEditor.Text -ceq $equipmentLua) 'Metadata did not follow the reload after the conflict ended.'

    $invalidLua = $equipmentLua + "`r`nlocal broken = )"
    $luaEditor.Text = $invalidLua
    Save-Source $luaSource
    $type.SelectedItem = $lights
    Assert ($type.SelectedItem -eq $equipment -and $warning.Text -cmatch 'Сначала устраните ошибку Lua' -and
        [IO.File]::ReadAllText($lua) -ceq $invalidLua -and $luaEditor.Text -ceq $invalidLua -and
        -not $editor.FindName('UndoModelingButton').IsEnabled) 'Changing the type saved invalid Lua or created an unusable undo step.'

    $luaEditor.Text = $equipmentLua
    Save-Source $luaSource
    $type.SelectedItem = $lights
    Assert ($type.SelectedItem -eq $lights -and -not $warning.Text -and
        [IO.File]::ReadAllText($lua) -ceq $lightLua) 'Repairing Lua did not unblock the object type change.'
    Click-ModelingButton $editor.FindName('UndoModelingButton')
    Assert ($type.SelectedItem -eq $equipment -and [IO.File]::ReadAllText($lua) -ceq $equipmentLua) 'The type change was not undoable after repairing Lua.'
}

function Test-ObjectContextCompatibility($editor, [string]$fixture, [string]$equipmentLua, [string]$lightLua, [string]$savedJson) {
    $metadata = $editor.FindName('StyleMetadataEditor')
    $type = $metadata.FindName('ObjectTypeInput')
    $warning = $metadata.FindName('ObjectTypeWarning')
    $equipment = $type.Items | Where-Object Id -CEQ 'Equipment'
    $accessory = $type.Items | Where-Object Id -CEQ 'PipeAccessory'
    $sources = $editor.FindName('SourcesPane')
    $luaSource = $sources.FindName('LuaSource')
    $luaEditor = $luaSource.FindName('Code')
    $jsonSource = $sources.FindName('ParametersSource')
    $jsonEditor = $jsonSource.FindName('Code')
    $symbol = 'Style["SetSymbolGeometry"](ModelGeometry())'

    $luaEditor.Text = $lightLua + "`r`n$symbol"
    Save-Source $luaSource
    Assert (-not $warning.Text) 'A light fixture should support symbolic geometry.'
    $type.SelectedItem = $equipment
    Assert ($warning.Text -cmatch 'символьное отображение') 'The string-index Style call did not trigger a compatibility warning.'
    Click-ModelingButton $editor.FindName('UndoModelingButton')
    Assert (-not $warning.Text) 'Undo kept a warning for the compatible type.'
    Click-ModelingButton $editor.FindName('RedoModelingButton')
    Assert ($warning.Text -cmatch 'символьное отображение') 'Redo lost a compatibility warning.'
    Open-TestStyleTemplate $editor $fixture
    Assert ($warning.Text -cmatch 'символьное отображение') 'Reopening lost a compatibility warning.'
    $lights = $type.Items | Where-Object Id -CEQ 'LightingFixture'
    $luaEditor.Text = $equipmentLua
    $type.SelectedItem = $lights
    Assert ($type.SelectedItem -eq $equipment -and $warning.Text -cmatch 'символьное отображение' -and
        $warning.Text -cmatch 'Сохраните или отмените правки Lua') 'A failed type change hid the saved Lua warning or failed to explain the error.'
    $luaEditor.Text = $equipmentLua
    $jsonEditor.Text = $savedJson + ' '
    Save-Source $jsonSource
    Assert ($warning.Text -cmatch 'символьное отображение' -and
        $luaEditor.Text -ceq $equipmentLua) 'Saving JSON hid the saved Lua incompatibility or overwrote the Lua draft.'
    $jsonEditor.Text = $savedJson
    Save-Source $jsonSource
    $luaEditor.Text = $equipmentLua
    Save-Source $luaSource
    Assert (-not $warning.Text) 'Removing the incompatible call left the old warning.'

    $type.SelectedItem = $accessory
    $jsonEditor.Text = '{"metadata":{"defaultName":"Object context"},"ports":[{"name":"Power","portRole":"EndPort"}]}'
    Save-Source $jsonSource
    Assert (-not $warning.Text) 'An accessory should support explicit port roles.'
    $type.SelectedItem = $equipment
    Assert ($warning.Text -cmatch 'роль порта' -and [IO.File]::ReadAllText((Join-Path $fixture 'parameters.json')) -ceq $jsonEditor.Text) 'EndPort did not warn, or changing the type modified parameters.json.'
    $jsonEditor.Text = $savedJson
    Save-Source $jsonSource
    Assert (-not $warning.Text) 'Removing the explicit port role from JSON left the old warning.'

    $type.SelectedItem = $accessory
    $jsonDraft = $savedJson + ' '
    $jsonEditor.Text = $jsonDraft
    $external = '{"metadata":{"defaultName":"Object context"},"ports":[{"name":"Power","portRole":"EndPort"}]}'
    $jsonPath = Join-Path $fixture 'parameters.json'
    [IO.File]::WriteAllText($jsonPath, $external)
    $luaPath = Join-Path $fixture 'script.lua'
    $luaBefore = [IO.File]::ReadAllText($luaPath)
    $type.SelectedItem = $equipment
    Assert ($type.SelectedItem -eq $accessory -and $warning.Text -cmatch 'перечитайте parameters.json' -and
        $jsonEditor.Text -ceq $jsonDraft -and [IO.File]::ReadAllText($jsonPath) -ceq $external -and
        [IO.File]::ReadAllText($luaPath) -ceq $luaBefore) 'A conflicting JSON draft did not block the type change or a file was changed.'
    $jsonEditor.Text = $savedJson
    $type.SelectedItem = $equipment
    Assert ($type.SelectedItem -eq $equipment -and $warning.Text -cmatch 'роль порта' -and
        $jsonEditor.Text -ceq $external) 'After resolving the draft, a new external EndPort did not warn.'
}

function Test-ObjectContextProtectedFirstLine($editor, [string]$fixture, [string]$lua) {
    $source = "#!/usr/bin/env lua`r`nlocal dimension = 40"
    [IO.File]::WriteAllText($lua, $source)
    Open-TestStyleTemplate $editor $fixture
    $luaSource = $editor.FindName('SourcesPane').FindName('LuaSource')
    Assert (-not $luaSource.FindName('SourceStatus').Text) 'The shebang fixture must be valid in its original form.'
    $metadata = $editor.FindName('StyleMetadataEditor')
    $type = $metadata.FindName('ObjectTypeInput')
    $type.SelectedItem = $type.Items | Where-Object Id -CEQ 'LightingFixture'
    Assert ($type.SelectedItem.Id -ceq 'Equipment' -and
        $metadata.FindName('ObjectTypeWarning').Text -cmatch 'Запись заголовка нарушит синтаксис Lua' -and
        [IO.File]::ReadAllText($lua) -ceq $source -and $luaSource.FindName('Code').Text -ceq $source -and
        -not $editor.FindName('UndoModelingButton').IsEnabled) 'A header insertion broke a valid Lua script or altered its history.'
}
