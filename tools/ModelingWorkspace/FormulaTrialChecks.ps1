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
    $folder = [IO.Path]::GetDirectoryName($json)
    $edit = $editor.GetType().GetMethod('EditPrimitive', $flags)
    $sources = $editor.FindName('SourcesPane')
    $sync = $sources.GetType().GetMethod('SynchronizeLua', $flags)
    $code = $sources.FindName('LuaSource').FindName('Code')
    $root = $editor.FindName('Constructions')
    $scene = $editor.FindName('Scene')
    $accepted = $scene.FindName('AcceptedGeometry')
    $preview = $scene.FindName('DraftGeometry')
    $card = $editor.FindName('ModelingDraft')
    $undo = $editor.FindName('UndoModelingButton')
    $trialTab = $editor.FindName('SizeTrialTab')
    $trials = $editor.FindName('SizeTrials')
    $enabled = $trials.FindName('TrialEnabled')
    $status = $editor.FindName('ConstructionSourceStatus')

    try {
        [IO.File]::WriteAllText($json, ($parameters | ConvertTo-Json -Depth 8))
        [IO.File]::WriteAllText($lua, $source)
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not open the B03-B05 template.'
        $jsonHash = (Get-FileHash $json).Hash
        Click-ModelingButton $editor.FindName('ModelingTools').FindName('CreateBlockButton')
        $draftX = Get-ModelingField $editor $card 0
        [void]$draftX.Focus()
        Assert ($draftX.ToolTip -like '*Ctrl+Пробел*') 'Formula input lacks the completion shortcut tooltip.'
        Set-ModelingInput $draftX '=Габариты.Диаметр * 2'
        $draftX.CaretIndex = $draftX.Text.IndexOf('Диаметр') + 2
        $draftCompletion = $card.GetType().GetMethod('OpenCompletionAtCaret', $flags)
        Assert ($draftCompletion.Invoke($card, @($draftX))) 'Could not open completion while typing the X formula.'
        Invoke-ModelingKey $draftX Tab
        $draftY = Get-ModelingField $editor $card 1
        Assert ($draftY.IsKeyboardFocused -and $preview.Content.Bounds.SizeX -eq 80 -and
            -not $card.FindName('ParameterCompletion').IsOpen) 'Tab did not finish X and focus Y in the new block.'
        Set-ModelingInput $draftY '=Габариты.Диаметр * 3'
        Invoke-ModelingKey $draftY Tab
        $draftZ = Get-ModelingField $editor $card 2
        Assert ($draftZ.IsKeyboardFocused -and $preview.Content.Bounds.SizeX -eq 80 -and
            $preview.Content.Bounds.SizeY -eq 120 -and [IO.File]::ReadAllText($lua) -ceq $source -and
            (Get-FileHash $json).Hash -eq $jsonHash) 'Tab committed the new block or lost its draft formulas.'
        # WPF synthetic key events cannot carry modifier flags. Exercise the same
        # direction-aware navigator directly for Shift+Tab; forward Tab above is routed.
        $navigate = $card.GetType().GetMethod('TryNavigateFieldValue', $flags)
        Assert ($navigate.Invoke($card, @($draftZ, $true))) 'Reverse navigation was not handled.'
        Assert ((Get-ModelingField $editor $card 1).IsKeyboardFocused) 'Shift+Tab did not return from Z to Y.'
        [void]$draftZ.Focus()
        Invoke-ModelingKey $draftZ Tab
        $placementChoice = Get-ModelingPlacementChoice $editor $card
        Assert $placementChoice.IsKeyboardFocused 'Tab did not focus the placement selector.'
        Assert ($navigate.Invoke($card, @($placementChoice, $true))) 'Reverse navigation from the selector was not handled.'
        Assert ((Get-ModelingField $editor $card 2).IsKeyboardFocused -and [IO.File]::ReadAllText($lua) -ceq $source) 'Shift+Tab from placement selector did not focus Z or changed the script.'
        Close-ModelingCard $editor $card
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
        Invoke-ModelingKey $inputBox Tab
        Assert ($inputBox.IsKeyboardFocused -and $inputBox.Text -ceq '=Габариты.Диаметр / 0' -and
            [IO.File]::ReadAllText($lua) -ceq $source) 'Tab abandoned an invalid expression.'
        Set-ModelingInput $inputBox '=math.max(Габариты.Диаметр / 2, math.min(math.pi, 4))'
        Invoke-ModelingKey $inputBox Tab
        $nextInput = Get-ModelingField $editor $card 2
        Assert ($nextInput.IsKeyboardFocused -and $nextInput.Text -ceq '100' -and
            -not $completion.IsOpen) 'Tab did not navigate to the next value after refreshing the saved argument.'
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
        Close-ModelingCard $editor $card

        Assert ($trialTab.Visibility -eq 'Visible') 'The size trial is unavailable with numeric parameters.'
        $editor.FindName('InspectorTabs').SelectedItem = $trialTab
        $editor.UpdateLayout()
        $table = $trials.FindName('TrialFields')
        $reset = $trials.FindName('ResetTrialsButton')
        Assert-ActionIcon $reset 'ResetTrialsActionIcon'
        Assert (([Windows.Automation.AutomationProperties]::GetName($reset)) -ceq 'Сбросить пробные значения') 'The reset icon lost its accessible name.'
        Assert ($table.ColumnDefinitions.Count -eq 3 -and -not $reset.IsEnabled) 'Trial table has an extra column or starts with an enabled reset.'
        Test-TrialTableWidth $editor $trials $table
        $enabled.IsChecked = $true
        Assert ($trialTab.Header -ceq 'Проверка типоразмера' -and $enabled.Content -ceq 'Проверить типоразмер') 'The size trial labels are incorrect.'
        $names = $trials.FindName('TrialNames')
        Assert (($names.Items.Caption -join '|') -ceq 'Габариты / Диаметр|Габариты / Ширина|Дополнительные / Смещение') 'Trial rows do not include their group names.'
        $trialInput = Get-TrialInput $editor $trials 'Габариты / Ширина'
        $diameterInput = Get-TrialInput $editor $trials 'Габариты / Диаметр'
        $observable = $scene.FindName('Viewport').Camera
        $cameraPosition = $observable.Position
        Set-ModelingInput $trialInput '1000'
        Set-ModelingInput $diameterInput '60'
        Assert ($reset.IsEnabled -and $accepted.Content.Bounds.SizeX -eq 1000 -and
            $accepted.Content.Children[0].Bounds.SizeY -eq 30) 'Two trial values were not applied.'
        Click-ModelingButton $reset
        Assert ($enabled.IsChecked -and -not $reset.IsEnabled -and $trialInput.Text -ceq '' -and $diameterInput.Text -ceq '' -and
            $accepted.Content.Bounds.SizeX -eq 800 -and $accepted.Content.Children[0].Bounds.SizeY -eq 20 -and
            $observable.Position -eq $cameraPosition -and [IO.File]::ReadAllText($lua) -ceq $formula -and
            (Get-FileHash $json).Hash -eq $jsonHash) 'Reset did not restore defaults, preserve the camera or preserve the source files.'
        Set-ModelingInput $trialInput '1000'
        Assert ($accepted.Content.Children.Count -eq 2 -and $accepted.Content.Bounds.SizeX -eq 1000 -and
            $accepted.Content.Bounds.X -eq -500 -and [IO.File]::ReadAllText($lua) -ceq $formula -and
            (Get-FileHash $json).Hash -eq $jsonHash) 'Trials did not update both bodies without saving the template.'
        Set-ModelingInput $trialInput '1300'
        Assert ($trials.FindName('TrialError').Text -and $accepted.Content.Bounds.SizeX -eq 1000) 'An invalid trial replaced the last valid result.'
        Set-ModelingInput $trialInput '1000'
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
        Close-ModelingCard $editor $card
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
        Assert ($names.Items.Caption -ccontains 'Новая группа / Новый параметр') 'Saving parameters did not refresh trial rows for an unused group.'
    } finally {
        [IO.File]::WriteAllText($json, $beforeJson)
        [IO.File]::WriteAllText($lua, $beforeLua)
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not restore the template after B03-B05.'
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
        $viewport = $view.FindName('TrialScroll')
        $wide = $table.ActualWidth
        $columns = $table.ColumnDefinitions
        Assert ($wide -gt 270 -and [Math]::Abs($wide - $viewport.ViewportWidth) -le 1) 'The trial table does not fill the wide viewport.'
        foreach ($index in 0, 1) {
            $divider = $view.FindName(@('ParameterDivider', 'ValueDivider')[$index])
            $before = $columns[$index].ActualWidth
            $neighbor = $columns[$index + 1].ActualWidth
            $delta = if ($neighbor - ($columns[$index + 1].MinWidth) -gt 10) { 8 } else { -8 }
            $divider.RaiseEvent([Windows.Controls.Primitives.DragStartedEventArgs]::new(0, 0))
            $divider.RaiseEvent([Windows.Controls.Primitives.DragDeltaEventArgs]::new($delta, 0))
            $divider.RaiseEvent([Windows.Controls.Primitives.DragCompletedEventArgs]::new($delta, 0, $false))
            $editor.UpdateLayout()
            Assert ([Math]::Abs($columns[$index].ActualWidth - $before) -gt 1 -and
                [Math]::Abs(($columns[$index].ActualWidth + $columns[$index + 1].ActualWidth) - ($before + $neighbor)) -le 1) 'Dragging a divider did not redistribute just the neighboring columns.'
        }

        Move-PaneSplitter $editor 'InspectorSplitter' 30 0
        [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
        Assert ($table.ActualWidth -lt $wide -and [Math]::Abs($table.ActualWidth - [Math]::Max(270, $viewport.ViewportWidth)) -le 1) 'The trial table did not follow the narrowed pane.'
    } finally {
        Move-PaneSplitter $editor 'InspectorSplitter' ($inspector.ActualWidth - $panelWidth) 0
        $editor.Width = $width
        $editor.UpdateLayout()
    }
}


