function Test-RengaObjectContext($editor, [string]$root) {
    $fixture = Join-Path $root 'object-context'
    [IO.Directory]::CreateDirectory($fixture) | Out-Null
    $json = Join-Path $fixture 'parameters.json'
    $lua = Join-Path $fixture 'script.lua'
    $sidecar = Join-Path $fixture '.lce-context'
    $savedJson = '{"metadata":{"defaultName":"Object context"},"ports":[]}'
    $savedLua = '-- Style.SetSymbolGeometry(ModelGeometry()) is only a comment.'
    [IO.File]::WriteAllText($json, $savedJson)
    [IO.File]::WriteAllText($lua, $savedLua)

    Open-TestStyleTemplate $editor $fixture
    $metadata = $editor.FindName('StyleMetadataEditor')
    $type = $metadata.FindName('ObjectTypeInput')
    $available = $metadata.FindName('ObjectTypeCapabilities')
    $warning = $metadata.FindName('ObjectTypeWarning')
    Assert ($type.SelectedItem.Id -ceq 'Equipment' -and
        $available.Text -cmatch 'условное отображение' -and $available.Text -cnotmatch 'символьное') 'Wrong default equipment context.'
    Assert (-not (Test-Path -LiteralPath $sidecar)) 'Opening a legacy template created a context file.'

    $lights = $type.Items | Where-Object { $_.Id -ceq 'LightingFixture' }
    $equipment = $type.SelectedItem
    $type.SelectedItem = $lights
    Assert ($available.Text -cmatch 'символьное отображение' -and $available.Text -cnotmatch 'условное' -and
        -not $warning.Text) 'A light fixture has wrong capabilities or a Lua comment triggered a warning.'
    Assert ([IO.File]::ReadAllText($sidecar) -ceq 'LightingFixture') 'Object type was not stored separately.'

    $sources = $editor.FindName('SourcesPane')
    $jsonEditor = $sources.FindName('ParametersSource').FindName('Code')
    $luaEditor = $sources.FindName('LuaSource').FindName('Code')
    $draftJson = '{"metadata":{"defaultName":"Object context"},"ports":[{"name":"Air","portRole":"TransitPort"}]}'
    $draftLua = 'Style.SetSymbolGeometry(ModelGeometry())'
    $jsonEditor.Text = $draftJson
    $luaEditor.Text = $draftLua
    $type.SelectedItem = $equipment
    Assert ($warning.Text -cmatch 'символьное отображение' -and $warning.Text -cmatch 'транзитный порт') 'Incompatible unsaved sources were not reported.'
    Assert ($jsonEditor.Text -ceq $draftJson -and $luaEditor.Text -ceq $draftLua) 'Changing object type changed unsaved source text.'
    $type.SelectedItem = $lights
    Assert ($warning.Text -cnotmatch 'символьное' -and $warning.Text -cmatch 'транзитный порт') 'Warning was not recomputed on return to the previous type.'
    Assert ([IO.File]::ReadAllText($json) -ceq $savedJson -and [IO.File]::ReadAllText($lua) -ceq $savedLua) 'Changing object type saved a draft.'
    Open-TestStyleTemplate $editor $fixture
    Assert ($type.SelectedItem.Id -ceq 'LightingFixture') 'Reopening did not restore the chosen object type.'
    Assert ($sources.FindName('ParametersSource').FindName('Code').Text -ceq $savedJson -and
        $sources.FindName('LuaSource').FindName('Code').Text -ceq $savedLua) 'Reopening did not restore the original files.'
}
