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
        Assert-EntryIdentityFields $dialog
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

        $name = $dialog.FindName('IdentityFields').FindName('NameInput')
        $dialog.FindName('IdentityFields').FindName('DisplayNameInput').Text = 'Холодная вода'
        foreach ($invalid in 'Вода', '1Water', 'Cold Water') {
            $name.Text = $invalid
            Assert ($dialog.FindName('IdentityFields').FindName('NameOutline').BorderBrush.Color -eq [Windows.Media.Colors]::Firebrick -and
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
        $dialog.FindName('IdentityFields').FindName('DisplayNameInput').Text = 'Вентиляция'
        $dialog.FindName('FlowInput').SelectedValue = 'Inlet'
        $dialog.FindName('SetRole').IsChecked = $true
        $dialog.FindName('RoleInput').SelectedValue = 'TransitPort'
        Invoke-ParameterButton $dialog.FindName('AddCategoryButton')
        (Get-CategoryControl $dialog 0 'CategoryInput').SelectedValue = 'Exhaust'
        $dialog.FindName('IdentityFields').FindName('NameInput').Text = 'ColdWater'
        Assert (-not $save.IsEnabled -and $dialog.FindName('IdentityFields').FindName('NameOutline').BorderBrush.Color -eq [Windows.Media.Colors]::Firebrick) 'Duplicate port name was accepted.'
        $dialog.FindName('IdentityFields').FindName('NameInput').Text = 'AirIn'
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
        $dialog.FindName('IdentityFields').FindName('DisplayNameInput').Text = 'Слив'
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
    try { Test-PipeConnection $editor } finally { Open-TestStyleTemplate $editor ([IO.Path]::GetDirectoryName($json)) }
    $tabs.SelectedIndex = 0
    $editor.UpdateLayout()
}

function Test-PipeConnection($editor) {
    $dir = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString()))).FullName
    try {
        $json = Join-Path $dir 'parameters.json'
        $lua = Join-Path $dir 'script.lua'
        $parameters = '{"metadata":{"defaultName":"Pipe check"},"ports":[{"name":"Pipe","text":"Pipe","flowDirection":"InletAndOutlet","systemCategories":["Heating"]},{"name":"Wire","text":"Wire","flowDirection":"InletAndOutlet","systemCategories":["PowerCircuit"]},{"name":"Spare","text":"Spare","flowDirection":"InletAndOutlet","systemCategories":["Heating"]}],"styleParameters":[{"name":"Gas","params":[{"name":"Connector","type":"CoreEnum","coreEnumType":"PipeConnectorType","default":"Flange"},{"name":"ThreadSize","type":"CoreEnum","coreEnumType":"PipeThreadSize","default":"D0_50"},{"name":"DN","type":"Length","default":65}]}]}'
        [IO.File]::WriteAllText($json, $parameters)
        $initial = @'
-- keep
Style.GetPort("Pipe"):SetPlacement(Placement3D(Point3D(0, 0, 0), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))
Style.GetPort("Wire"):SetPlacement(Placement3D(Point3D(10, 0, 0), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))
'@
        [IO.File]::WriteAllText($lua, $initial)
        Open-TestStyleTemplate $editor $dir
        $ports = $editor.FindName('Ports')
        Assert ($null -eq $ports.FindName('PipeConnectionButton')) 'Pipe connection still appears in the right pane.'
        $card = $editor.FindName('ModelingDraft')
        $tree = $editor.FindName('Constructions')
        $root = $tree
        $editor.UpdateLayout()
        $wire = $root.Items | Where-Object Hint -ceq 'Wire'
        $wireContainer = $root.ItemContainerGenerator.ContainerFromItem($wire)
        Assert ($null -ne $wireContainer) 'Missing electrical port row.'
        $wireContainer.IsSelected = $true
        $editor.UpdateLayout()
        Assert ($card.IsVisible -and $card.Items.Count -eq 1) 'Pipe connection tab is available for an electrical port.'
        $pipe = $root.Items | Where-Object Hint -ceq 'Pipe'
        $pipeContainer = $root.ItemContainerGenerator.ContainerFromItem($pipe)
        Assert ($null -ne $pipeContainer) 'Missing pipe port row.'
        $pipeContainer.IsSelected = $true
        $editor.UpdateLayout()
        $tab = $card.Items[1]
        Assert ($tab.Header -ceq 'Трубопроводное подключение' -and [Windows.Controls.Grid]::GetRow($card) -eq 2) 'Pipe connection is not docked under the construction tree.'
        $originX = Get-ModelingField $editor $card 0
        Set-ModelingInput $originX '25'
        Finish-ModelingInput $originX
        $card.SelectedItem = $tab
        [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
        $editor.UpdateLayout()
        Assert ($card.SelectedItem -eq $tab -and [IO.File]::ReadAllText($lua).Contains('Point3D(25, 0, 0)')) 'Applying X lost the click that opened the pipe tab.'
        $view = $tab.Content
        Assert ($view -is [Windows.Controls.UserControl] -and $view.IsVisible) 'The pipe form did not open in the tab.'
        foreach ($name in 'ConnectorInput', 'DiameterInput', 'ThreadInput') {
            $inputCell = $view.FindName($name)
            Assert ($inputCell.Parent -is [Windows.Controls.Grid] -and [Windows.Controls.Grid]::GetColumn($inputCell) -eq 1 -and
                $inputCell.Style -eq $inputCell.FindResource('EntryTableComboBox') -and
                $inputCell.BorderThickness.Left -eq 0 -and $inputCell.Margin.Left -eq 0) "$name is boxed inside a cell instead of occupying it."
        }
        $minHeight = $card.FindName('Fields').MinRowHeight
        Assert ($view.FindName('ConnectorInput').ActualHeight -ge $minHeight -and
            $view.FindResource('EntryTableRowHeight') -eq $minHeight) 'Pipe rows did not reuse the parameter table row height.'
        $view.FindName('ConnectorInput').SelectedValue = 'Flange'
        $view.FindName('DiameterInput').Text = '50'
        Invoke-ModelingKey $view.FindName('DiameterInput') Enter
        Assert ([IO.File]::ReadAllText($lua).Contains('SetPipeParameters(PipeConnectorType.Flange, 50)')) 'Numeric DN did not save.'
        $editor.UpdateLayout()
        Assert ($card.SelectedItem -eq $tab -and $tab.Content.FindName('DiameterInput').Text -ceq '50') 'DN did not reopen in the active tab.'
        $tab.Content.FindName('ConnectorInput').SelectedValue = 'Thread'
        $tab.Content.FindName('ThreadInput').SelectedValue = 'D0_50'
        [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
        Assert ([IO.File]::ReadAllText($lua).Contains('SetPipeParameters(PipeConnectorType.Thread, PipeThreadSize.D0_50)') -and
            [IO.File]::ReadAllText($json) -ceq $parameters) 'Thread connection failed to save separately from JSON.'
        $editor.UpdateLayout()
        $view = $tab.Content
        $connectorRef = '=Style.GetParameterValues()["Gas"]["Connector"]'
        $threadRef = '=Style.GetParameterValues()["Gas"]["ThreadSize"]'
        $view.FindName('ConnectorInput').SelectedValue = $connectorRef
        $view.FindName('ThreadInput').SelectedValue = $threadRef
        [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
        Assert ($view.FindName('ConnectorInput').SelectedValue -ceq $connectorRef -and $view.FindName('DiameterInput').Visibility -eq 'Visible' -and
            $view.FindName('ThreadInput').Visibility -eq 'Visible') "A bound connector must show both inputs. Selection: $($view.FindName('ConnectorInput').SelectedValue)."
        $view.FindName('DiameterInput').Text = '=Gas.DN'
        Invoke-ModelingKey $view.FindName('DiameterInput') Enter
        $editor.UpdateLayout()
        $view = $tab.Content
        Assert ($view.FindName('ConnectorInput').SelectedValue -ceq $connectorRef -and
            $view.FindName('ThreadInput').SelectedValue -ceq $threadRef -and
            $null -eq $view.FindName('SaveConnectionButton') -and [IO.File]::ReadAllText($json) -ceq $parameters) 'Pipe bindings did not save automatically and independently of JSON.'
        $treePipe = ($root.Items | Where-Object Hint -ceq 'Pipe').Inputs | Where-Object Caption -ceq 'Трубопроводное подключение'
        $bindings = foreach ($field in $treePipe.Inputs) { foreach ($value in $field.Inputs) { $value.Caption } }
        Assert ((($bindings | Sort-Object) -join '|') -ceq 'Gas.Connector|Gas.DN|Gas.ThreadSize') 'The pipe bindings are missing from the construction tree.'

        # Reopening must read the persisted bindings, not the live in-memory fields.
        Open-TestStyleTemplate $editor $dir
        $editor.UpdateLayout()
        $root.ItemContainerGenerator.ContainerFromItem(($root.Items | Where-Object Hint -ceq 'Pipe')).IsSelected = $true
        $card.SelectedIndex = 1
        $editor.UpdateLayout()
        $view = $card.SelectedItem.Content
        Assert ($view.FindName('ConnectorInput').SelectedValue -ceq $connectorRef -and
            $view.FindName('ThreadInput').SelectedValue -ceq $threadRef -and
            $view.FindName('DiameterInput').Text -ceq '=Gas.DN') 'Pipe bindings did not reopen.'
        $saved = [IO.File]::ReadAllText($lua)
        $view.FindName('DiameterInput').Text = '0'
        Invoke-ModelingKey $view.FindName('DiameterInput') Enter
        Assert ([IO.File]::ReadAllText($lua) -ceq $saved -and $view.FindName('ErrorText').Text.Length -gt 0) 'Invalid DN overwrote the last saved connection.'

        $editor.FindName('InspectorTabs').SelectedIndex = 2
        $editor.UpdateLayout()
        $portList = $ports.FindName('PortList')
        $portList.SelectedItem = $portList.Items | Where-Object Name -ceq 'Pipe'
        $toolbar = $ports.FindName('PortActions')
        $edit = $toolbar.Template.FindName('ActionRow', $toolbar).Children[2]
        Invoke-EditorDialog $editor $edit 'LibraryComponentEditor.PortWindow' {
            param($dialog)
            (Get-CategoryControl $dialog 0 'CategoryInput').SelectedValue = 'PowerCircuit'
            Invoke-ParameterButton $dialog.FindName('SaveButton')
        }
        $after = [IO.File]::ReadAllText($lua)
        Assert ($after -notmatch 'SetPipeParameters' -and $after.Contains('GetPort("Pipe"):SetPlacement') -and
            $after.Contains('GetPort("Wire"):SetPlacement') -and $after.Contains('-- keep')) 'Changing category removed the wrong Lua or left a pipe connection.'
        $editor.UpdateLayout()
        Assert ($card.Items.Count -eq 1) 'The former pipe port still shows the connection tab.'
        [IO.File]::WriteAllText($json, $parameters)
        [IO.File]::WriteAllText($lua, $saved)
        Open-TestStyleTemplate $editor $dir
        $editor.UpdateLayout()
        $root.ItemContainerGenerator.ContainerFromItem(($root.Items | Where-Object Hint -ceq 'Pipe')).IsSelected = $true
        Invoke-ModelingKey $tree Delete
        $after = [IO.File]::ReadAllText($lua)
        Assert ($after -notmatch 'GetPort\("Pipe"\)' -and $after.Contains('GetPort("Wire"):SetPlacement') -and
            [IO.File]::ReadAllText($json) -ceq $parameters) 'Deleting construction left its pipe settings or modified the other port/JSON.'
        Click-ModelingButton ($editor.FindName('UndoModelingButton'))
        Assert ([IO.File]::ReadAllText($lua) -ceq $saved) 'Undo did not restore placement and pipe settings together.'
        Open-TestStyleTemplate $editor $dir
        $editor.UpdateLayout()
        $root.ItemContainerGenerator.ContainerFromItem(($root.Items | Where-Object Hint -ceq 'Pipe')).IsSelected = $true
        $card.SelectedIndex = 0
        $editor.UpdateLayout()
        $choice = $card.FindName('PortChoice')
        Assert ($card.IsVisible -and $choice.IsEnabled -and $choice.SelectedValue -ceq 'Pipe') 'The original port card is not ready for reassignment.'
        $choice.SelectedItem = $choice.Items | Where-Object Name -ceq 'Spare'
        [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
        $after = [IO.File]::ReadAllText($lua)
        Assert ($after -notmatch 'GetPort\("Pipe"\)' -and $after.Contains('GetPort("Spare"):SetPlacement') -and
            $after.Contains('GetPort("Spare"):SetPipeParameters') -and [IO.File]::ReadAllText($json) -ceq $parameters) "Reassignment did not transfer both Lua calls without changing JSON. Card: $($card.FindName('DraftError').Text). Selection: $($choice.SelectedValue)."
        $card.SelectedIndex = 1
        $editor.UpdateLayout()
        $view = $card.SelectedItem.Content
        Assert ($view.FindName('ConnectorInput').SelectedValue -ceq $connectorRef -and
            $view.FindName('ThreadInput').SelectedValue -ceq $threadRef -and
            $view.FindName('DiameterInput').Text -ceq '=Gas.DN') 'The destination pipe tab did not load the transferred bindings.'
        Click-ModelingButton ($editor.FindName('UndoModelingButton'))
        Assert ([IO.File]::ReadAllText($lua) -ceq $saved) 'Undo did not revert both parts of the reassignment.'
    } finally {
        [IO.Directory]::Delete($dir, $true)
    }
}
