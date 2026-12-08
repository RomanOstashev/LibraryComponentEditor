# Loaded by Test-EditorWindow.ps1 in the installed plugin's WPF host.
function Get-CategoryControl($dialog, [int]$index, [string]$name) {
    $table = $dialog.FindName('CategoryRows')
    $column = $table.Columns[0]
    $item = $table.Items[$index]
    $table.ScrollIntoView($item, $column)
    $dialog.UpdateLayout()
    $presenter = $column.GetCellContent($item)
    return $presenter.ContentTemplate.FindName($name, $presenter)
}

function Test-StylePortEditing($editor, [string]$json) {
    $tabs = $editor.FindName('InspectorTabs')
    $tabs.SelectedIndex = 2
    $editor.UpdateLayout()
    $view = $editor.FindName('Ports')
    $list = $view.FindName('PortList')
    $toolbar = $view.FindName('PortActions')
    $buttons = $toolbar.Template.FindName('ActionRow', $toolbar).Children
    Assert ($view.Background.Color -eq $editor.Background.Color -and $list.Items.Count -eq 0 -and
        $buttons[0].IsEnabled -and @($buttons | Where-Object IsVisible).Count -eq 1) 'The empty ports tab has incorrect actions.'
    Assert (($buttons.ToolTip -join '|') -ceq 'Добавить порт|Дублировать порт|Редактировать порт|Удалить порт') 'Port action tooltips are incorrect.'

    $read = { [IO.File]::ReadAllText($json) | ConvertFrom-Json }
    $doc = & $read
    $metadata = $doc.metadata | ConvertTo-Json -Compress -Depth 20
    $parameters = ConvertTo-Json -InputObject $doc.styleParameters -Compress -Depth 20
    $doc.ports = @()
    [IO.File]::WriteAllText($json, ($doc | ConvertTo-Json -Depth 20))

    Invoke-EditorDialog $editor $buttons[0] 'LibraryComponentEditor.PortWindow' {
        param($dialog)
        Assert-LceLogo $dialog
        $save = $dialog.FindName('SaveButton')
        $flow = $dialog.FindName('FlowInput')
        $roles = $dialog.FindName('RoleInput')
        $setRole = $dialog.FindName('SetRole')
        Assert ($dialog.Title -ceq 'Порт' -and ($flow.Items.Content -join '|') -ceq 'Вход|Выход|Вход и Выход' -and
            $flow.SelectedValue -ceq 'InletAndOutlet' -and -not $save.IsEnabled) 'The port dialog has incorrect initial values.'
        Assert (-not $setRole.IsChecked -and -not $roles.IsVisible -and -not $dialog.FindName('RemoveCategoryButton').IsVisible) 'The port dialog exposed an optional role or unselected category action.'
        $origin = [Windows.Point]::new(0, 0)
        $roleX = $setRole.TranslatePoint($origin, $dialog).X
        $flowX = $flow.TranslatePoint($origin, $dialog).X
        Assert ([Math]::Abs($roleX - $flowX) -lt 1 -and $dialog.FindName('SetRoleLabel').Content -ceq 'Задать роль порта' -and
            $dialog.FindName('CategoryRows').Columns.Count -eq 1) 'The role checkbox or the one-column category table is misaligned.'

        $name = $dialog.FindName('NameInput')
        $dialog.FindName('DisplayNameInput').Text = 'Холодная вода'
        foreach ($invalid in 'Вода', '1Water', 'Cold Water') {
            $name.Text = $invalid
            Assert ($dialog.FindName('NameOutline').BorderBrush.Color -eq [Windows.Media.Colors]::Firebrick -and
                -not $save.IsEnabled) "Invalid port name accepted: $invalid."
        }
        $name.Text = 'ColdWater'
        Assert (-not $save.IsEnabled) 'A port without categories was accepted.'
        $add = $dialog.FindName('AddCategoryButton')
        Assert-ActionIcon $add 'AddActionIcon'
        Assert-ActionIcon $dialog.FindName('RemoveCategoryButton') 'DeleteActionIcon'
        for ($i = 0; $i -lt 3; $i++) {
            Invoke-ParameterButton $add
            $input = Get-CategoryControl $dialog $i 'CategoryInput'
            Assert (-not $save.IsEnabled -and $input.Items.Count -eq 21 -and
                ($input.ItemsSource.Groups.Name -join '|') -ceq 'Трубопроводные системы|Воздуховодные системы|Электрические системы') 'A category row does not show all STDL systems.'
            $input.SelectedValue = @('DomesticColdWater', 'DomesticColdWater', 'PowerCircuit')[$i]
        }
        $outline = Get-CategoryControl $dialog 1 'CategoryOutline'
        $categoryIds = $dialog.FindName('CategoryRows').Items | ForEach-Object { $_.Category.Id }
        Assert ($outline.BorderBrush.Color -eq [Windows.Media.Colors]::Firebrick -and -not $save.IsEnabled) "Duplicate categories: ids=$($categoryIds -join '|'), border=$($outline.BorderBrush.Color), save=$($save.IsEnabled)."
        (Get-CategoryControl $dialog 1 'CategoryInput').SelectedValue = 'Ventilation'
        $setRole.IsChecked = $true
        $dialog.UpdateLayout()
        Assert ($roles.IsVisible -and ($roles.Items.Tag -join '|') -ceq 'TransitPort|EndPort' -and
            -not $save.IsEnabled) 'Enabling a port role did not require a valid role.'
        $roles.SelectedValue = 'TransitPort'
        Assert $save.IsEnabled 'A valid role did not allow saving.'
        $setRole.IsChecked = $false
        Invoke-ParameterButton $save
        Assert ($dialog.DialogResult -eq $true) 'Port creation did not save.'
    }
    $doc = & $read
    Assert ($doc.ports.Count -eq 1 -and $doc.ports[0].name -ceq 'ColdWater' -and $doc.ports[0].flowDirection -ceq 'InletAndOutlet' -and
        ($doc.ports[0].systemCategories -join '|') -ceq 'DomesticColdWater|Ventilation|PowerCircuit' -and
        'portRole' -notin $doc.ports[0].PSObject.Properties.Name) 'The port JSON does not contain the selected IDs, default direction or optional fields.'
    $doc.ports[0] | Add-Member -NotePropertyName portRole -NotePropertyValue EndPort
    $doc.ports[0].systemCategories += 'FutureSystem'
    [IO.File]::WriteAllText($json, ($doc | ConvertTo-Json -Depth 20))

    Invoke-EditorDialog $editor $buttons[0] 'LibraryComponentEditor.PortWindow' {
        param($dialog)
        $save = $dialog.FindName('SaveButton')
        $dialog.FindName('DisplayNameInput').Text = 'Вентиляция'
        $dialog.FindName('FlowInput').SelectedValue = 'Inlet'
        $dialog.FindName('SetRole').IsChecked = $true
        $dialog.FindName('RoleInput').SelectedValue = 'TransitPort'
        Invoke-ParameterButton $dialog.FindName('AddCategoryButton')
        (Get-CategoryControl $dialog 0 'CategoryInput').SelectedValue = 'Exhaust'
        $dialog.FindName('NameInput').Text = 'ColdWater'
        Assert (-not $save.IsEnabled -and $dialog.FindName('NameOutline').BorderBrush.Color -eq [Windows.Media.Colors]::Firebrick) 'Duplicate port name was accepted.'
        $dialog.FindName('NameInput').Text = 'AirIn'
        Invoke-ParameterButton $save
    }
    $editor.UpdateLayout()
    Assert (($list.Items.Text -join '|') -ceq 'Вентиляция|Холодная вода' -and @($buttons | Where-Object IsVisible).Count -eq 4) 'Populated ports are not sorted or lack actions.'
    $list.SelectedItem = $list.Items | Where-Object Name -ceq ColdWater
    Invoke-ParameterButton $buttons[1]
    Assert ($list.SelectedItem.Name -ceq 'ColdWater(1)' -and $list.SelectedItem.Text -ceq 'Холодная вода (1)') 'Port duplication did not append the same suffix as parameter duplication.'

    Invoke-EditorDialog $editor $buttons[2] 'LibraryComponentEditor.PortWindow' {
        param($dialog)
        $save = $dialog.FindName('SaveButton')
        Assert ($dialog.FindName('FlowInput').SelectedValue -ceq 'InletAndOutlet' -and
            (Get-CategoryControl $dialog 3 'CategoryInput').SelectedValue -ceq 'FutureSystem') 'Editing failed to load existing port categories or flow direction.'
        Assert ($dialog.FindName('SetRole').IsChecked -and $dialog.FindName('RoleInput').SelectedValue -ceq 'EndPort') 'Editing did not restore the saved role.'
        $dialog.FindName('CategoryRows').SelectedIndex = 2
        $remove = $dialog.FindName('RemoveCategoryButton')
        Assert ($remove.IsVisible -and $remove.ToolTip -ceq 'Удалить категорию') 'Missing toolbar action for a selected category.'
        Invoke-ParameterButton $remove
        $dialog.FindName('DisplayNameInput').Text = 'Слив'
        $dialog.FindName('FlowInput').SelectedValue = 'Outlet'
        Invoke-ParameterButton $save
    }
    $doc = & $read
    $original = $doc.ports | Where-Object name -ceq ColdWater
    $copy = $doc.ports | Where-Object name -ceq 'ColdWater(1)'
    $air = $doc.ports | Where-Object name -ceq AirIn
    Assert ($copy.text -ceq 'Слив' -and $copy.flowDirection -ceq 'Outlet' -and $copy.portRole -ceq 'EndPort' -and
        ($copy.systemCategories -join '|') -ceq 'DomesticColdWater|Ventilation|FutureSystem' -and $original.systemCategories.Count -eq 4 -and
        $air.portRole -ceq 'TransitPort') 'Port editing changed other data or lost category or role values.'

    Invoke-EditorDialog $editor $buttons[2] 'LibraryComponentEditor.PortWindow' {
        param($dialog)
        $dialog.FindName('SetRole').IsChecked = $false
        Invoke-ParameterButton $dialog.FindName('SaveButton')
    }
    $copy = (& $read).ports | Where-Object name -ceq 'ColdWater(1)'
    Assert ('portRole' -notin $copy.PSObject.Properties.Name) 'Clearing the checkbox did not remove the saved role.'

    $before = [IO.File]::ReadAllText($json)
    Invoke-DeleteConfirmation $editor $buttons[3] $false 'Удаление порта'
    Assert ([IO.File]::ReadAllText($json) -ceq $before) 'Declining port deletion wrote to the file.'
    foreach ($unused in 1..3) { Invoke-DeleteConfirmation $editor $buttons[3] $true 'Удаление порта' }
    $editor.UpdateLayout()
    $doc = & $read
    Assert ($list.Items.Count -eq 0 -and $doc.ports.Count -eq 0 -and
        @($buttons | Where-Object IsVisible).Count -eq 1 -and
        ($doc.metadata | ConvertTo-Json -Compress -Depth 20) -ceq $metadata -and
        (ConvertTo-Json -InputObject $doc.styleParameters -Compress -Depth 20) -ceq $parameters) 'Deleting ports changed metadata, parameters or empty-state commands.'
    $tabs.SelectedIndex = 0
    $editor.UpdateLayout()
}
