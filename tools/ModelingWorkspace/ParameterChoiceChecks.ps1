function Set-ModelingInput($inputBox, [string]$text) {
    $inputBox.SetCurrentValue([Windows.Controls.TextBox]::TextProperty, $text)
}

function Finish-ModelingInput($inputBox) {
    $inputBox.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.UIElement]::LostFocusEvent))
}

function Select-DraftParameter($editor, $card, [int]$index, [string]$group, [string]$name, [string]$value, [string]$path) {
    $inputBox = Get-ModelingField $editor $card $index
    [void]$inputBox.Focus()
    Assert $inputBox.IsKeyboardFocused 'The field could not get keyboard focus.'
    Set-ModelingInput $inputBox ''
    Set-ModelingInput $inputBox '='
    $completion = $card.FindName('ParameterCompletion')
    $groups = $card.FindName('CompletionGroups')
    $parameters = $card.FindName('CompletionParameters')
    Assert ($completion.IsOpen -and $groups.Items.Count -eq 2) 'Expected both parameter groups after =.'
    while ($groups.SelectedIndex -lt $groups.Items.Count - 1 -and $groups.SelectedItem -notlike "*($group)") {
        Invoke-ModelingKey $inputBox Down
    }
    Assert ($groups.SelectedItem -like "*($group)") "Missing group $group."
    Assert ($parameters.Visibility -eq 'Collapsed') 'The parameter submenu is visible before entering a group.'
    Invoke-ModelingKey $inputBox Right
    Assert ($parameters.Visibility -eq 'Visible') 'Right after the equals sign did not open the selected group.'
    $count = $parameters.Items | Where-Object ChoiceHint -ceq 'Dimensions.Count'
    $ratio = $parameters.Items | Where-Object ChoiceHint -ceq 'Dimensions.Ratio'
    Assert ($count.ChoiceValue -ceq '2' -and $ratio.ChoiceValue -ceq (1.5).ToString([Globalization.CultureInfo]::CurrentCulture)) 'Integer and Real suggestions must be unitless.'
    Assert (-not ($parameters.Items | Where-Object { $_.ChoiceHint -match 'Turn|Title|BadRange' })) 'An incompatible parameter was offered.'
    while ($parameters.SelectedIndex -lt $parameters.Items.Count - 1 -and $parameters.SelectedItem.ChoiceHint -cne "$group.$name") {
        Invoke-ModelingKey $inputBox Down
    }
    Assert ($parameters.SelectedItem.ChoiceHint -ceq "$group.$name" -and $parameters.SelectedItem.ChoiceValue -ceq "$value мм") "Missing parameter $group.$name."
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $completionTarget = $card.GetType().GetField('_completionInput', $flags).GetValue($card)
    $state = "open=$($completion.IsOpen), matching field=$([object]::ReferenceEquals($completionTarget, $inputBox)), keyboard focus=$($inputBox.IsKeyboardFocused), selected=$($parameters.SelectedIndex), completion index=$($card.GetType().GetField('_insertionIndex', $flags).GetValue($card))"
    Invoke-ModelingKey $inputBox Enter
    $afterKey = $inputBox.Text
    $inputBox = Get-ModelingField $editor $card $index
    Assert (-not $completion.IsOpen -and $inputBox.Text -ceq "=$path") "Selection did not insert $path. Before Enter: $state. After Enter: <$afterKey>. Visible: <$($inputBox.Text)>, completion open: $($completion.IsOpen), field: $index. $($card.FindName('DraftError').Text)"
    Finish-ModelingInput $inputBox
}

