function Select-DraftParameter($editor, $card, [int]$index, [string]$group, [string]$name, [string]$value) {
    $button = Get-ModelingField $editor $card $index 'BindParameterButton'
    Assert ($button.IsVisible -and $button.IsEnabled) "The parameter action is unavailable in row $index."
    Click-ModelingButton $button
    $menu = $button.ContextMenu
    try {
        Assert ($menu.IsOpen -and @($menu.Items | Where-Object HasItems).Count -eq 2) 'Expected the two compatible groups at the first level.'
        $groupMenu = $menu.Items | Where-Object Header -like "*($group)"
        Assert ($groupMenu -and $groupMenu.HasItems) "The submenu for $group did not open."
        $unsupported = $groupMenu.Items | Where-Object ToolTip -match 'Dimensions\.(Turn|Title|BadRange)$'
        Assert (-not $unsupported) 'An angle, text parameter or invalid default was offered as a length.'
        $item = $groupMenu.Items | Where-Object { $_.ToolTip -ceq "$group.$name" -and $_.Header -like "* · $value мм" }
        Assert ($item) "The choice for $group.$name with value $value was not offered in its group."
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
        ) },
        @{ name = 'Aux'; text = 'Габариты'; params = @(
            @{ name = 'WidthAux'; text = 'Ширина'; type = 'Length'; default = 50 }
        ) }
    )
    $source = @'
local earlier = CreateBlock(100, 120, 140)
local shape = CreateBlock(650, -- комментарий к соседнему размеру
    300, 500)