function Get-TrialInput($editor, $view, [string]$caption) {
    $inputs = $view.FindName('TrialInputs')
    $editor.UpdateLayout()
    $row = $inputs.Items | Where-Object Caption -ceq $caption
    $container = $inputs.ItemContainerGenerator.ContainerFromItem($row)
    Assert ($null -ne $container) "Missing trial row $caption."
    return Find-ModelingVisual $container {
        param($element)
        $element -is [Windows.Controls.TextBox] -and $element.Name -eq 'TrialInput'
    }
}


function Test-TrialSourceRevalidation($editor, [string]$json, [string]$lua) {
    $originalJson = [IO.File]::ReadAllText($json)
    $originalLua = [IO.File]::ReadAllText($lua)
    $parameters = $originalJson | ConvertFrom-Json
    $parameters.styleParameters = @(@{ name = 'Dimensions'; text = 'Габариты'; params = @(
        @{ name = 'Width'; text = 'Ширина'; type = 'Length'; default = 800; min = 100; max = 1200 }
    ) })
    $source = @'
local width = Style.GetParameterValues()["Dimensions"]["Width"]
local body = CreateBlock(width, 80, 100)
local g = ModelGeometry()
g:AddSolid(body)
Style.SetDetailedGeometry(g)
'@
    $folder = [IO.Path]::GetDirectoryName($json)
    $sources = $editor.FindName('SourcesPane')
    $trials = $editor.FindName('SizeTrials')
    $enabled = $trials.FindName('TrialEnabled')
    $status = $trials.FindName('TrialError')
    $accepted = $editor.FindName('Scene').FindName('AcceptedGeometry')
    try {
        [IO.File]::WriteAllText($json, ($parameters | ConvertTo-Json -Depth 8))
        [IO.File]::WriteAllText($lua, $source)
        Open-TestStyleTemplate $editor $folder
        $editor.FindName('InspectorTabs').SelectedItem = $editor.FindName('SizeTrialTab')
        $enabled.IsChecked = $true
        Set-ModelingInput (Get-TrialInput $editor $trials 'Габариты / Ширина') '1000'
        Assert ($accepted.Content.Bounds.SizeX -eq 1000) 'Initial trial failed.'
        $parameters.styleParameters[0].params[0].max = 900
        $jsonEditor = $sources.FindName('ParametersSource')
        $jsonEditor.FindName('Code').Text = $parameters | ConvertTo-Json -Depth 8
        Save-Source $jsonEditor
        $savedJson = [IO.File]::ReadAllText($json)
        Assert ($accepted.Content.Bounds.SizeX -eq 800 -and $status.Text -match 'умолчанию' -and
            (Get-TrialInput $editor $trials 'Габариты / Ширина').Text -ceq '1000') 'After a narrower range the stale trial remained active or its editable text was lost.'
        Set-ModelingInput (Get-TrialInput $editor $trials 'Габариты / Ширина') '850'
        Assert ($accepted.Content.Bounds.SizeX -eq 850 -and -not $status.Text) 'A corrected trial did not recover.'
        $luaEditor = $sources.FindName('LuaSource')
        $revised = $source.Replace('CreateBlock(width,', 'CreateBlock(width / (850 - width),')
        $luaEditor.FindName('Code').Text = $revised
        Save-Source $luaEditor
        $sync = $sources.GetType().GetMethod('SynchronizeLua', [Reflection.BindingFlags]'Instance, NonPublic')
        [void]$sync.Invoke($sources, $null)
        Assert ($accepted.Content.Bounds.SizeX -eq 16 -and $status.Text -match 'умолчанию' -and
            (Get-TrialInput $editor $trials 'Габариты / Ширина').Text -ceq '850') 'A stale trial hid the valid default body after formula changes.'
        Assert ([IO.File]::ReadAllText($lua) -ceq $revised -and [IO.File]::ReadAllText($json) -ceq $savedJson -and
            -not $editor.FindName('UndoModelingButton').IsEnabled) 'Revalidating trials changed source or added history.'
        $parameters.styleParameters[0].params[0].max = 1e20
        $jsonEditor.FindName('Code').Text = $parameters | ConvertTo-Json -Depth 8
        Save-Source $jsonEditor
        $shifted = $source.Replace('CreateBlock(width, 80, 100)', 'CreateBlock(100, 80, 100):Shift(width,0,0)')
        $luaEditor.FindName('Code').Text = $shifted
        Save-Source $luaEditor
        [void]$sync.Invoke($sources, $null)
        Set-ModelingInput (Get-TrialInput $editor $trials 'Габариты / Ширина') '1000'
        $bounds = $accepted.Content.Bounds
        Assert ($bounds.SizeX -eq 100 -and $bounds.X + $bounds.SizeX / 2 -eq 1000) 'Valid Shift trial was rejected.'
        Set-ModelingInput (Get-TrialInput $editor $trials 'Габариты / Ширина') '1e20'
        Assert ($accepted.Content.Bounds -eq $bounds -and $status.Text) 'A degenerate Shift trial replaced the valid rendered mesh.'
        Set-ModelingInput (Get-TrialInput $editor $trials 'Габариты / Ширина') '1000'
        $changedShift = $shifted.Replace('Shift(width,0,0)', 'Shift((width - 800) * 5e17,0,0)')
        $luaEditor.FindName('Code').Text = $changedShift
        Save-Source $luaEditor
        [void]$sync.Invoke($sources, $null)
        Assert ($accepted.Content.Bounds.SizeX -eq 100 -and $accepted.Content.Bounds.X -eq -50 -and
            $status.Text -match 'умолчанию') 'A stale degenerate Shift trial survived a source change.'

    } finally {
        $enabled.IsChecked = $false
        [IO.File]::WriteAllText($json, $originalJson)
        [IO.File]::WriteAllText($lua, $originalLua)
        Open-TestStyleTemplate $editor $folder
    }
}
