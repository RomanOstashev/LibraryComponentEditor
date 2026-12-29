function Test-Prism($editor, [string]$json, [string]$lua) {
    $originalLua = [IO.File]::ReadAllText($lua)
    $originalJson = [IO.File]::ReadAllText($json)
    $source = '-- Prism fixture: keep neighbor' + [Environment]::NewLine
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $folder = [IO.Path]::GetDirectoryName($json)
    $palette = $editor.FindName('ModelingTools')
    $button = $palette.FindName('CreatePrismButton')
    $card = $editor.FindName('ModelingDraft')
    $tree = $editor.FindName('Constructions')
    $scene = $editor.FindName('Scene')
    $draft = $scene.FindName('DraftGeometry')
    $accepted = $scene.FindName('AcceptedGeometry')
    $edges = $scene.FindName('DraftEdges')
    $add = $card.FindName('AddPrismVertexButton')
    $remove = $card.FindName('RemovePrismVertexButton')
    $selectScene = $editor.GetType().GetMethod('SelectSceneBody', $flags)
    try {
        [IO.File]::WriteAllText($lua, $source)
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not open prism fixture.'
        Assert ($button.IsEnabled -and $button.ToolTip -ceq 'Призма (Ctrl+Shift+R)') 'Prism tool unavailable.'
        Assert-ActionIcon $button 'PrismActionIcon' 22
        Invoke-LceShortcut $editor $editor.FindName('Constructions') R "Control, Shift"
        Assert ($card.FindName('Fields').Items.Count -eq 8 -and $edges.Points.Count -eq 18 -and
            $draft.Content.Bounds.SizeZ -eq 100 -and $add.IsEnabled -and -not $remove.IsEnabled) 'Triangle prism default geometry or fields incorrect.'
        $lastY = Get-ModelingField $editor $card 6
        $lastY.Text = '-50'
        Assert (-not $draft.Content -and -not $card.FindName('ApplyButton').IsVisible -and
            -not $card.FindName('CancelButton').IsVisible) 'Invalid draft or redundant action buttons shown.'
        Confirm-ModelingDraftAtEmptyPixel $editor $scene
        Assert ($card.IsVisible -and [IO.File]::ReadAllText($lua) -ceq $source) 'Invalid click modified Lua or lost the draft.'
        $lastY.Text = '50'
        $height = Get-ModelingField $editor $card 0
        $height.Text = '80'
        Confirm-ModelingDraftAtEmptyPixel $editor $scene
        $saved = [IO.File]::ReadAllText($lua)
        Assert ($saved.Contains('CreateRightPrism({ Point2D(-50, -50), Point2D(50, -50), Point2D(0, 50) }, 80)') -and
            $saved.Contains('AddSolid(prism_1)') -and $saved.Contains('-- Prism fixture: keep neighbor')) 'Prism STDL or publication incorrect.'
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not reopen triangle prism.'
        $row = $tree.Items | Where-Object Caption -ceq 'Призма'
        [void]$selectScene.Invoke($editor, @($row.Node.Id))
        Assert ($card.IsVisible -and $card.FindName('Fields').Items.Count -eq 8 -and $edges.Points.Count -eq 18) 'Triangle prism reopen failed.'
        $height = Get-ModelingField $editor $card 0
        $height.Text = '90'
        Assert ([IO.File]::ReadAllText($lua) -ceq $saved -and $draft.Content.Bounds.SizeZ -eq 90) 'Saved prism height was committed before the click.'
        foreach ($name in @('NewStyleButton', 'OpenStyleButton')) {
            $templateButton = $editor.FindName($name)
            Invoke-ConfirmationDialog $editor { Click-ModelingButton $templateButton } 'Несохранённое построение' 'CancelButton' 'Отбросить' 'Отбросить изменения в параметрах призмы?'
            Assert ($card.IsVisible -and $draft.Content.Bounds.SizeZ -eq 90 -and [IO.File]::ReadAllText($lua) -ceq $saved) 'Cancelled template change lost unsaved prism edits.'
        }
        Invoke-ConfirmationDialog $editor { $editor.Close() } 'Несохранённое построение' 'CancelButton' 'Отбросить' 'Отбросить изменения в параметрах призмы?'
        Assert ($editor.IsVisible -and $card.IsVisible -and [IO.File]::ReadAllText($lua) -ceq $saved) 'Cancelled close lost unsaved prism edits.'
        Confirm-ModelingDraftAtEmptyPixel $editor $scene
        Assert ([IO.File]::ReadAllText($lua).Contains('Point2D(0, 50) }, 90)')) 'Height click did not publish.'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $saved) 'Prism height edit was not one undo step.'
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not reopen unchanged triangle.'
        $row = $tree.Items | Where-Object Caption -ceq 'Призма'
        [void]$selectScene.Invoke($editor, @($row.Node.Id))
        # Insert a fourth point on the edge after the last point, then a fifth.
        $fields = $card.FindName('Fields')
        $fields.SelectedItem = $fields.Items[5]
        Click-ModelingButton $add
        Assert ($fields.Items.Count -eq 10 -and [IO.File]::ReadAllText($lua) -ceq $saved) 'Adding a point saved a partial edit.'
        (Get-ModelingField $editor $card 7).Text = '-70'
        (Get-ModelingField $editor $card 8).Text = '20'
        $fields.SelectedItem = $fields.Items[7]
        Click-ModelingButton $add
        Assert ($fields.Items.Count -eq 12) 'Fifth vertex not added.'
        (Get-ModelingField $editor $card 9).Text = '-70'
        (Get-ModelingField $editor $card 10).Text = '-20'
        Assert ($draft.Content.Bounds.SizeX -eq 120 -and $edges.Points.Count -eq 30 -and
            [IO.File]::ReadAllText($lua) -ceq $saved) 'Five-point draft not previewed or modified saved Lua early.'
        Confirm-ModelingDraftAtEmptyPixel $editor $scene
        $pentagon = [IO.File]::ReadAllText($lua)
        Assert ($pentagon.Contains('Point2D(-70, 20), Point2D(-70, -20)') -and $pentagon.Contains('AddSolid(prism_1)')) 'Five-point table not saved.'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $saved) 'Topology edit was not one undo step.'
        Click-ModelingButton $editor.FindName('RedoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $pentagon) 'Redo lost prism points.'
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Five-point prism could not reopen.'
        $row = $tree.Items | Where-Object Caption -ceq 'Призма'
        [void]$selectScene.Invoke($editor, @($row.Node.Id))
        Assert ($fields.Items.Count -eq 12 -and $edges.Points.Count -eq 30) 'Saved vertex count or geometry changed.'
        # Removing a point updates the draft, Cancel restores original saved prism.
        $fields.SelectedItem = $fields.Items[9]
        Click-ModelingButton $remove
        Assert ($fields.Items.Count -eq 10 -and [IO.File]::ReadAllText($lua) -ceq $pentagon) 'Removal did not stay in draft.'
        Invoke-ModelingKey (Get-ModelingField $editor $card 0) Escape
        Assert ([IO.File]::ReadAllText($lua) -ceq $pentagon) 'Cancel changed prism Lua.'

        # Repeated changes to the same saved expression stay in one draft.
        $formulaSource = $pentagon.Replace('}, 80)', '}, (40*2))')
        [IO.File]::WriteAllText($lua, $formulaSource)
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not open prism with a saved formula.'
        $row = $tree.Items | Where-Object Caption -ceq 'Призма'
        [void]$selectScene.Invoke($editor, @($row.Node.Id))
        $finishInline = $card.GetType().GetMethod('FinishInlineInput', $flags)
        $height = Get-ModelingField $editor $card 0
        Set-ModelingInput $height '80'
        Assert ($finishInline.Invoke($card, $null)) 'Could not stage literal replacing a formula.'
        Set-ModelingInput $height '=120+0'
        Assert ($finishInline.Invoke($card, $null)) 'Could not stage another formula.'
        Set-ModelingInput $height '90'
        Assert ($finishInline.Invoke($card, $null)) 'Could not stage final literal.'
        Assert ([IO.File]::ReadAllText($lua) -ceq $formulaSource -and $draft.Content.Bounds.SizeZ -eq 90) 'Expression edit was applied prematurely.'
        Confirm-ModelingDraftAtEmptyPixel $editor $scene
        Assert ([IO.File]::ReadAllText($lua) -ceq $pentagon.Replace('}, 80)', '}, 90)')) 'Last literal did not replace the original formula.'

        # A saved parameter binding must display the new staged formula,
        # and a clean card must adopt external parameter updates before editing.
        $parameters = $originalJson | ConvertFrom-Json
        $parameters.styleParameters = @(@{ name = 'Dimensions'; text = 'Габариты'; params = @(
            @{ name = 'Height'; text = 'Высота'; type = 'Length'; default = 80 }
        ) })
        [IO.File]::WriteAllText($json, ($parameters | ConvertTo-Json -Depth 8))
        $boundSource = 'local hp = Style.GetParameterValues()["Dimensions"]["Height"]' + [Environment]::NewLine + $pentagon.Replace('}, 80)', '}, hp)')
        [IO.File]::WriteAllText($lua, $boundSource)
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not open a bound prism.'
        $row = $tree.Items | Where-Object Caption -ceq 'Призма'
        [void]$selectScene.Invoke($editor, @($row.Node.Id))
        $sources = $editor.FindName('SourcesPane')
        $refresh = $sources.GetType().GetMethod('Refresh', $flags)
        $parameters.styleParameters[0].params[0].default = 85
        [IO.File]::WriteAllText($json, ($parameters | ConvertTo-Json -Depth 8))
        [void]$refresh.Invoke($sources, $null)
        $height = Get-ModelingField $editor $card 0
        Assert ($draft.Content.Bounds.SizeZ -eq 85 -and $height.DataContext.HasParameter) 'Clean prism did not adopt refreshed parameter values.'
        Set-ModelingInput $height '=120+0'
        Assert ($finishInline.Invoke($card, $null)) 'Could not stage formula replacing a saved binding.'
        Assert ($height.Text -ceq '=120+0' -and -not $height.DataContext.HasParameter -and $height.DataContext.HasFormula -and
            $draft.Content.Bounds.SizeZ -eq 120 -and [IO.File]::ReadAllText($lua) -ceq $boundSource) 'Card displays a stale binding or saves before click.'
        Confirm-ModelingDraftAtEmptyPixel $editor $scene
        $updated = [IO.File]::ReadAllText($lua)
        Assert ($updated.Contains('}, (120+0))')) 'Clean refreshed card failed to publish formula on click.'

        # Unaccepted inline text is dirty, even before a formula has been parsed.
        # Test both a saved formula and a saved named parameter: changes to
        # completion choices must not overwrite the active textbox.
        foreach ($pendingSource in @($updated, $boundSource)) {
            [IO.File]::WriteAllText($lua, $pendingSource)
            Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not reopen prism expression.'
            $row = $tree.Items | Where-Object Caption -ceq 'Призма'
            [void]$selectScene.Invoke($editor, @($row.Node.Id))
            $height = Get-ModelingField $editor $card 0
            Set-ModelingInput $height '=130+'
            $external = $pendingSource + [Environment]::NewLine + '-- external edit'
            [IO.File]::WriteAllText($lua, $external)
            [void]$refresh.Invoke($sources, $null)
            [void]$sources.GetType().GetMethod('SynchronizeLua', $flags).Invoke($sources, $null)
            Assert ($card.IsVisible -and (Get-ModelingField $editor $card 0).Text -ceq '=130+' -and
                [IO.File]::ReadAllText($lua) -ceq $external) 'External Lua refresh dropped pending inline input.'
        }

        $boolean = @'
local a = CreateBlock(200, 200, 200)
local b = CreateRightPrism({Point2D(-60,-40),Point2D(60,-40),Point2D(60,40),Point2D(0,0),Point2D(-60,40)},100,Placement3D(Point3D(0,0,20),Vector3D(0,0,1),Vector3D(1,0,0)))
local cut = Subtract(a,b)
local g = ModelGeometry()
g:AddSolid(cut)
Style.SetDetailedGeometry(g)
'@
        [IO.File]::WriteAllText($lua, $boolean)
        Assert ((Invoke-TestStyleTemplateOpen $editor $folder) -and $accepted.Content.Children.Count -eq 1) 'Concave prism Boolean failed.'
        $expected = (120 * 80 - 120 * 40 / 2) * 100
        Assert ([Math]::Abs(8000000 - (Get-BooleanMeshVolume $accepted.Content.Children[0]) - $expected) -lt 1) 'Concave prism Boolean volume incorrect.'
    } finally {
        [IO.File]::WriteAllText($json, $originalJson)
        [IO.File]::WriteAllText($lua, $originalLua)
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not restore template after prism checks.'
    }
}