local result = ModelGeometry()
result:AddSolid(earlier)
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
        $code.Text = $source + "`n-- несохранённая правка"
        $unsavedLua = $code.Text
        [void]$edit.Invoke($editor, @($id))
        Select-DraftParameter $editor $card 0 'Dimensions' 'Width' '800'
        Assert ($card.FindName('DraftError').Text -match 'Сохраните или отмените правки Lua' -and
            $code.Text -ceq $unsavedLua -and [IO.File]::ReadAllText($lua) -ceq $source) 'Choosing a binding saved or replaced unsaved source.'
        Click-ModelingButton $cancel
        $code.Text = $source

        [void]$edit.Invoke($editor, @($id))
        Assert ($preview.Content.Bounds.SizeX -eq 650) 'The draft did not start with the literal width.'
        $jsonOnDisk = [IO.File]::ReadAllText($json)
        (Get-ModelingField $editor $card 1).Text = '330'
        Select-DraftParameter $editor $card 0 'Dimensions' 'Width' '800'
        $width = Get-ModelingField $editor $card 0
        $newline = if ($source.Contains("`r`n")) { "`r`n" } else { "`n" }
        $widthLocal = 'local parameter_1 = Style.GetParameterValues()["Dimensions"]["Width"]'
        $one = $widthLocal + $newline + $source.Replace('CreateBlock(650,', 'CreateBlock(parameter_1,')
        Assert ($width.IsReadOnly -and $width.Text -ceq 'Ширина' -and (Get-ModelingField $editor $card 1).Text -ceq '330' -and
            $preview.Content.Bounds.SizeX -eq 800 -and $preview.Content.Bounds.X -eq -400 -and
            $code.Text -ceq $one -and [IO.File]::ReadAllText($lua) -ceq $one -and [IO.File]::ReadAllText($json) -ceq $jsonOnDisk) 'Choosing the parameter did not commit only the binding and preserve the other draft edit.'
        Click-ModelingButton $cancel
        Assert (-not $card.IsVisible -and $geometry.Content.Bounds.SizeX -eq 800 -and $code.Text -ceq $one) 'Closing the card discarded the saved binding.'

        $earlierId = ($root.Items | Where-Object { $_.Node.Name -ceq 'earlier' }).Node.Id
        [void]$edit.Invoke($editor, @($earlierId))
        Select-DraftParameter $editor $card 0 'Dimensions' 'Width' '800'
        $two = $one.Replace('CreateBlock(100, 120,', 'CreateBlock(parameter_1, 120,')
        Assert ($code.Text -ceq $two -and $preview.Content.Bounds.SizeX -eq 800 -and
            $code.Text.Split([string[]]@('Style.GetParameterValues()'), [StringSplitOptions]::None).Count -eq 2) 'The second body did not reuse the only lookup, or the declaration came after its first use.'
        Click-ModelingButton $undo
        Assert ($code.Text -ceq $one -and [IO.File]::ReadAllText($lua) -ceq $one) 'One undo did not restore only the last literal.'
        Click-ModelingButton $editor.FindName('RedoModelingButton')
        Assert ($code.Text -ceq $two) 'Redo did not restore the second binding.'

        [void]$edit.Invoke($editor, @($id))
        Select-DraftParameter $editor $card 3 'Dimensions' 'OriginX' '0'
        $originLocal = 'local parameter_2 = Style.GetParameterValues()["Dimensions"]["OriginX"]'
        $placement = 'Placement3D(Point3D(parameter_2, 0, 0), Vector3D(0, 0, 1), Vector3D(1, 0, 0))'
        $bound = $two.Replace($widthLocal + $newline, $widthLocal + $newline + $originLocal + $newline).Replace('300, 500)', "300, 500, $placement)")
        Assert ($code.Text -ceq $bound -and [IO.File]::ReadAllText($lua) -ceq $bound -and
            (Get-ModelingField $editor $card 3).Text -ceq 'Координата X') 'The zero-valued placement did not get its own named binding.'
        Assert ($open.Invoke($editor, $folder) -and $geometry.Content.Bounds.SizeX -eq 800) 'Opening the template lost a saved binding.'
        $id = ($root.Items | Where-Object { $_.Node.Name -ceq 'shape' }).Node.Id
        [void]$edit.Invoke($editor, @($id))

        $parameters = $jsonCode.Text | ConvertFrom-Json
        $widthParameter = $parameters.styleParameters[0].params | Where-Object name -ceq 'Width'
        $widthParameter.default = 1000
        $widthParameter.text = 'Ширина корпуса'
        $sources.SelectedIndex = 0
        $jsonCode.Text = $parameters | ConvertTo-Json -Depth 8
        Save-Source $jsonView
        Assert ($code.Text -ceq $bound -and (Get-ModelingField $editor $card 0).Text -ceq 'Ширина корпуса' -and
            $preview.Content.Bounds.SizeX -eq 1000 -and $preview.Content.Bounds.X -eq -500) 'The open linked card did not refresh symmetrically.'
        Click-ModelingButton $cancel
        Assert ($geometry.Content.Bounds.SizeX -eq 1000 -and $geometry.Content.Bounds.X -eq -500) 'The accepted geometry did not refresh symmetrically.'

        Click-ModelingButton $editor.FindName('ModelingTools').FindName('CreateBlockButton')
        Select-DraftParameter $editor $card 2 'Dimensions' 'Width' '1000'
        Assert ($code.Text -ceq $bound -and $preview.Content.Bounds.SizeZ -eq 1000) 'Binding a draft created a body before Apply.'
        Click-ModelingButton $apply
        Assert ($code.Text -cmatch 'CreateBlock\(100, 100, parameter_1\)' -and
            $code.Text.Split([string[]]@($widthLocal), [StringSplitOptions]::None).Count -eq 2) 'Creation did not reuse the previously assigned variable.'

        $parameters.styleParameters = @()
        $jsonCode.Text = $parameters | ConvertTo-Json -Depth 8
        Save-Source $jsonView
        Click-ModelingButton $editor.FindName('ModelingTools').FindName('CreateBlockButton')
        $button = Get-ModelingField $editor $card 0 'BindParameterButton'
        Click-ModelingButton $button
        Assert (-not ($button.ContextMenu.Items | Where-Object HasItems)) 'Binding is available with no compatible parameters.'
        $button.ContextMenu.IsOpen = $false
        Click-ModelingButton $cancel
    } finally {
        [IO.File]::WriteAllText($json, $beforeJson)
        [IO.File]::WriteAllText($lua, $beforeLua)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore the template after testing parameter choice.'
    }
}
