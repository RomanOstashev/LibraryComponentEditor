# Loaded by Test-EditorWindow.ps1 in the installed plugin's WPF host.
function Invoke-ParameterButton($button) {
    Assert $button.IsEnabled "Action is disabled: $($button.ToolTip)"
    $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
}

function Get-TableCell($column, $item) {
    $visual = $column.GetCellContent($item)
    while ($visual -and $visual -isnot [Windows.Controls.DataGridCell]) {
        $visual = [Windows.Media.VisualTreeHelper]::GetParent($visual)
    }
    Assert $visual 'Missing table cell.'
    return $visual
}

function Edit-EnumCell($dialog, $table, [int]$rowIndex, [int]$columnIndex) {
    [void]$table.CommitEdit([Windows.Controls.DataGridEditingUnit]::Row, $true)
    $item = $table.Items[$rowIndex]
    $column = $table.Columns[$columnIndex]
    $table.ScrollIntoView($item, $column)
    $dialog.UpdateLayout()
    $table.CurrentCell = [Windows.Controls.DataGridCellInfo]::new($item, $column)
    Assert ($table.BeginEdit()) "Could not edit enum cell $rowIndex/$columnIndex."
    $dialog.UpdateLayout()
    $input = $column.GetCellContent($item)
    Assert ($input -is [Windows.Controls.TextBox]) 'No text editor in the enum cell.'
    return $input
}

function Invoke-EntryDialog($editor, $button, [scriptblock]$check) {
    Assert $button.IsEnabled "Cannot open the dialog: $($button.ToolTip)"
    Invoke-EditorDialog $editor $button 'LibraryComponentEditor.ParameterEntryWindow' $check
}

function Invoke-DeleteConfirmation($editor, $button, [bool]$confirm, [string]$title) {
    Invoke-EditorDialog $editor $button 'LibraryComponentEditor.ConfirmationWindow' {
        param($dialog)
        $cancel = $dialog.FindName('CancelButton')
        Assert-LceLogo $dialog
        Assert ($dialog.Title -ceq $title -and $dialog.Background.Color -eq $editor.Background.Color -and
            $dialog.FindName('MessageText').Text -and $cancel.IsDefault -and $cancel.IsCancel) 'Incorrect WPF confirmation.'
        $accept = $dialog.FindName('ConfirmButton')
        Assert ($accept.Content -ceq 'Удалить') 'Delete confirmation has the wrong action.'
        if ($confirm) {
            Invoke-ParameterButton $accept
            Assert ($dialog.DialogResult -eq $true) 'Delete did not confirm the dialog.'
        } else {
            # Run OnClick as the keyboard does so the IsCancel command also executes.
            $click = $cancel.GetType().GetMethod('OnClick', [Reflection.BindingFlags]'Instance, NonPublic')
            [void]$click.Invoke($cancel, $null)
            Assert ($dialog.DialogResult -eq $false) 'Cancel did not dismiss the confirmation.'
        }
    }
}

