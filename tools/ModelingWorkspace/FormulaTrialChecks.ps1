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
        $completion = $card.FindName('ParameterCompletion')
        $complete = $card.GetType().GetMethod('OpenCompletionAtCaret', $flags)
        Set-ModelingInput $inputBox '=()'
        $inputBox.CaretIndex = 2
        Assert ($complete.Invoke($card, @($inputBox))) 'Completion did not open inside parentheses.'
        Invoke-ModelingKey $inputBox Right
        Invoke-ModelingKey $inputBox Enter
        Assert ($inputBox.Text -ceq '=(Габариты.Диаметр)' -and $inputBox.Text[$inputBox.CaretIndex] -eq ')') 'Insertion misplaced the caret or the closing parenthesis.'
        Invoke-ModelingKey $inputBox Right $false
        [Windows.Documents.EditingCommands]::MoveRightByCharacter.Execute($null, $inputBox)
        $inputBox.SelectedText = '/2'
        Assert ($inputBox.Text -ceq '=(Габариты.Диаметр)/2') 'An operator intended for the outside of parentheses was placed inside.'

        Set-ModelingInput $inputBox '=Габариты.Диаметр+Габариты.Ширина/2+Габариты.Диаметр'
        $index = $inputBox.Text.IndexOf('+')
        $inputBox.ScrollToHome()
        $editor.UpdateLayout()
        $left = $inputBox.GetRectFromCharacterIndex($index)
        $right = $inputBox.GetRectFromCharacterIndex($index + 1)
        $point = [Windows.Point]::new($left.X + ($right.X - $left.X) / 4, $left.Y + $left.Height / 2)
        Assert ($inputBox.GetCharacterIndexFromPoint($point, $false) -eq $index) 'Mouse hit-testing missed the visible operator.'
        $effects = $inputBox.GetValue([Windows.Documents.TextElement]::TextEffectsProperty)
        Assert ($effects.Count -eq 3 -and $effects[0].PositionStart -eq 1 -and
            $effects[0].PositionCount -eq ($index - 1) -and $effects[1].PositionStart -eq ($index + 1) -and
            $effects[0].Foreground.Color.ToString() -ceq '#FFA61C00' -and
            $effects[1].Foreground.Color.ToString() -ceq '#FFCC0000' -and
            $effects[0].Foreground.Color -eq $effects[2].Foreground.Color) 'Native text effects did not color each parameter consistently.'
        $width = [int][Math]::Ceiling($inputBox.ActualWidth)
        $height = [int][Math]::Ceiling($inputBox.ActualHeight)
        $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($width, $height, 96, 96, [Windows.Media.PixelFormats]::Pbgra32)
        $bitmap.Render($inputBox)
        $pixels = [byte[]]::new($width * $height * 4)
        $bitmap.CopyPixels($pixels, $width * 4, 0)
        $colored = $false
        for ($i = 0; $i -lt $pixels.Length; $i += 4) {
            if ([int]$pixels[$i + 2] - [int]$pixels[$i] -gt 40 -and [int]$pixels[$i + 1] - [int]$pixels[$i] -gt 5) {
                $colored = $true
                break
            }
        }
        Assert $colored 'WPF did not draw the reference with the supplied palette.'
        $inputBox.Select($index, 1)
        $inputBox.SelectedText = '-'
        Assert ($inputBox.Text[$index] -eq '-' -and -not $completion.IsOpen) 'Replacing an internal operator reopened the menu over a valid operand.'

        Set-ModelingInput $inputBox '=Габариты.Диаметр /'
        Assert ($completion.IsOpen) 'Completion did not reopen after an operator.'
        Invoke-ModelingKey $inputBox Right $false
        Assert (-not $completion.IsOpen) 'Automatic completion consumed the caret movement.'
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
        $resultText = Get-ModelingField $editor $card 1 'ValueUnit'
        $inputBox = Get-ModelingField $editor $card 1
        $right = $resultText.TranslatePoint([Windows.Point]::new(0, 0), $inputBox)
        Assert ($resultText.Text -ceq '20 мм' -and $right.X -ge $inputBox.ActualWidth -and
            $resultText.Foreground.Color -eq [Windows.Media.Colors]::Gray) 'The formula result is not right-aligned in gray.'
        $effects = $inputBox.GetValue([Windows.Documents.TextElement]::TextEffectsProperty)
        Assert ($effects.Count -eq 1 -and $inputBox.Foreground.Color -ne [Windows.Media.Colors]::Transparent) 'Coloring replaced the native text rendering.'
        $inputBox.CaretIndex = $inputBox.Text.IndexOf('Диаметр') + 2
        Assert ($complete.Invoke($card, @($inputBox)) -and $card.FindName('ParameterCompletion').IsOpen) 'Opening completion at an existing reference failed.'
        Invoke-ModelingKey $inputBox Right
        Invoke-ModelingKey $inputBox Enter
        Assert ($inputBox.Text -ceq '=math.max(Габариты.Диаметр / 2, math.min(math.pi, 4))') 'Completion at the caret duplicated an existing path.'
        Click-ModelingButton $cancel

        Assert ($trialTab.Visibility -eq 'Visible') 'The size trial is unavailable with numeric parameters.'
        $editor.FindName('InspectorTabs').SelectedItem = $trialTab
        $editor.UpdateLayout()
        $table = $trials.FindName('TrialFields')
        Assert ($table.IsEnabled -and $table.CanUserResizeColumns) 'Trial headers cannot be resized while trial mode is off.'
        $headers = Find-ModelingVisual $table { param($element) $element -is [Windows.Controls.Primitives.DataGridColumnHeadersPresenter] }
        Assert ($table.Columns.Count -eq 3 -and $headers -and
            $null -eq $headers.Template.FindName('PART_FillerColumnHeader', $headers)) 'The trial table still renders a filler column header.'
        Test-TrialTableWidth $editor $trials $table
        Test-ModelingColumnResize $editor $table
        Test-ModelingColumnResize $editor $table 2
        $enabled.IsChecked = $true
        Assert ($trialTab.Header -ceq 'Проверка типоразмера' -and $enabled.Content -ceq 'Проверить типоразмер' -and
            $table.Columns[1].Header -ceq 'Значение по умолчанию') 'The size trial labels are incorrect.'
        Assert (($table.Items.Caption -join '|') -ceq 'Габариты / Диаметр|Габариты / Ширина|Дополнительные / Смещение') 'Trial rows do not include their group names.'
        $row = $table.Items | Where-Object Caption -ceq 'Габариты / Ширина'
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
        $parameters.styleParameters += @{ name = 'New'; text = 'Новая группа'; params = @(
            @{ name = 'Offset'; text = 'Новый параметр'; type = 'Length'; default = 15 }
        ) }
        $jsonSource = $sources.FindName('ParametersSource')
        $jsonSource.FindName('Code').Text = $parameters | ConvertTo-Json -Depth 8
        Save-Source $jsonSource
        Assert ($table.Items.Caption -ccontains 'Новая группа / Новый параметр') 'Saving parameters did not refresh trial rows for an unused group.'
    } finally {
        [IO.File]::WriteAllText($json, $beforeJson)
        [IO.File]::WriteAllText($lua, $beforeLua)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore the template after B03-B05.'
    }
}


