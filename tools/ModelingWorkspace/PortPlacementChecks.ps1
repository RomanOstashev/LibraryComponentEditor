function Test-PortPlacement($editor) {
    $folder = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString()))).FullName
    try {
        $json = Join-Path $folder 'parameters.json'
        $lua = Join-Path $folder 'script.lua'
        $parameters = '{"metadata":{"defaultName":"Port placement"},"ports":[{"name":"Control","text":"Control","flowDirection":"InletAndOutlet","systemCategories":["PowerCircuit"]}],"styleParameters":[]}'
        $script = '-- Keep this comment'
        [IO.File]::WriteAllText($json, $parameters)
        [IO.File]::WriteAllText($lua, $script)
        Open-TestStyleTemplate $editor $folder
        $tabs = $editor.FindName('InspectorTabs')
        $view = $editor.FindName('Ports')
        $tabs.SelectedIndex = 2
        $editor.UpdateLayout()
        $button = $view.FindName('PlacePortButton')
        Assert $button.IsEnabled 'An existing port cannot be placed.'
        Invoke-EditorDialog $editor $button 'LibraryComponentEditor.PortPlacementWindow' {
            param($dialog)
            $inputs = @($dialog.FindName('PlacementFields').Children | ForEach-Object { $_.Children[1] })
            $inputs[0].Text = '800 / 2'
            $inputs[2].Text = '500 / 2'
            $inputs[3].Text = '1'
            $inputs[5].Text = '0'
            $apply = $dialog.FindName('ApplyPortPlacementButton')
            Invoke-ParameterButton $apply
            Assert ($dialog.IsVisible -and $dialog.FindName('PlacementError').Text -and
                [IO.File]::ReadAllText($lua) -ceq $script) 'Invalid axes changed the script.'
            $inputs[6].Text = '0'
            $inputs[8].Text = '-1'
            Invoke-ParameterButton $apply
            Assert ($dialog.DialogResult -eq $true) 'Valid port placement did not save.'
        }
        $scene = $editor.FindName('Scene')
        $field = $scene.GetType().GetField('_portPlacement', [Reflection.BindingFlags]'Instance, NonPublic')
        $values = $field.GetValue($scene)
        Assert ($values[0] -eq 400 -and $values[2] -eq 250 -and $values[3] -eq 1) 'The marker does not use the saved origin and local Z.'
        Assert ([IO.File]::ReadAllText($json) -ceq $parameters -and
            [IO.File]::ReadAllText($lua).StartsWith($script)) 'Port placement modified JSON or removed the Lua comment.'
    } finally {
        [IO.Directory]::Delete($folder, $true)
    }
}