function Test-DraftParameterChoice($editor, [string]$json, [string]$lua) {
    $beforeJson = [IO.File]::ReadAllText($json)
    $beforeLua = [IO.File]::ReadAllText($lua)
    $template = $beforeJson | ConvertFrom-Json
    $template.styleParameters = @(
        @{ name = 'Dimensions'; text = 'Габариты'; params = @(
            @{ name = 'Width'; text = 'Ширина'; type = 'Length'; default = 800; min = 200; max = 1100 },
            @{ name = 'OriginX'; text = 'Координата X'; type = 'Length'; default = 0 },
            @{ name = 'Count'; text = 'Целое число'; type = 'Integer'; default = 2 },
            @{ name = 'Ratio'; text = 'Коэффициент'; type = 'Real'; default = 1.5 },
            @{ name = 'Turn'; text = 'Угол'; type = 'Angle'; default = 90 },
            @{ name = 'Title'; text = 'Надпись'; type = 'String'; default = 'Корпус' },
            @{ name = 'BadRange'; text = 'Ошибочный диапазон'; type = 'Length'; default = 170; max = 100 }
        ) },
        @{ name = 'Aux'; text = 'Габариты'; params = @(
            @{ name = 'WidthAux'; text = 'Вспомогательная ширина'; type = 'Length'; default = 50 }
        ) }
    )
    $source = @'
local Dimensions_Width = 15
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
    $edit = $editor.GetType().GetMethod('EditPrimitive', $flags)
    $sources = $editor.FindName('SourcesPane')
    $jsonView = $sources.FindName('ParametersSource')
    $jsonCode = $jsonView.FindName('Code')
    $code = $sources.FindName('LuaSource').FindName('Code')
    $root = $editor.FindName('Constructions')
    $scene = $editor.FindName('Scene')
    $preview = $scene.FindName('DraftGeometry')
    $geometry = $scene.FindName('AcceptedGeometry')
    $card = $editor.FindName('ModelingDraft')
    $undo = $editor.FindName('UndoModelingButton')

    try {
        [IO.File]::WriteAllText($json, ($template | ConvertTo-Json -Depth 8))
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) "Could not load the binding fixture: $($folder[1])"
        $id = ($root.Items | Where-Object { $_.Node.Name -ceq 'shape' }).Node.Id
        $code.Text = $source + "`n-- несохранённая правка"
        $unsavedLua = $code.Text
        [void]$edit.Invoke($editor, @($id))
        Select-DraftParameter $editor $card 0 'Dimensions' 'Width' '800' 'Габариты.Ширина'
        Assert ($card.FindName('DraftError').Text -match 'Сохраните или отмените правки Lua' -and
            $code.Text -ceq $unsavedLua -and [IO.File]::ReadAllText($lua) -ceq $source) 'Choosing a binding saved or replaced unsaved source.'
        Close-ModelingCard $editor $card
        $code.Text = $source

        [void]$edit.Invoke($editor, @($id))
        Assert ($preview.Content.Bounds.SizeX -eq 650) 'The draft did not start with the literal width.'
        $jsonOnDisk = [IO.File]::ReadAllText($json)
        Set-ModelingInput (Get-ModelingField $editor $card 1) '330'
        Select-DraftParameter $editor $card 0 'Dimensions' 'Width' '800' 'Габариты.Ширина'
        $width = Get-ModelingField $editor $card 0
        $newline = if ($source.Contains("`r`n")) { "`r`n" } else { "`n" }
        $widthLocal = 'local Dimensions_Width_2 = Style.GetParameterValues()["Dimensions"]["Width"]'
        $one = $widthLocal + $newline + $source.Replace('CreateBlock(650,', 'CreateBlock(Dimensions_Width_2,')
        Assert (-not $width.IsReadOnly -and $width.Text -ceq '=Габариты.Ширина' -and (Get-ModelingField $editor $card 1).Text -ceq '330' -and
            $preview.Content.Bounds.SizeX -eq 800 -and $preview.Content.Bounds.X -eq -400 -and
            $code.Text -ceq $one -and [IO.File]::ReadAllText($lua) -ceq $one -and [IO.File]::ReadAllText($json) -ceq $jsonOnDisk) 'Choosing the parameter did not commit only the binding and preserve the other draft edit.'
        Close-ModelingCard $editor $card
        Assert (-not $card.IsVisible -and $geometry.Content.Bounds.SizeX -eq 800 -and $code.Text -ceq $one) 'Closing the card discarded the saved binding.'

        $earlierId = ($root.Items | Where-Object { $_.Node.Name -ceq 'earlier' }).Node.Id
        [void]$edit.Invoke($editor, @($earlierId))
        Select-DraftParameter $editor $card 0 'Dimensions' 'Width' '800' 'Габариты.Ширина'
        $two = $one.Replace('CreateBlock(100, 120,', 'CreateBlock(Dimensions_Width_2, 120,')
        Assert ($code.Text -ceq $two -and $preview.Content.Bounds.SizeX -eq 800 -and
            $code.Text.Split([string[]]@('Style.GetParameterValues()'), [StringSplitOptions]::None).Count -eq 2) 'The second body did not reuse the only lookup, or the declaration came after its first use.'
        Click-ModelingButton $undo
        Assert ($code.Text -ceq $one -and [IO.File]::ReadAllText($lua) -ceq $one) 'One undo did not restore only the last literal.'
        Click-ModelingButton $editor.FindName('RedoModelingButton')
        Assert ($code.Text -ceq $two) 'Redo did not restore the second binding.'

        if ($card.IsVisible) { Close-ModelingCard $editor $card }
        Click-ModelingButton $editor.FindName('ModelingTools').FindName('CreatePlacementButton')
        Invoke-ModelingKey (Get-ModelingField $editor $card 0) Escape
        Select-DraftParameter $editor $card 0 'Dimensions' 'OriginX' '0' 'Габариты.Координата X'
        Invoke-ModelingKey (Get-ModelingField $editor $card 0) Enter
        $basisName = $root.SelectedItem.Node.Name
        Assert ($code.Text.Contains('local Dimensions_OriginX = Style.GetParameterValues()["Dimensions"]["OriginX"]') -and
            $code.Text.Contains('Placement3D(Point3D(Dimensions_OriginX, 0, 0)') -and
            (Get-ModelingField $editor $card 0).Text -ceq '=Габариты.Координата X') 'Zero-valued basis origin did not get a named binding.'
        Close-ModelingCard $editor $card
        [void]$edit.Invoke($editor, @($id))
        Select-ModelingPlacement $editor $card $basisName
        Submit-ModelingBody $editor $card
        $bound = $code.Text
        Assert ($bound.Contains("300, 500, $basisName)") -and [IO.File]::ReadAllText($lua) -ceq $bound) 'Body did not bind the named parameterized basis.'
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
        Assert ($code.Text -ceq $bound -and (Get-ModelingField $editor $card 0).Text -ceq '=Габариты.Ширина корпуса' -and
            $preview.Content.Bounds.SizeX -eq 1000 -and $preview.Content.Bounds.X -eq -500) 'The open linked card did not refresh symmetrically.'
        Close-ModelingCard $editor $card
        Assert ($geometry.Content.Bounds.SizeX -eq 1000 -and $geometry.Content.Bounds.X -eq -500) 'The accepted geometry did not refresh symmetrically.'

        Click-ModelingButton $editor.FindName('ModelingTools').FindName('CreateBlockButton')
        Select-DraftParameter $editor $card 2 'Dimensions' 'Width' '1000' 'Габариты.Ширина корпуса'
        Assert ($code.Text -ceq $bound -and $preview.Content.Bounds.SizeZ -eq 1000) 'Binding a draft created a body before Apply.'
        Submit-ModelingBody $editor $card
        Assert ($code.Text -cmatch 'CreateBlock\(100, 100, Dimensions_Width_2\)' -and
            $code.Text.Split([string[]]@($widthLocal), [StringSplitOptions]::None).Count -eq 2) 'Creation did not reuse the previously assigned variable.'

        $parameters.styleParameters = @()
        $jsonCode.Text = $parameters | ConvertTo-Json -Depth 8
        Save-Source $jsonView
        Click-ModelingButton $editor.FindName('ModelingTools').FindName('CreateBlockButton')
        $inputBox = Get-ModelingField $editor $card 0
        [void]$inputBox.Focus()
        Set-ModelingInput $inputBox '=100/2'
        Assert (-not $card.FindName('ParameterCompletion').IsOpen) 'Completion opened with no compatible parameters.'
        Finish-ModelingInput $inputBox
        Assert ($preview.Content.Bounds.SizeX -eq 50) 'An arithmetic formula without parameters did not evaluate.'
        Close-ModelingCard $editor $card
    } finally {
        [IO.File]::WriteAllText($json, $beforeJson)
        [IO.File]::WriteAllText($lua, $beforeLua)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore the template after testing parameter choice.'
    }
}
