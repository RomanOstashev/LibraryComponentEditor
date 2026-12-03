# Loaded by Test-EditorWindow.ps1 in the installed plugin's WPF host.
function Invoke-ParameterButton($button) {
    Assert $button.IsEnabled "Action is disabled: $($button.ToolTip)"
    $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
}

function Invoke-EntryDialog($editor, $button, [scriptblock]$check) {
    Assert $button.IsEnabled "Cannot open the dialog: $($button.ToolTip)"
    Invoke-EditorDialog $editor $button 'LibraryComponentEditor.ParameterEntryWindow' $check
}

function Invoke-DeleteConfirmation($editor, $button, [int]$answer, [string]$title) {
    $owner = [Windows.Interop.WindowInteropHelper]::new($editor).Handle
    $state = @{ Caption = '' }
    $timer = [Windows.Threading.DispatcherTimer]::new()
    $timer.Interval = [TimeSpan]::FromMilliseconds(100)
    $timer.add_Tick({
        $popup = [LceTests.NativeWindow]::GetWindow($owner, 6)
        if ($popup -eq [IntPtr]::Zero -or $popup -eq $owner) { return }
        $reply = [LceTests.NativeWindow]::GetDlgItem($popup, $answer)
        if ($reply -eq [IntPtr]::Zero) { return }
        $caption = [Text.StringBuilder]::new(100)
        [void][LceTests.NativeWindow]::GetWindowText($popup, $caption, $caption.Capacity)
        $state.Caption = $caption.ToString()
        [void][LceTests.NativeWindow]::PostMessage($popup, 0x0111, [IntPtr]$answer, $reply)
    })
    try {
        $timer.Start()
        Invoke-ParameterButton $button
    } finally { $timer.Stop() }
    Assert ($state.Caption -ceq $title) 'Deleting did not show the expected owned confirmation.'
}