function Test-TrialTableWidth($editor, $view, $table) {
    $width = $editor.Width
    $inspector = $editor.FindName('ParametersPane')
    $editor.Width = [Math]::Max(1000, $width)
    $editor.UpdateLayout()
    $panelWidth = $inspector.ActualWidth
    try {
        Move-PaneSplitter $editor 'InspectorSplitter' -150 0
        [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
        $viewport = Find-ModelingVisual $table {
            param($element)
            $element -is [Windows.Controls.ScrollViewer] -and $element.TemplatedParent -eq $table
        }
        $wide = $table.Columns[0].ActualWidth
        $total = ($table.Columns | Measure-Object -Property ActualWidth -Sum).Sum
        Assert ($viewport -and $wide -gt 80 -and [Math]::Abs($total - $viewport.ViewportWidth) -le 1 -and
            [Math]::Abs($table.ActualWidth - ($view.ActualWidth - 16)) -le 1) "The trial columns do not fill their viewport ($total / $($viewport.ViewportWidth))."

        Move-PaneSplitter $editor 'InspectorSplitter' 50 0
        [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
        $total = ($table.Columns | Measure-Object -Property ActualWidth -Sum).Sum
        Assert ($table.Columns[0].ActualWidth -lt $wide -and [Math]::Abs($total - $viewport.ViewportWidth) -le 1) 'The trial columns did not follow the narrowed pane.'
    } finally {
        Move-PaneSplitter $editor 'InspectorSplitter' ($inspector.ActualWidth - $panelWidth) 0
        $editor.Width = $width
        $editor.UpdateLayout()
    }
}
