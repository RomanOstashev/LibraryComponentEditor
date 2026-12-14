function Test-FormulaAndSizeTrial($editor, [string]$json, [string]$lua) {
    $beforeJson = [IO.File]::ReadAllText($json)
    $beforeLua = [IO.File]::ReadAllText($lua)
    $parameters = $beforeJson | ConvertFrom-Json
    $parameters.styleParameters = @(@{ name = 'Dimensions'; text = 'Габариты'; params = @(
        @{ name = 'D'; text = 'Диаметр'; type = 'Length'; default = 40 },
        @{ name = 'Width'; text = 'Ширина'; type = 'Length'; default = 800; min = 100; max = 1200 }
    ) }, @{ name = 'Other'; text = 'Дополнительные'; params = @(
        @{ name = 'Offset'; text = 'Смещение'; type = 'Length'; default = 0 }
    ) })
    $source = @'
local parameter_1 = Style.GetParameterValues()["Dimensions"]["D"]
local parameter_2 = Style.GetParameterValues()["Dimensions"]["Width"]
local parameter_3 = Style.GetParameterValues()["Other"]["Offset"]
local first = CreateBlock(parameter_2, 60, 100) -- сохранить комментарий
local second = CreateBlock(parameter_2, 80, 100, Placement3D(Point3D(parameter_3, 200, 0), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))
local result = ModelGeometry()
result:AddSolid(first)
result:AddSolid(second)
Style.SetDetailedGeometry(result)
'@
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $folder = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $edit = $editor.GetType().GetMethod('EditBlock', $flags)
    $sources = $editor.FindName('SourcesPane')
    $sync = $sources.GetType().GetMethod('SynchronizeLua', $flags)
    $code = $sources.FindName('LuaSource').FindName('Code')
    $root = $editor.FindName('Constructions').FindName('TemplateRoot')
    $scene = $editor.FindName('Scene')
    $accepted = $scene.FindName('AcceptedGeometry')
    $preview = $scene.FindName('DraftGeometry')
    $card = $editor.FindName('ModelingDraft')
    $cancel = $card.FindName('CancelButton')
    $undo = $editor.FindName('UndoModelingButton')
    $trialTab = $editor.FindName('SizeTrialTab')
    $trials = $editor.FindName('SizeTrials')
    $enabled = $trials.FindName('TrialEnabled')
    $status = $editor.FindName('ConstructionSourceStatus')

    try {
        [IO.File]::WriteAllText($json, ($parameters | ConvertTo-Json -Depth 8))
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not open the B03-B05 template.'
        $jsonHash = (Get-FileHash $json).Hash
        $id = ($root.Items | Where-Object { $_.Node.Name -ceq 'first' }).Node.Id
        [void]$edit.Invoke($editor, @($id))
        $inputBox = Get-ModelingField $editor $card 1
        [void]$inputBox.Focus()
        Set-ModelingInput $inputBox '=Габариты.Диаметр /'
        Assert ($card.FindName('ParameterCompletion').IsOpen) 'Completion did not reopen after an operator.'
        Set-ModelingInput $inputBox '=Габариты.Диаметр / 0'
        Invoke-ModelingKey $inputBox Enter
        Assert ($inputBox.Text -ceq '=Габариты.Диаметр / 0' -and
            $card.FindName('DraftError').Text -match 'Деление на ноль' -and
            [IO.File]::ReadAllText($lua) -ceq $source) 'Invalid inline formula lost its text or changed the script.'
        Set-ModelingInput $inputBox '=math.max(Габариты.Диаметр / 2, math.min(math.pi, 4))'
        Invoke-ModelingKey $inputBox Enter
        $formula = [IO.File]::ReadAllText($lua)
        Assert ($formula -ceq $source.Replace('parameter_2, 60,', 'parameter_2, (math.max(parameter_1 / 2, math.min(math.pi, 4))),') -and
            (Get-ModelingField $editor $card 1).Text -ceq '=math.max(Габариты.Диаметр / 2, math.min(math.pi, 4))' -and $preview.Content.Bounds.SizeY -eq 20) 'Applying a formula changed another argument or failed to refresh its result.'
        $resultText = Get-ModelingField $editor $card 1 'FormulaValue'
        Assert ($resultText.Text -ceq '20 мм' -and $resultText.ActualHeight -gt 0) 'The calculated value is missing under the formula.'
        Click-ModelingButton $cancel

        Assert ($trialTab.Visibility -eq 'Visible') 'The size trial is unavailable with linked parameters.'
        $editor.FindName('InspectorTabs').SelectedItem = $trialTab
        $enabled.IsChecked = $true
        $table = $trials.FindName('TrialFields')
        Assert ($trialTab.Header -ceq 'Проверка типоразмера' -and $enabled.Content -ceq 'Проверить типоразмер' -and
            $table.Columns[1].Header -ceq 'Значение по умолчанию') 'The size trial labels are incorrect.'
        Assert ($table.Items.Groups.Count -eq 2 -and $table.Items.Groups[0].Items[0].GroupLabel -ceq 'Габариты' -and
            $table.Items.Groups[1].Items[0].GroupLabel -ceq 'Дополнительные') 'Linked parameters are not grouped.'
        $row = $table.Items | Where-Object Caption -ceq 'Ширина'
        $table.ScrollIntoView($row, $table.Columns[2])
        $editor.UpdateLayout()
        $cell = $table.Columns[2].GetCellContent($row)
        $trialInput = $cell.ContentTemplate.FindName('TrialInput', $cell)
        $trialInput.Text = '1000'
        Assert ($accepted.Content.Children.Count -eq 2 -and $accepted.Content.Bounds.SizeX -eq 1000 -and
            $accepted.Content.Bounds.X -eq -500 -and [IO.File]::ReadAllText($lua) -ceq $formula -and
            (Get-FileHash $json).Hash -eq $jsonHash) 'Trials did not update both bodies without saving the template.'
        $trialInput.Text = '1300'
        Assert ($trials.FindName('TrialError').Text -and $accepted.Content.Bounds.SizeX -eq 1000) 'An invalid trial replaced the last valid result.'
        $trialInput.Text = '1000'
        Click-ModelingButton $undo
        Assert ($code.Text -ceq $source -and $accepted.Content.Bounds.SizeX -eq 1000) 'A trial added its own history entry.'
        Click-ModelingButton $editor.FindName('RedoModelingButton')
        Assert ($code.Text -ceq $formula) 'Redo lost the formula.'

        [void]$edit.Invoke($editor, @($id))
        $inputBox = Get-ModelingField $editor $card 0
        Set-ModelingInput $inputBox ''
        Finish-ModelingInput $inputBox
        $frozen = $formula.Replace('first = CreateBlock(parameter_2,', 'first = CreateBlock(100,')
        Assert ($code.Text -ceq $frozen -and [IO.File]::ReadAllText($lua) -ceq $frozen -and
            @($accepted.Content.Children | Where-Object { $_.Bounds.SizeX -eq 100 }).Count -eq 1 -and
            @($accepted.Content.Children | Where-Object { $_.Bounds.SizeX -eq 1000 }).Count -eq 1) 'Clearing the field did not restore the primitive default or changed the neighbouring linked body.'
        Click-ModelingButton $cancel
        $unsaved = $frozen + "`n-- черновик"
        $code.Text = $unsaved
        $enabled.IsChecked = $false
        Assert ($code.Text -ceq $unsaved -and [IO.File]::ReadAllText($lua) -ceq $frozen -and
            $accepted.Content.Bounds.SizeX -eq 800 -and (Get-FileHash $json).Hash -eq $jsonHash) 'Leaving a trial overwrote unsaved source or retained a provisional size.'

        $broken = $frozen.Replace('parameter_1 / 2', 'parameter_1 / 0')
        $code.Text = $broken
        [void]$sync.Invoke($sources, $null)
        Assert ($code.Text -ceq $broken -and $status.Text -match 'Деление на ноль' -and
            $accepted.Content.Children[0].Bounds.SizeY -eq 20) 'Invalid manual Lua replaced the last valid geometry.'
        $cycle = "local a = b + 1`nlocal b = a + 1`n" + $frozen.Replace('parameter_1 / 2', 'a')
        $code.Text = $cycle
        [void]$sync.Invoke($sources, $null)
        Assert ($code.Text -ceq $cycle -and $status.Text -match 'Циклическая ссылка') 'Lua cycles were not reported.'
        $updated = $frozen.Replace('parameter_1 / 2', 'parameter_1 / 4')
        $code.Text = $updated
        [void]$sync.Invoke($sources, $null)
        [void]$edit.Invoke($editor, @($id))
        Assert ((Get-ModelingField $editor $card 1).Text -like '*Габариты.Диаметр / 4*' -and
            $preview.Content.Bounds.SizeY -eq 10 -and [IO.File]::ReadAllText($lua) -ceq $frozen) 'Manual Lua did not refresh the card or saved without permission.'
    } finally {
        [IO.File]::WriteAllText($json, $beforeJson)
        [IO.File]::WriteAllText($lua, $beforeLua)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore the template after B03-B05.'
    }
}