function Test-StyleParameterEditing($editor, [string]$json) {
    $tabs = $editor.FindName('InspectorTabs')
    $tabs.SelectedIndex = 1
    $editor.UpdateLayout()
    $view = $editor.FindName('ParameterLists')
    $groups = $view.FindName('GroupList')
    $parameters = $view.FindName('ParameterList')
    $groupBar = $view.FindName('GroupActions')
    $paramBar = $view.FindName('ParameterActionsBar')
    $g = $groupBar.Template.FindName('ActionRow', $groupBar).Children
    $p = $paramBar.Template.FindName('ActionRow', $paramBar).Children
    Assert ($g[0].IsEnabled -and -not $g[1].IsEnabled -and -not $p[0].IsEnabled) 'Incorrect initial action states.'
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
        foreach ($invalid in 'Общие', 'general') {
            $d.FindName('NameInput').Text = $invalid
            Assert (-not $d.FindName('SaveButton').IsEnabled -and $d.FindName('NameOutline').BorderBrush.Color -eq
                [Windows.Media.Colors]::Firebrick) 'Invalid or duplicate group identifier was accepted.'
        }
        $d.FindName('NameInput').Text = 'Dimensions'
        Invoke-ParameterButton $d.FindName('SaveButton')
    }
    Assert (($groups.Items.Text -join '|') -ceq 'Габариты|Общие' -and $groups.SelectedItem.Name -ceq 'Dimensions' -and
        $parameters.Items.Count -eq 0 -and $p[0].IsEnabled -and -not $p[2].IsEnabled) 'Group ordering, selection or filtering failed.'

    $cases = [ordered]@{
        Integer = 'Целое'; Real = 'Доля'; String = 'Подпись'; CoreEnum = 'Система'; UserEnum = 'Форма'
        Length = 'Длина'; Angle = 'Угол'; Id = 'Материал'; Boolean = 'Флаг'
    }
    foreach ($kind in $cases.Keys) {
        Invoke-EntryDialog $editor $p[0] {
            param($d)
            $save = $d.FindName('SaveButton')
            $types = $d.FindName('TypeInput')
            Assert ($d.Title -ceq 'Параметр' -and $types.Items.Count -eq 9 -and -not $save.IsEnabled) 'Expected nine parameter types.'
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
                $default.Text = '6'
                Assert (-not $save.IsEnabled) 'An out-of-range default was accepted.'
                $default.Text = '2,5'
                if ($kind -eq 'Integer') {
                    Assert (-not $save.IsEnabled) 'Integer accepted a fraction.'
                    $default.Text = '2'
                }
                $unit = @{ Length = 'мм'; Angle = '°' }[$kind]
                Assert ($d.FindName('MinUnit').Text -ceq [string]$unit -and $d.FindName('MaxUnit').Text -ceq [string]$unit) 'Incorrect range units.'
            }
            switch ($kind) {
                String { $default.Text = 'строка' }
                Boolean { $choice.SelectedValue = 'false' }
                Id {
                    $d.FindName('IdInput').Text = 'bad'
                    Assert (-not $save.IsEnabled) 'Invalid GUID accepted.'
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
                    foreach ($i in 0..1) {
                        Invoke-ParameterButton $d.FindName('AddOptionButton')
                        $d.UpdateLayout()
                        $cell = $items.ItemContainerGenerator.ContainerFromIndex($i)
                        $keyBox = $cell.ContentTemplate.FindName('OptionKey', $cell)
                        $keyBox.Text = 'Round'
                        $cell.ContentTemplate.FindName('OptionText', $cell).Text = @('Круг', 'Квадрат')[$i]
                    }
                    $choice.SelectedIndex = 0
                    Assert (-not $save.IsEnabled -and $items.Items[0].DuplicateKey -and $items.Items[1].DuplicateKey -and
                        $cell.ContentTemplate.FindName('KeyOutline', $cell).BorderBrush.Color -eq [Windows.Media.Colors]::Firebrick) 'Duplicate enum keys were not marked.'
                    $keyBox.Text = 'Square'
                }
            }
            Invoke-ParameterButton $save
        }
        $doc = & $read
        $saved = ($doc.styleParameters | Where-Object name -ceq Dimensions).params | Where-Object name -ceq ($kind + 'Value')
        Assert ($saved.type -ceq $kind -and $saved.text -ceq $cases[$kind]) "Failed to write $kind to the selected group."
        switch ($kind) {
            Integer { Assert ($saved.default -eq 2 -and $saved.default -isnot [string]) 'Expected a JSON integer.' }
            { $_ -in 'Real','Length','Angle' } {
                Assert ($saved.default -eq 2.5 -and $saved.default -isnot [string] -and $saved.min -eq 0 -and $saved.max -eq 5) 'Expected JSON numbers and bounds.'
            }
            Boolean { Assert ($saved.default -is [bool] -and -not $saved.default) 'Expected JSON false.' }
            Id { Assert ($saved.entityTypeId -eq '0abcb18f-0aaf-4509-bf89-5c5fad9d5d8b' -and 'default' -notin $saved.psobject.Properties.Name) 'Incorrect Id schema.' }
            CoreEnum { Assert ('coreEnumType' -cin $saved.psobject.Properties.Name -and $saved.coreEnumType -ceq 'PipeThreadSize' -and $saved.default -ceq 'D0_50') 'Incorrect CoreEnum schema.' }
            UserEnum { Assert ($saved.items.Count -eq 2 -and ($saved.items.key -join '|') -ceq 'Round|Square' -and $saved.default -ceq 'Round') 'Incorrect UserEnum schema.' }
            String { Assert ($saved.default -ceq 'строка') 'Incorrect String default.' }
        }
    }
    Assert (($parameters.Items.Text -join '|') -ceq 'Длина|Доля|Материал|Подпись|Система|Угол|Флаг|Форма|Целое') 'Parameter names are not sorted in Russian.'
    $doc = & $read
    $existing = ($doc.styleParameters | Where-Object name -ceq Dimensions).params
    $shape = $existing | Where-Object type -ceq UserEnum
    $shape.items[0] | Add-Member -NotePropertyName 'custom field' -NotePropertyValue 'keep'
    $core = $existing | Where-Object type -ceq CoreEnum
    $core.psobject.Properties.Remove('coreEnumType')
    $core | Add-Member -NotePropertyName 'CoreEnumType' -NotePropertyValue 'PipeThreadSize'
    [IO.File]::WriteAllText($json, ($doc | ConvertTo-Json -Depth 12))

    $groups.SelectedItem = $groups.Items | Where-Object Name -ceq General
    Assert ($parameters.Items.Count -eq 0) 'Switching groups retained parameters of the previous group.'
    $before = [IO.File]::ReadAllText($json)
    Invoke-EntryDialog $editor $p[0] {
        param($d)
        $d.FindName('NameInput').Text = 'LengthValue'
        $d.FindName('DisplayNameInput').Text = 'Повтор'
        $d.FindName('TypeInput').SelectedValue = 'String'
        $d.FindName('DefaultInput').Text = 'x'
        Assert (-not $d.FindName('SaveButton').IsEnabled -and $d.FindName('NameOutline').BorderBrush.Color -eq
            [Windows.Media.Colors]::Firebrick) 'Parameter identifiers must be unique across groups.'
        $d.Close()
    }
    Assert ([IO.File]::ReadAllText($json) -ceq $before) 'Cancel wrote to the file.'
    $groups.SelectedItem = $groups.Items | Where-Object Name -ceq Dimensions
    $parameters.SelectedItem = $parameters.Items | Where-Object Name -ceq LengthValue
    Invoke-ParameterButton $p[1]
    Invoke-ParameterButton $p[1]
    Assert ($parameters.SelectedItem.Name -ceq 'LengthValue (3)') 'Copying a copy did not allocate the next free suffix.'
    Invoke-EntryDialog $editor $p[2] {
        param($d)
        Assert ($d.FindName('TypeInput').SelectedValue -ceq 'Length' -and $d.FindName('DefaultInput').Text -ceq '2.5') 'Edit did not load the saved parameter.'
        $d.FindName('NameInput').Text = 'IntegerValue'
        Assert (-not $d.FindName('SaveButton').IsEnabled) 'Edit accepted another parameter name.'
        $d.FindName('NameInput').Text = 'Note'
        $d.FindName('TypeInput').SelectedValue = 'String'
        $d.FindName('UseDefault').IsChecked = $false
        Invoke-ParameterButton $d.FindName('SaveButton')
    }
    $edited = ((& $read).styleParameters | Where-Object name -ceq Dimensions).params | Where-Object name -ceq Note
    Assert ($edited.type -ceq 'String' -and 'min' -notin $edited.psobject.Properties.Name -and 'max' -notin $edited.psobject.Properties.Name -and
        'default' -notin $edited.psobject.Properties.Name) 'Changing type retained irrelevant keys.'

    Invoke-ParameterButton $g[1]
    $doc = & $read
    $clone = $doc.styleParameters | Where-Object name -ceq 'Dimensions (2)'
    $allNames = @($doc.styleParameters | ForEach-Object { $_.params } | ForEach-Object { $_.name })
    Assert ($clone.params.Count -eq 11 -and $clone.params[0].name -ceq 'IntegerValue (2)' -and
        ($allNames | Select-Object -Unique).Count -eq $allNames.Count) 'A group copy must retain its children with unique names.'

    Invoke-EntryDialog $editor $g[2] {
        param($d)
        Assert ($d.FindName('NameInput').Text -ceq 'Dimensions (2)' -and $d.FindName('DisplayNameInput').Text -ceq 'Габариты') 'Group edit was not prefilled.'
        $d.FindName('NameInput').Text = 'General'
        Assert (-not $d.FindName('SaveButton').IsEnabled) 'Group edit accepted another group name.'
        $d.FindName('NameInput').Text = 'Spare'
        $d.FindName('DisplayNameInput').Text = 'Запас'
        Invoke-ParameterButton $d.FindName('SaveButton')
    }
    $before = [IO.File]::ReadAllText($json)
    Invoke-DeleteConfirmation $editor $p[3] 7 'Удаление параметра'
    Assert ([IO.File]::ReadAllText($json) -ceq $before) 'Declining a parameter deletion wrote to the file.'
    Invoke-DeleteConfirmation $editor $p[3] 6 'Удаление параметра'
    Assert ($parameters.Items.Count -eq 10 -and ((& $read).styleParameters | Where-Object name -ceq Spare).params.Count -eq 10) 'Deleting a parameter failed.'
    $before = [IO.File]::ReadAllText($json)
    Invoke-DeleteConfirmation $editor $g[3] 7 'Удаление группы'
    Assert ([IO.File]::ReadAllText($json) -ceq $before) 'Declining a group deletion wrote to the file.'
    Invoke-DeleteConfirmation $editor $g[3] 6 'Удаление группы'
    $doc = & $read
    Assert ($doc.styleParameters.Count -eq 2 -and ($doc.styleParameters | Where-Object name -ceq Dimensions).params.Count -eq 11 -and
        $doc.ports[0].required -and $doc.'extra key'[0] -ceq 'keep') 'Deleting a group damaged another group, port or extension field.'

    $groups.SelectedItem = $groups.Items | Where-Object Name -ceq Dimensions
    $parameters.SelectedItem = $parameters.Items | Where-Object Name -ceq UserEnumValue
    Invoke-EntryDialog $editor $p[2] {
        param($d)
        $items = $d.FindName('EnumItems')
        Assert ($items.Items.Count -eq 2 -and $d.FindName('DefaultChoice').SelectedValue -ceq 'Round') 'UserEnum edit lost the default.'
        $d.UpdateLayout()
        $cell = $items.ItemContainerGenerator.ContainerFromIndex(1)
        Invoke-ParameterButton $cell.ContentTemplate.FindName('RemoveOptionButton', $cell)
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
    Assert ($shape.items.Count -eq 1 -and $shape.items[0].'custom field' -ceq 'keep' -and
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