function Test-StyleParameterEditing($editor, [string]$json) {
    $tabs = $editor.FindName('InspectorTabs')
    [void]$tabs.Items[1].Focus()
    $tabs.SelectedIndex = 1
    $editor.UpdateLayout()
    $view = $editor.FindName('ParameterLists')
    $groups = $view.FindName('GroupList')
    $parameters = $view.FindName('ParameterList')
    $groupBar = $view.FindName('GroupActions')
    $paramBar = $view.FindName('ParameterActionsBar')
    $g = $groupBar.Template.FindName('ActionRow', $groupBar).Children
    $p = $paramBar.Template.FindName('ActionRow', $paramBar).Children
    Assert ($g[0].IsEnabled -and -not $g[0].IsKeyboardFocused -and -not $p[0].IsEnabled -and
        @($g | Where-Object IsVisible).Count -eq 1 -and @($p | Where-Object IsVisible).Count -eq 1) 'Incorrect actions or initial focus for empty lists.'
    Assert (($g.ToolTip -join '|') -ceq 'Создать группу параметров|Дублировать группу параметров|Редактировать группу параметров|Удалить группу параметров' -and
        ($p.ToolTip -join '|') -ceq 'Создать параметр|Дублировать параметр|Редактировать параметр|Удалить параметр') 'Missing contextual tooltips.'

    $read = { [IO.File]::ReadAllText($json) | ConvertFrom-Json }
    $doc = & $read
    $doc.ports = @([pscustomobject]@{ name = 'In'; required = $true })
    $doc | Add-Member -NotePropertyName 'extra key' -NotePropertyValue @('keep')
    [IO.File]::WriteAllText($json, ($doc | ConvertTo-Json -Depth 12))

    Invoke-EntryDialog $editor $g[0] {
        param($d)
        Assert ($d.Title -ceq 'Группа параметров' -and -not $d.FindName('SaveButton').IsEnabled -and
            -not $d.FindName('ParameterFields').IsVisible) 'The group dialog did not open empty.'
        $d.FindName('NameInput').Text = 'General'
        $d.FindName('DisplayNameInput').Text = 'Общие'
        Invoke-ParameterButton $d.FindName('SaveButton')
    }
    Invoke-EntryDialog $editor $g[0] {
        param($d)
        $d.FindName('DisplayNameInput').Text = 'Габариты'
        foreach ($invalid in 'Общие', 'General', 'Bad Name') {
            $d.FindName('NameInput').Text = $invalid
            Assert (-not $d.FindName('SaveButton').IsEnabled -and $d.FindName('NameOutline').BorderBrush.Color -eq
                [Windows.Media.Colors]::Firebrick) 'Invalid or duplicate group identifier was accepted.'
        }
        $d.FindName('NameInput').Text = 'general'
        $d.FindName('DisplayNameInput').Text = 'Дополнительные'
        Invoke-ParameterButton $d.FindName('SaveButton')
    }
    Assert ((($groups.Items | ForEach-Object Name) -join '|') -ceq 'general|General') 'Group names should preserve and distinguish case.'
    Invoke-EntryDialog $editor $g[2] {
        param($d)
        $d.FindName('DisplayNameInput').Text = 'Дополнительные параметры'
        Invoke-ParameterButton $d.FindName('SaveButton')
        Assert ($d.DialogResult -eq $true) "Editing an empty group failed. $($d.FindName('ErrorText').Text)"
    }
    Invoke-DeleteConfirmation $editor $g[3] $true 'Удаление группы'
    Assert ($groups.Items.Count -eq 1) "Deleting an empty group failed. $($view.FindName('StatusText').Text)"
    Invoke-EntryDialog $editor $g[0] {
        param($d)
        $d.FindName('NameInput').Text = 'Dimensions'
        $d.FindName('DisplayNameInput').Text = 'Габариты'
        Invoke-ParameterButton $d.FindName('SaveButton')
    }
    $editor.UpdateLayout()
    Assert (($groups.Items.Text -join '|') -ceq 'Габариты|Общие' -and $groups.SelectedItem.Name -ceq 'Dimensions' -and
        $parameters.Items.Count -eq 0 -and $p[0].IsEnabled -and -not $p[2].IsVisible -and
        @($g | Where-Object IsVisible).Count -eq 4) "Groups=$($groups.Items.Text -join '|') Selected=$($groups.SelectedItem.Name) GroupActions=$($g.Visibility -join '|') Parameters=$($parameters.Items.Count) ParameterActions=$($p.Visibility -join '|') AddEnabled=$($p[0].IsEnabled)"

    $cases = [ordered]@{
        Integer = 'Целое'; Real = 'Доля'; String = 'Подпись'; CoreEnum = 'Система'; UserEnum = 'Форма'
        Length = 'Длина'; Angle = 'Угол'; Id = 'Материал'; Boolean = 'Флаг'
    }
    foreach ($kind in $cases.Keys) {
        Invoke-EntryDialog $editor $p[0] {
            param($d)
            $save = $d.FindName('SaveButton')
            $types = $d.FindName('TypeInput')
            Assert ($d.Title -ceq 'Параметр' -and $types.Items.Count -eq 9 -and -not $save.IsEnabled -and
                -not $d.FindName('UseDefault')) 'Expected nine parameter types and a required default.'
            $d.FindName('NameInput').Text = $kind + 'Value'
            $d.FindName('DisplayNameInput').Text = $cases[$kind]
            $types.SelectedValue = $kind
            $d.UpdateLayout()
            $default = $d.FindName('DefaultInput')
            $choice = $d.FindName('DefaultChoice')
            $numeric = $kind -in 'Integer', 'Real', 'Length', 'Angle'
            $expected = @{ RangeRows = $numeric; CoreRow = $kind -eq 'CoreEnum'; ItemsRow = $kind -eq 'UserEnum'
                DefaultRow = $kind -ne 'Id'; IdRow = $kind -eq 'Id' }
            foreach ($row in $expected.Keys) {
                $field = $d.FindName($row)
                Assert ($field.IsVisible -eq $expected[$row]) "$kind, $row is $($field.Visibility), selected type is $($types.SelectedValue)."
            }
            if ($numeric) {
                $d.FindName('MinInput').Text = '0'
                $d.FindName('MaxInput').Text = '5'
                Assert (-not $save.IsEnabled) 'An empty default was accepted.'
                $d.UpdateLayout()
                $height = $d.ActualHeight
                $default.Text = '6'
                $d.UpdateLayout()
                Assert (-not $save.IsEnabled -and $d.FindName('DefaultOutline').BorderBrush.Color -eq [Windows.Media.Colors]::Firebrick) 'An out-of-range default was not highlighted.'
                Assert ($d.ActualHeight -gt $height -and $d.FindName('FieldsScroll').ComputedVerticalScrollBarVisibility -ne 'Visible') 'The warning did not grow the dialog to fit its fields.'
                $d.FindName('MaxInput').Text = 'wrong'
                Assert ($d.FindName('MaxOutline').BorderBrush.Color -eq [Windows.Media.Colors]::Firebrick) 'The invalid maximum was not highlighted.'
                $d.FindName('MaxInput').Text = '-1'
                Assert ($d.FindName('MinOutline').BorderBrush.Color -eq [Windows.Media.Colors]::Firebrick) 'Reversed bounds were not highlighted.'
                $d.FindName('MaxInput').Text = '5'
                $default.Text = '2,5'
                if ($kind -eq 'Integer') {
                    Assert (-not $save.IsEnabled) 'Integer accepted a fraction.'
                    $default.Text = '2'
                }
                if ($kind -eq 'Real') { $default.Text = '2' }
                $unit = @{ Length = 'мм'; Angle = '°' }[$kind]
                foreach ($name in 'MinUnit', 'MaxUnit', 'DefaultUnit') {
                    $hint = $d.FindName($name)
                    Assert ($hint.Text -ceq [string]$unit -and $hint.Foreground.Color -eq [Windows.Media.Colors]::Gray) 'Incorrect numeric unit hint.'
                }
            }
            switch ($kind) {
                String { $default.Text = 'строка' }
                Boolean { Assert ($choice.SelectedValue -ceq 'false') 'Boolean must start at No.' }
                Id {
                    $d.FindName('IdInput').Text = 'bad'
                    Assert (-not $save.IsEnabled -and $d.FindName('IdOutline').BorderBrush.Color -eq [Windows.Media.Colors]::Firebrick) 'Invalid GUID accepted.'
                    $d.FindName('IdInput').Text = '0abcb18f-0aaf-4509-bf89-5c5fad9d5d8b'
                }
                CoreEnum {
                    $core = $d.FindName('CoreInput')
                    Assert ($core.Items.Count -eq 5) 'Missing system enumerations.'
                    foreach ($key in 'PipeConnectorType', 'DuctConnectorType', 'PipeThreadSize', 'CoordinateSystem2D', 'CoordinateSystem3D') {
                        $core.SelectedItem = $key
                        Assert ($choice.Items.Count -gt 1) "Missing members for $key."
                    }
                    $core.SelectedItem = 'PipeThreadSize'
                    $choice.SelectedValue = 'D0_50'
                }
                UserEnum {
                    $items = $d.FindName('EnumItems')
                    $add = $d.FindName('AddOptionButton')
                    $remove = $d.FindName('RemoveOptionButton')
                    Assert (($items.Columns.Header -join '|') -ceq 'Имя|Наименование' -and
                        $add.ToolTip -ceq 'Добавить вариант' -and $add.Content.Width -eq 24 -and
                        $add.Content.Source.ToString().EndsWith('/ModelFilter/Add.png')) 'Missing enum table columns or Add action.'
                    Assert (-not $remove.IsVisible -and -not $remove.IsEnabled) 'Remove was offered without a selected enum row.'
                    foreach ($i in 0..1) {
                        Invoke-ParameterButton $add
                        (Edit-EnumCell $d $items $i 1).Text = @('Круг', 'Квадрат')[$i]
                        $keyBox = Edit-EnumCell $d $items $i 0
                        $cell = Get-TableCell $items.Columns[0] $items.Items[$i]
                        if ($i -eq 0) {
                            Assert ($choice.SelectedIndex -eq 0 -and -not $save.IsEnabled) 'The first option was not selected automatically.'
                            foreach ($invalid in 'Круг', '1Round', 'Round Shape', 'Round(1)') {
                                $keyBox.Text = $invalid
                                Assert (-not $save.IsEnabled -and $d.FindName('ErrorText').Text -and
                                    $cell.BorderBrush.Color -eq [Windows.Media.Colors]::Firebrick) "Invalid enum key accepted: $invalid."
                            }
                        }
                        $keyBox.Text = 'Round'
                        Assert ($items.SelectedIndex -eq $i -and $remove.IsVisible -and $remove.IsEnabled -and
                            $remove.ToolTip -ceq 'Удалить вариант' -and $remove.Content.Width -eq 24 -and
                            $remove.Content.Source.ToString().EndsWith('/ModelFilter/Delete.png')) 'Missing enum toolbar Delete action for the selected row.'
                    }
                    Assert ($choice.SelectedIndex -eq 0 -and $choice.SelectedItem.Key -ceq 'Round') 'Adding an option changed the automatic default.'
                    Assert (-not $save.IsEnabled -and $items.Items[0].IsKeyInvalid -and $items.Items[1].IsKeyInvalid -and
                        $cell.BorderBrush.Color -eq [Windows.Media.Colors]::Firebrick) 'Duplicate enum keys were not marked.'
                    $keyBox.Text = 'Square'
                    Assert (-not $items.Items[0].IsKeyInvalid -and -not $items.Items[1].IsKeyInvalid) 'Corrected enum keys are still marked as invalid.'
                    $choice.SelectedIndex = 1
                    foreach ($i in 3..10) { Invoke-ParameterButton $add }
                    $d.UpdateLayout()
                    $tableScroll = $items.Template.FindName('DG_ScrollViewer', $items)
                    Assert ($items.Items.Count -eq 10 -and $tableScroll.ComputedVerticalScrollBarVisibility -ne 'Visible') 'Ten enum rows did not fit the table.'
                    Invoke-ParameterButton $add
                    $d.UpdateLayout()
                    Assert ($items.Items.Count -eq 11 -and $items.ActualHeight -le 268 -and
                        $tableScroll.ComputedVerticalScrollBarVisibility -eq 'Visible' -and $tableScroll.ScrollableHeight -gt 0) 'The eleventh enum row did not make the table scroll.'
                    foreach ($i in 10..2) {
                        $items.SelectedIndex = $i
                        Invoke-ParameterButton $remove
                    }
                    Assert ($items.Items.Count -eq 2 -and $choice.SelectedItem.Key -ceq 'Square') 'Removing an added row changed the chosen default.'

                    $scroll = $d.FindName('FieldsScroll')
                    $scroll.MaxHeight = 120
                    $d.UpdateLayout()
                    $bar = $scroll.Template.FindName('PART_VerticalScrollBar', $scroll)
                    $rail = $bar.Template.FindName('ScrollRail', $bar)
                    Assert ($bar.IsVisible -and $rail -and [Math]::Abs($bar.ActualWidth - 12) -lt 1) "Scrollbar visible=$($bar.IsVisible) rail=$([bool]$rail) width=$($bar.ActualWidth) viewport=$($scroll.ViewportHeight) extent=$($scroll.ExtentHeight)."
                    $scroll.ScrollToBottom()
                    $d.UpdateLayout()
                    Assert ($scroll.VerticalOffset -gt 0) 'The parameter dialog cannot scroll an overflowing form.'
                    $scroll.ClearValue([Windows.FrameworkElement]::MaxHeightProperty)
                }
            }
            Invoke-ParameterButton $save
        }
        $doc = & $read
        $saved = ($doc.styleParameters | Where-Object name -ceq Dimensions).params | Where-Object name -ceq ($kind + 'Value')
        Assert ($saved.type -ceq $kind -and $saved.text -ceq $cases[$kind]) "Failed to write $kind to the selected group."
        switch ($kind) {
            Integer { Assert ($saved.default -eq 2 -and $saved.default -isnot [string]) 'Expected a JSON integer.' }
            Real {
                Assert ($saved.default -eq 2 -and $saved.default -isnot [string] -and
                    [IO.File]::ReadAllText($json) -match '"default"\s*:\s*2\.0\s*,') 'Expected a fractional JSON representation for a whole Real.'
            }
            { $_ -in 'Length','Angle' } {
                Assert ($saved.default -eq 2.5 -and $saved.default -isnot [string] -and $saved.min -eq 0 -and $saved.max -eq 5) 'Expected JSON numbers and bounds.'
            }
            Boolean { Assert ($saved.default -is [bool] -and -not $saved.default) 'Expected JSON false.' }
            Id { Assert ($saved.entityTypeId -eq '0abcb18f-0aaf-4509-bf89-5c5fad9d5d8b' -and 'default' -notin $saved.psobject.Properties.Name) 'Incorrect Id schema.' }
            CoreEnum { Assert ('coreEnumType' -cin $saved.psobject.Properties.Name -and $saved.coreEnumType -ceq 'PipeThreadSize' -and $saved.default -ceq 'D0_50') 'Incorrect CoreEnum schema.' }
            UserEnum { Assert ($saved.items.Count -eq 2 -and ($saved.items.key -join '|') -ceq 'Round|Square' -and $saved.default -ceq 'Square') 'Incorrect UserEnum schema.' }
            String { Assert ($saved.default -ceq 'строка') 'Incorrect String default.' }
        }
    }
    Assert (($parameters.Items.Text -join '|') -ceq 'Длина|Доля|Материал|Подпись|Система|Угол|Флаг|Форма|Целое') 'Parameter names are not sorted in Russian.'
    Assert (@($p | Where-Object IsVisible).Count -eq 4) 'Parameter actions did not appear when the list filled.'
    $doc = & $read
    $existing = ($doc.styleParameters | Where-Object name -ceq Dimensions).params
    $shape = $existing | Where-Object type -ceq UserEnum
    $shape.items[0] | Add-Member -NotePropertyName 'custom field' -NotePropertyValue 'keep'
    $core = $existing | Where-Object type -ceq CoreEnum
    $core.psobject.Properties.Remove('coreEnumType')
    $core | Add-Member -NotePropertyName 'CoreEnumType' -NotePropertyValue 'PipeThreadSize'
    [IO.File]::WriteAllText($json, ($doc | ConvertTo-Json -Depth 12))

    $groups.SelectedItem = $groups.Items | Where-Object Name -ceq General
    Assert ($parameters.Items.Count -eq 0 -and @($p | Where-Object IsVisible).Count -eq 1) 'Switching to an empty group retained parameters or their actions.'
    $before = [IO.File]::ReadAllText($json)
    Invoke-EntryDialog $editor $p[0] {
        param($d)
        $d.FindName('NameInput').Text = 'LengthValue'
        $d.FindName('DisplayNameInput').Text = 'Повтор'
        $d.FindName('TypeInput').SelectedValue = 'String'
        $d.FindName('DefaultInput').Text = 'x'
        Assert (-not $d.FindName('SaveButton').IsEnabled -and $d.FindName('NameOutline').BorderBrush.Color -eq
            [Windows.Media.Colors]::Firebrick) 'Parameter identifiers must be unique across groups.'
        $d.FindName('NameInput').Text = 'lengthValue'
        Assert $d.FindName('SaveButton').IsEnabled 'Parameter identifiers should distinguish case.'
        $d.Close()
    }
    Assert ([IO.File]::ReadAllText($json) -ceq $before) 'Cancel wrote to the file.'
    $groups.SelectedItem = $groups.Items | Where-Object Name -ceq Dimensions
    $parameters.SelectedItem = $parameters.Items | Where-Object Name -ceq LengthValue
    Invoke-ParameterButton $p[1]
    Assert ($parameters.SelectedItem.Name -ceq 'LengthValue(1)' -and $parameters.SelectedItem.Text -ceq 'Длина (1)') 'Copy number one was not appended to the name and label.'
    Invoke-ParameterButton $p[1]
    Assert ($parameters.SelectedItem.Name -ceq 'LengthValue(2)' -and $parameters.SelectedItem.Text -ceq 'Длина (2)') 'Copying a copy did not allocate the next free suffix.'
    Invoke-EntryDialog $editor $p[2] {
        param($d)
        Assert ($d.FindName('TypeInput').SelectedValue -ceq 'Length' -and $d.FindName('DefaultInput').Text -ceq '2.5') 'Edit did not load the saved parameter.'
        $d.FindName('NameInput').Text = 'IntegerValue'
        Assert (-not $d.FindName('SaveButton').IsEnabled) 'Edit accepted another parameter name.'
        $d.FindName('NameInput').Text = 'Note'
        $d.FindName('TypeInput').SelectedValue = 'String'
        $d.FindName('DefaultInput').Text = ''
        Assert (-not $d.FindName('SaveButton').IsEnabled) 'A blank String default was accepted.'
        $d.FindName('DefaultInput').Text = 'Заметка'
        Invoke-ParameterButton $d.FindName('SaveButton')
    }
    $edited = ((& $read).styleParameters | Where-Object name -ceq Dimensions).params | Where-Object name -ceq Note
    Assert ($edited.type -ceq 'String' -and 'min' -notin $edited.psobject.Properties.Name -and 'max' -notin $edited.psobject.Properties.Name -and
        $edited.default -ceq 'Заметка') 'Changing type did not write the required default or clear irrelevant keys.'

    Invoke-ParameterButton $g[1]
    $doc = & $read
    $clone = $doc.styleParameters | Where-Object name -ceq 'Dimensions(1)'
    $allNames = @($doc.styleParameters | ForEach-Object { $_.params } | ForEach-Object { $_.name })
    Assert ($clone.text -ceq 'Габариты (1)' -and $clone.params.Count -eq 11 -and $clone.params[0].name -ceq 'IntegerValue(1)' -and
        ($allNames | Select-Object -Unique).Count -eq $allNames.Count) 'A group copy must retain its children with unique names.'

    Invoke-EntryDialog $editor $g[2] {
        param($d)
        Assert ($d.FindName('NameInput').Text -ceq 'Dimensions(1)' -and $d.FindName('DisplayNameInput').Text -ceq 'Габариты (1)') 'Group edit was not prefilled.'
        $d.FindName('NameInput').Text = 'General'
        Assert (-not $d.FindName('SaveButton').IsEnabled) 'Group edit accepted another group name.'
        $d.FindName('NameInput').Text = 'Spare'
        $d.FindName('DisplayNameInput').Text = 'Запас'
        Invoke-ParameterButton $d.FindName('SaveButton')
    }
    $before = [IO.File]::ReadAllText($json)
    Invoke-DeleteConfirmation $editor $p[3] $false 'Удаление параметра'
    Assert ([IO.File]::ReadAllText($json) -ceq $before) 'Declining a parameter deletion wrote to the file.'
    Invoke-DeleteConfirmation $editor $p[3] $true 'Удаление параметра'
    Assert ($parameters.Items.Count -eq 10 -and ((& $read).styleParameters | Where-Object name -ceq Spare).params.Count -eq 10) 'Deleting a parameter failed.'
    $before = [IO.File]::ReadAllText($json)
    Invoke-DeleteConfirmation $editor $g[3] $false 'Удаление группы'
    Assert ([IO.File]::ReadAllText($json) -ceq $before) 'Declining a group deletion wrote to the file.'
    Invoke-DeleteConfirmation $editor $g[3] $true 'Удаление группы'
    $doc = & $read
    Assert ($doc.styleParameters.Count -eq 2 -and ($doc.styleParameters | Where-Object name -ceq Dimensions).params.Count -eq 11 -and
        $doc.ports[0].required -and $doc.'extra key'[0] -ceq 'keep') 'Deleting a group damaged another group, port or extension field.'

    $groups.SelectedItem = $groups.Items | Where-Object Name -ceq Dimensions
    $parameters.SelectedItem = $parameters.Items | Where-Object Name -ceq UserEnumValue
    Invoke-EntryDialog $editor $p[2] {
        param($d)
        $items = $d.FindName('EnumItems')
        $choice = $d.FindName('DefaultChoice')
        Assert ($items.Items.Count -eq 2 -and $choice.SelectedValue -ceq 'Square') 'UserEnum edit lost the default.'
        $items.SelectedIndex = 1
        Invoke-ParameterButton $d.FindName('RemoveOptionButton')
        Assert ($choice.SelectedItem.Key -ceq 'Round') 'Deleting the chosen default did not select the first remaining option.'
        Invoke-ParameterButton $d.FindName('SaveButton')
    }
    $parameters.SelectedItem = $parameters.Items | Where-Object Name -ceq CoreEnumValue
    Invoke-EntryDialog $editor $p[2] {
        param($d)
        Assert ($d.FindName('CoreInput').SelectedItem -ceq 'PipeThreadSize' -and
            $d.FindName('DefaultChoice').SelectedValue -ceq 'D0_50') 'A pre-existing CoreEnum did not round-trip.'
        Invoke-ParameterButton $d.FindName('SaveButton')
    }
    $existing = ((& $read).styleParameters | Where-Object name -ceq Dimensions).params
    $shape = $existing | Where-Object type -ceq UserEnum
    $core = $existing | Where-Object type -ceq CoreEnum
    Assert ($shape.items.Count -eq 1 -and $shape.default -ceq 'Round' -and $shape.items[0].'custom field' -ceq 'keep' -and
        ($core.psobject.Properties.Name -ccontains 'coreEnumType') -and ($core.psobject.Properties.Name -cnotcontains 'CoreEnumType')) 'Editing existing enums damaged their data.'

    $before = [IO.File]::ReadAllText($json)
    Invoke-EntryDialog $editor $g[2] {
        param($d)
        $d.FindName('DisplayNameInput').Text = 'Повторная запись'
        $lock = [IO.File]::Open($json, 'Open', 'Read', 'Read')
        try {
            Invoke-ParameterButton $d.FindName('SaveButton')
            Assert ($d.IsVisible -and $d.FindName('ErrorText').Text -and [IO.File]::ReadAllText($json) -ceq $before) 'A failed write lost data or closed the form.'
        } finally { $lock.Dispose() }
        Invoke-ParameterButton $d.FindName('SaveButton')
    }
    Assert ($groups.SelectedItem.Text -ceq 'Повторная запись') 'Retry after releasing the file did not commit.'
    $tabs.SelectedIndex = 0
    $editor.UpdateLayout()
}
