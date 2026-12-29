function Test-LuaParameterBindings($editor, [string]$json, [string]$lua) {
    $beforeJson = [IO.File]::ReadAllText($json)
    $beforeLua = [IO.File]::ReadAllText($lua)
    Test-StyleNumericValidation ($editor.GetType().Assembly) $beforeJson
    $template = $beforeJson | ConvertFrom-Json
    $template.styleParameters = @(
        @{ name = 'Dimensions'; text = 'Габариты'; params = @(
            @{ name = 'Width'; text = 'Размер'; type = 'Length'; default = 120; min = 50; max = 180 },
            @{ name = 'Turn'; text = 'Угол'; type = 'Angle'; default = 90 },
            @{ name = 'Title'; text = 'Надпись'; type = 'String'; default = 'Корпус' }
        ) },
        @{ name = 'Other'; text = 'Габариты'; params = @(
            @{ name = 'Depth'; text = 'Размер'; type = 'Length'; default = 200 }
        ) }
    )
    $source = @'
local parameters = Style.GetParameterValues()
local dimensions = parameters.Dimensions
local Dimensions_Width = dimensions.Width
local depth = Style.GetParameter("Other", "Depth"):GetValue()
local title = dimensions.Title
local degrees = dimensions.Turn
local quarter = math.rad(degrees)
local shape = CreateBlock(Dimensions_Width, depth, 50)
local geometry = ModelGeometry()
geometry:AddSolid(shape)
Style.SetDetailedGeometry(geometry)
local function keep(dimensions, Dimensions_Width) return dimensions.Width + Dimensions_Width end
local function readWidth() return Dimensions_Width end
-- dimensions.Width is part of this comment
'@
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $folder = [IO.Path]::GetDirectoryName($json)
    $pane = $editor.FindName('SourcesPane')
    $luaCode = $pane.FindName('LuaSource').FindName('Code')
    $jsonSource = $pane.FindName('ParametersSource')
    $jsonCode = $jsonSource.FindName('Code')
    $tree = $editor.FindName('Constructions')
    $scene = $editor.FindName('Scene')
    $geometry = $scene.FindName('AcceptedGeometry')
    $card = $editor.FindName('ModelingDraft')
    $view = $editor.FindName('ParameterLists')
    $groups = $view.FindName('GroupList')
    $parameters = $view.FindName('ParameterList')
    $undo = $editor.FindName('UndoModelingButton')
    $redo = $editor.FindName('RedoModelingButton')

    try {
        [IO.File]::WriteAllText($json, ($template | ConvertTo-Json -Depth 8))
        [IO.File]::WriteAllText($lua, $source)
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) "Could not load a style with parameter bindings: $folder"
        Assert ($geometry.Content.Bounds.SizeX -eq 120 -and $geometry.Content.Bounds.SizeY -eq 200) 'The two STDL forms did not resolve the names behind identical labels.'

        Assert ($editor.FindName('ConstructionSourceStatus').Text -notmatch 'должен быть числовым') 'A text parameter outside the numeric arguments was reported as invalid.'

        $document = $pane.GetType().GetField('_luaDocument', $flags).GetValue($pane)
        $snapshot = $document.GetType().GetField('_snapshot', $flags).GetValue($document)
        $values = $snapshot.GetType().GetProperty('Values', $flags).GetValue($snapshot)
        $entryList = $snapshot.GetType().GetProperty('Analysis', $flags).GetValue($snapshot).Constructions
        $angleEntry = $entryList | Where-Object Name -ceq 'quarter'
        $angleIndex = [Array]::IndexOf($entryList, $angleEntry)
        Assert ($angleIndex -ge 0) 'The local angle conversion was not recognized.'
        $angle = $values.GetType().GetMethod('GetValues', $flags).Invoke($values, @($angleIndex))
        Assert ([Math]::Abs($angle[0] - [Math]::PI / 2) -lt 1e-12) '90 degrees did not give a quarter turn.'

        $shape = $tree.Items | Where-Object { $_.Node.Name -ceq 'shape' }
        [void]$editor.GetType().GetMethod('EditPrimitive', $flags).Invoke($editor, @($shape.Node.Id))
        $boundWidth = Get-ModelingField $editor $card 0
        $boundDepth = Get-ModelingField $editor $card 1
        Assert (-not $boundWidth.IsReadOnly -and -not $boundDepth.IsReadOnly -and
            $boundWidth.Text -cmatch 'Dimensions.*Width' -and $boundDepth.Text -cmatch 'Other.*Depth') 'Inline input could not distinguish duplicate display names.'
        (Get-ModelingField $editor $card 2).Text = '60'
        Submit-ModelingBody $editor $card
        $source = $source.Replace('CreateBlock(Dimensions_Width, depth, 50)', 'CreateBlock(Dimensions_Width, depth, 60)')
        Assert ($luaCode.Text -ceq $source -and [IO.File]::ReadAllText($lua) -ceq $source) 'Editing a literal replaced a linked argument or another Lua fragment.'

        $editor.FindName('InspectorTabs').SelectedIndex = 1
        $editor.UpdateLayout()
        $groupBar = $view.FindName('GroupActions')
        $parameterBar = $view.FindName('ParameterActionsBar')
        $groupButtons = $groupBar.Template.FindName('ActionRow', $groupBar).Children
        $parameterButtons = $parameterBar.Template.FindName('ActionRow', $parameterBar).Children
        $groups.SelectedItem = $groups.Items | Where-Object Name -ceq 'Dimensions'
        $parameters.SelectedItem = $parameters.Items | Where-Object Name -ceq 'Width'
        Invoke-EntryDialog $editor $parameterButtons[2] {
            param($dialog)
            $dialog.FindName('IdentityFields').FindName('DisplayNameInput').Text = 'Ширина корпуса'
            $dialog.FindName('DefaultInput').Text = '150'
            Invoke-ParameterButton $dialog.FindName('SaveButton')
        }
        Assert ($luaCode.Text -ceq $source -and $geometry.Content.Bounds.SizeX -eq 150) 'Saving a label and default did not retain the binding and refresh the block.'

        $beforeRename = [IO.File]::ReadAllText($json)
        Invoke-EntryDialog $editor $parameterButtons[2] {
            param($dialog)
            $dialog.FindName('IdentityFields').FindName('NameInput').Text = 'end'
            Invoke-ParameterButton $dialog.FindName('SaveButton')
        }
        $renamed = $source.Replace('local Dimensions_Width = dimensions.Width', 'local Dimensions_end = dimensions["end"]').
            Replace('CreateBlock(Dimensions_Width,', 'CreateBlock(Dimensions_end,').
            Replace('readWidth() return Dimensions_Width', 'readWidth() return Dimensions_end')
        $renamedJson = [IO.File]::ReadAllText($json)
        Assert ($luaCode.Text -ceq $renamed -and [IO.File]::ReadAllText($lua) -ceq $renamed -and
            $parameters.SelectedItem.Name -ceq 'end' -and $geometry.Content.Bounds.SizeX -eq 150) 'The linked rename touched shadowed code or broke geometry.'

        function Test-LinkedHistoryWhileDraft($historyButton, [string]$keyModifiers, [string]$expectedLua, [string]$expectedJson) {
            Clear-ConstructionSelection $tree
            Select-ModelingNode $editor $tree 'shape'
            Close-ModelingCard $editor $card
            $scale = $editor.FindName('ModelingTools').FindName('ScaleButton')
            Assert $scale.IsEnabled 'The deferred Scale draft is unavailable for the linked history test.'
            Click-ModelingButton $scale
            Set-ModelingInput (Get-ModelingField $editor $card 3) '2'
            Assert (-not $historyButton.IsEnabled -and $card.IsVisible) 'Linked Lua/JSON history remained enabled during a dirty draft.'
            Invoke-LceShortcut $editor $scene Z $keyModifiers
            Assert ($card.IsVisible -and (Get-ModelingField $editor $card 3).Text -ceq '2' -and
                [IO.File]::ReadAllText($lua) -ceq $expectedLua -and [IO.File]::ReadAllText($json) -ceq $expectedJson) 'Linked history changed source or lost the dirty draft.'
            Invoke-ModelingKey $scene Escape
            if ($card.IsVisible) { Close-ModelingCard $editor $card }
        }
        Test-LinkedHistoryWhileDraft $undo 'Control' $renamed $renamedJson
        Click-ModelingButton $undo
        Assert ($luaCode.Text -ceq $source -and [IO.File]::ReadAllText($json) -ceq $beforeRename -and
            $parameters.SelectedItem.Name -ceq 'Width') 'Undo did not restore and select the linked parameter in one step.'
        Test-LinkedHistoryWhileDraft $redo 'Control, Shift' $source $beforeRename
        Click-ModelingButton $redo
        Assert ($luaCode.Text -ceq $renamed -and [IO.File]::ReadAllText($json) -ceq $renamedJson -and
            $parameters.SelectedItem.Name -ceq 'end') 'Redo did not replay both files.'
        Invoke-ParameterButton $parameterButtons[3]
        Assert ($view.FindName('StatusText').Text -match 'используется' -and
            [IO.File]::ReadAllText($json) -ceq $renamedJson) 'Deleting a referenced parameter did not report the dependency.'

        Invoke-EntryDialog $editor $groupButtons[2] {
            param($dialog)
            $dialog.FindName('IdentityFields').FindName('NameInput').Text = 'Body'
            Invoke-ParameterButton $dialog.FindName('SaveButton')
        }
        $renamedGroup = $renamed.Replace('parameters.Dimensions', 'parameters.Body').Replace('Dimensions_end', 'Body_end')
        Assert ($luaCode.Text -ceq $renamedGroup -and $groups.SelectedItem.Name -ceq 'Body' -and
            $geometry.Content.Bounds.SizeX -eq 150) 'Renaming the group lost its Lua reference.'
        Invoke-ParameterButton $groupButtons[3]
        Assert ($view.FindName('StatusText').Text -match 'используется' -and
            $groups.SelectedItem.Name -ceq 'Body') 'The referenced group could be deleted.'

        $invalid = $jsonCode.Text | ConvertFrom-Json
        $body = $invalid.styleParameters | Where-Object name -ceq 'Body'
        $outOfRange = $body.params | Where-Object name -ceq 'end'
        $outOfRange.default = 190
        $pane.SelectedIndex = 0
        $jsonCode.Text = $invalid | ConvertTo-Json -Depth 8
        Save-Source $jsonSource
        Assert ($editor.FindName('ConstructionSourceStatus').Text -match 'диапазон' -and $luaCode.Text -ceq $renamedGroup -and
            $geometry.Content.Children.Count -eq 0) 'An out-of-range parameter generated a preview or rewrote Lua.'

        # Rename an unused technical name, then introduce a manual reference
        # to it: a JSON-only undo must not break the newly saved Lua.
        $unbound = "local body = CreateBlock(100, 100, 100)`nlocal g = ModelGeometry()`ng:AddSolid(body)`nStyle.SetDetailedGeometry(g)"
        [IO.File]::WriteAllText($json, ($template | ConvertTo-Json -Depth 8))
        [IO.File]::WriteAllText($lua, $unbound)
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not open the unbound history fixture.'
        $groups.SelectedItem = $groups.Items | Where-Object Name -ceq 'Dimensions'
        $parameters.SelectedItem = $parameters.Items | Where-Object Name -ceq 'Width'
        Invoke-EntryDialog $editor $parameterButtons[2] {
            param($dialog)
            $dialog.FindName('IdentityFields').FindName('NameInput').Text = 'Renamed'
            Invoke-ParameterButton $dialog.FindName('SaveButton')
        }
        $guardedJson = [IO.File]::ReadAllText($json)
        Assert ($undo.IsEnabled -and $parameters.SelectedItem.Name -ceq 'Renamed' -and [IO.File]::ReadAllText($lua) -ceq $unbound) 'JSON-only rename was not recorded.'
        $luaCode.Text = $unbound.Replace('CreateBlock(100,', 'CreateBlock(Style.GetParameter("Dimensions", "Renamed"):GetValue(),')
        Save-Source ($pane.FindName('LuaSource'))
        Assert (-not $undo.IsEnabled -and [IO.File]::ReadAllText($json) -ceq $guardedJson) 'Undo would remove a parameter referenced by newly saved Lua.'
    } finally {
        [IO.File]::WriteAllText($json, $beforeJson)
        [IO.File]::WriteAllText($lua, $beforeLua)
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not restore the test template.'
    }
}


