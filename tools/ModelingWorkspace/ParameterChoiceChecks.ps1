function Select-DraftParameter($editor, $card, [int]$index, [string]$path, [string]$value) {
    $button = Get-ModelingField $editor $card $index 'BindParameterButton'
    Assert ($button.IsVisible -and $button.IsEnabled) "The parameter action is unavailable in row $index."
    Click-ModelingButton $button
    $menu = $button.ContextMenu
    try {
        Assert ($menu.IsOpen -and $menu.Items.Count -gt 0) 'The list of compatible parameters did not open.'
        $unsupported = $menu.Items | Where-Object Header -match 'Dimensions\.(Turn|Title|BadRange)\)'
        Assert (-not $unsupported) 'An angle, text parameter or invalid default was offered as a length.'
        $item = $menu.Items | Where-Object Header -like "*($path) · $value мм"
        Assert ($item) "The choice for $path with value $value and its group was not offered."
        $item.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.MenuItem]::ClickEvent))
    } finally {
        $menu.IsOpen = $false
    }
}

function Test-DraftParameterChoice($editor, [string]$json, [string]$lua) {
    $beforeJson = [IO.File]::ReadAllText($json)
    $beforeLua = [IO.File]::ReadAllText($lua)
    $template = $beforeJson | ConvertFrom-Json
    $template.styleParameters = @(
        @{ name = 'Dimensions'; text = 'Габариты'; params = @(
            @{ name = 'Width'; text = 'Ширина'; type = 'Length'; default = 800; min = 200; max = 1100 },
            @{ name = 'OriginX'; text = 'Координата X'; type = 'Length'; default = 0 },
            @{ name = 'Turn'; text = 'Угол'; type = 'Angle'; default = 90 },
            @{ name = 'Title'; text = 'Надпись'; type = 'String'; default = 'Корпус' },
            @{ name = 'BadRange'; text = 'Ошибочный диапазон'; type = 'Length'; default = 170; max = 100 }
        ) }
    )
    $source = @'
local shape = CreateBlock(650, -- комментарий к соседнему размеру
    300, 500)
local result = ModelGeometry()
result:AddSolid(shape)
Style.SetDetailedGeometry(result)
'@
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $folder = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $edit = $editor.GetType().GetMethod('EditBlock', $flags)
    $sources = $editor.FindName('SourcesPane')
    $jsonView = $sources.FindName('ParametersSource')
    $jsonCode = $jsonView.FindName('Code')
    $code = $sources.FindName('LuaSource').FindName('Code')
    $root = $editor.FindName('Constructions').FindName('TemplateRoot')
    $scene = $editor.FindName('Scene')
    $preview = $scene.FindName('DraftGeometry')
    $geometry = $scene.FindName('AcceptedGeometry')
    $card = $editor.FindName('ModelingDraft')
    $apply = $card.FindName('ApplyButton')
    $cancel = $card.FindName('CancelButton')
    $undo = $editor.FindName('UndoModelingButton')

    try {
        [IO.File]::WriteAllText($json, ($template | ConvertTo-Json -Depth 8))
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) "Could not load the binding fixture: $($folder[1])"
        $id = ($root.Items | Where-Object { $_.Node.Name -ceq 'shape' }).Node.Id
        [void]$edit.Invoke($editor, @($id))
        Assert ($preview.Content.Bounds.SizeX -eq 650) 'The draft did not start with the literal width.'
        $jsonOnDisk = [IO.File]::ReadAllText($json)
        Select-DraftParameter $editor $card 0 'Dimensions.Width' '800'
        $width = Get-ModelingField $editor $card 0
        Assert ($width.IsReadOnly -and $width.Text -ceq '800' -and $preview.Content.Bounds.SizeX -eq 800 -and
            $preview.Content.Bounds.X -eq -400 -and $code.Text -ceq $source -and
            [IO.File]::ReadAllText($lua) -ceq $source -and [IO.File]::ReadAllText($json) -ceq $jsonOnDisk) 'Selecting a parameter must update only the draft.'
        Click-ModelingButton $cancel
        Assert (-not $card.IsVisible -and $geometry.Content.Bounds.SizeX -eq 650) 'Cancel did not restore the literal body.'

        [void]$edit.Invoke($editor, @($id))
        Select-DraftParameter $editor $card 0 'Dimensions.Width' '800'
        $placement = 'Placement3D(Point3D(Style.GetParameterValues()["Dimensions"]["OriginX"], 0, 0), Vector3D(0, 0, 1), Vector3D(1, 0, 0))'
        Select-DraftParameter $editor $card 3 'Dimensions.OriginX' '0'
        Click-ModelingButton $apply
        $bound = $source.Replace('CreateBlock(650,', 'CreateBlock(Style.GetParameterValues()["Dimensions"]["Width"],')
        $bound = $bound.Replace('300, 500)', "300, 500, $placement)")
        Assert (-not $card.IsVisible -and $code.Text -ceq $bound -and [IO.File]::ReadAllText($lua) -ceq $bound -and
            $geometry.Content.Bounds.SizeX -eq 800) 'Applying changed a neighbouring statement or dropped the zero-valued coordinate binding.'
        Click-ModelingButton $undo
        Assert ($code.Text -ceq $source -and [IO.File]::ReadAllText($lua) -ceq $source -and
            $geometry.Content.Bounds.SizeX -eq 650) 'Undo did not restore the original literal and placement.'
        Click-ModelingButton $editor.FindName('RedoModelingButton')
        Assert ($code.Text -ceq $bound -and $geometry.Content.Bounds.SizeX -eq 800) 'Redo did not restore the bindings.'
        Assert ($open.Invoke($editor, $folder) -and $geometry.Content.Bounds.SizeX -eq 800) 'Opening the template lost the written binding.'
        $id = ($root.Items | Where-Object { $_.Node.Name -ceq 'shape' }).Node.Id
        [void]$edit.Invoke($editor, @($id))

        $parameters = $jsonCode.Text | ConvertFrom-Json
        $widthParameter = $parameters.styleParameters[0].params | Where-Object name -ceq 'Width'
        $widthParameter.default = 1000
        $sources.SelectedIndex = 0
        $jsonCode.Text = $parameters | ConvertTo-Json -Depth 8
        Save-Source $jsonView
        Assert ($code.Text -ceq $bound -and (Get-ModelingField $editor $card 0).Text -ceq '1000' -and
            $preview.Content.Bounds.SizeX -eq 1000 -and $preview.Content.Bounds.X -eq -500) 'The open linked card did not refresh symmetrically.'
        Click-ModelingButton $cancel
        Assert ($geometry.Content.Bounds.SizeX -eq 1000 -and $geometry.Content.Bounds.X -eq -500) 'The accepted geometry did not refresh symmetrically.'

        $parameters.styleParameters = @()
        $jsonCode.Text = $parameters | ConvertTo-Json -Depth 8
        Save-Source $jsonView
        Click-ModelingButton $editor.FindName('ModelingTools').FindName('CreateBlockButton')
        Assert (-not (Get-ModelingField $editor $card 0 'BindParameterButton').IsEnabled) 'Binding is available with no compatible parameters.'
        Click-ModelingButton $cancel
    } finally {
        [IO.File]::WriteAllText($json, $beforeJson)
        [IO.File]::WriteAllText($lua, $beforeLua)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore the template after testing parameter choice.'
    }
}
