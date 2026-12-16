function Test-LuaParameterBindings($editor, [string]$json, [string]$lua) {
    $beforeJson = [IO.File]::ReadAllText($json)
    $beforeLua = [IO.File]::ReadAllText($lua)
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
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $arguments = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $pane = $editor.FindName('SourcesPane')
    $luaCode = $pane.FindName('LuaSource').FindName('Code')
    $jsonSource = $pane.FindName('ParametersSource')
    $jsonCode = $jsonSource.FindName('Code')
    $tree = $editor.FindName('Constructions').FindName('TemplateRoot')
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
        Assert ($open.Invoke($editor, $arguments)) "Could not load a style with parameter bindings: $($arguments[1])"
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
            $dialog.FindName('DisplayNameInput').Text = 'Ширина корпуса'
            $dialog.FindName('DefaultInput').Text = '150'
            Invoke-ParameterButton $dialog.FindName('SaveButton')
        }
        Assert ($luaCode.Text -ceq $source -and $geometry.Content.Bounds.SizeX -eq 150) 'Saving a label and default did not retain the binding and refresh the block.'

        $beforeRename = [IO.File]::ReadAllText($json)
        Invoke-EntryDialog $editor $parameterButtons[2] {
            param($dialog)
            $dialog.FindName('NameInput').Text = 'end'
            Invoke-ParameterButton $dialog.FindName('SaveButton')
        }
        $renamed = $source.Replace('local Dimensions_Width = dimensions.Width', 'local Dimensions_end = dimensions["end"]').
            Replace('CreateBlock(Dimensions_Width,', 'CreateBlock(Dimensions_end,').
            Replace('readWidth() return Dimensions_Width', 'readWidth() return Dimensions_end')
        $renamedJson = [IO.File]::ReadAllText($json)
        Assert ($luaCode.Text -ceq $renamed -and [IO.File]::ReadAllText($lua) -ceq $renamed -and
            $parameters.SelectedItem.Name -ceq 'end' -and $geometry.Content.Bounds.SizeX -eq 150) 'The linked rename touched shadowed code or broke geometry.'

        Click-ModelingButton $undo
        Assert ($luaCode.Text -ceq $source -and [IO.File]::ReadAllText($json) -ceq $beforeRename -and
            $parameters.SelectedItem.Name -ceq 'Width') 'Undo did not restore and select the linked parameter in one step.'
        Click-ModelingButton $redo
        Assert ($luaCode.Text -ceq $renamed -and [IO.File]::ReadAllText($json) -ceq $renamedJson -and
            $parameters.SelectedItem.Name -ceq 'end') 'Redo did not replay both files.'
        Invoke-ParameterButton $parameterButtons[3]
        Assert ($view.FindName('StatusText').Text -match 'используется' -and
            [IO.File]::ReadAllText($json) -ceq $renamedJson) 'Deleting a referenced parameter did not report the dependency.'

        Invoke-EntryDialog $editor $groupButtons[2] {
            param($dialog)
            $dialog.FindName('NameInput').Text = 'Body'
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
    } finally {
        [IO.File]::WriteAllText($json, $beforeJson)
        [IO.File]::WriteAllText($lua, $beforeLua)
        Assert ($open.Invoke($editor, $arguments)) 'Could not restore the test template.'
    }
}