function Test-StyleNumericValidation($assembly, [string]$json) {
    $template = $json | ConvertFrom-Json
    $template.styleParameters = @(
        @{ name = 'Numbers'; params = @(
            @{ name = 'Count'; type = 'Integer'; default = 5; min = 1; max = 10 },
            @{ name = 'Ratio'; type = 'Real'; default = 0.5; min = 0; max = 1 },
            @{ name = 'Precise'; type = 'Integer'; default = [long]9007199254740992; min = [long]9007199254740993 }
        ) }
    )
    $type = $assembly.GetType('LibraryComponentEditor.ParametersJson.StyleParameterValues', $true)
    $read = $type.GetMethod('Read', [Reflection.BindingFlags]'Static, NonPublic')
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $get = $type.GetMethod('TryGet', $flags)
    $find = $type.GetMethod('FindOption', $flags)
    $trial = $type.GetMethod('IsTrialValueValid', $flags)
    $values = $read.Invoke($null, @([string]($template | ConvertTo-Json -Depth 8)))
    $count = $find.Invoke($values, @('Numbers', 'Count', $true))
    $ratio = $find.Invoke($values, @('Numbers', 'Ratio', $true))
    Assert ($null -ne $count -and $null -ne $ratio) 'Valid bounded numeric parameters were excluded.'
    foreach ($value in @([double]1, [double]10)) {
        Assert ($trial.Invoke($values, @($count.PSObject.BaseObject, [double]$value))) 'Integer trial rejected an inclusive range endpoint.'
    }
    foreach ($value in @([double]0, [double]11, [double]5.5, [double]::NaN, [double]::PositiveInfinity, [double]::NegativeInfinity)) {
        Assert (-not $trial.Invoke($values, @($count.PSObject.BaseObject, [double]$value))) 'Integer trial accepted an invalid value.'
    }
    foreach ($value in @([double]0, [double]0.5, [double]1)) {
        Assert ($trial.Invoke($values, @($ratio.PSObject.BaseObject, [double]$value))) 'Real trial rejected a valid value.'
    }
    Assert (-not $trial.Invoke($values, @($ratio.PSObject.BaseObject, [double]1.01))) 'Real trial ignored its upper bound.'

    $precise = [object[]]@('Numbers', 'Precise', [double]0, $null, $null)
    Assert (-not $get.Invoke($values, $precise) -and $precise[4] -match 'диапазон') 'Integer default range validation lost exact precision above 2^53.'
    $missing = [object[]]@('Numbers', 'Missing', [double]0, $null, $null)
    Assert (-not $get.Invoke($values, $missing) -and $missing[4] -match 'отсутствует') 'Missing parameter did not report a diagnostic.'

    $template.styleParameters[0].params += @{ name = 'Count'; type = 'Integer'; default = 5 }
    $ambiguous = $read.Invoke($null, @([string]($template | ConvertTo-Json -Depth 8)))
    $duplicate = [object[]]@('Numbers', 'Count', [double]0, $null, $null)
    Assert (-not $get.Invoke($ambiguous, $duplicate) -and $duplicate[4] -match 'неоднозначен' -and
        -not $trial.Invoke($ambiguous, @($count.PSObject.BaseObject, [double]5))) 'An ambiguous parameter was accepted as a default or trial value.'
    $template.styleParameters += @{ name = 'Numbers'; params = @(@{ name = 'Count'; type = 'Integer'; default = 5 }) }
    $ambiguousGroup = $read.Invoke($null, @([string]($template | ConvertTo-Json -Depth 8)))
    $duplicate = [object[]]@('Numbers', 'Count', [double]0, $null, $null)
    Assert (-not $get.Invoke($ambiguousGroup, $duplicate) -and $duplicate[4] -match 'неоднозначна' -and
        -not $trial.Invoke($ambiguousGroup, @($count.PSObject.BaseObject, [double]5))) 'An ambiguous group was accepted as a default or trial value.'
}
