function Test-PlacementBasis($editor, [string]$json, [string]$lua) {
    $originalLua = [IO.File]::ReadAllText($lua)
    $originalJson = [IO.File]::ReadAllText($json)
    $source = '-- Basis fixture: keep neighbor' + [Environment]::NewLine
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $folder = [IO.Path]::GetDirectoryName($json)
    $palette = $editor.FindName('ModelingTools')
    $button = $palette.FindName('CreatePlacementButton')
    $card = $editor.FindName('ModelingDraft')
    $lastPreset = $card.GetType().GetProperty('LastBasisPreset', $flags)
    $originalPreset = $lastPreset.GetValue($card)
    $tree = $editor.FindName('Constructions')
    $scene = $editor.FindName('Scene')
    $draft = $scene.FindName('DraftGeometry')
    $accepted = $scene.FindName('AcceptedGeometry')
    $axisZ = $scene.FindName('LocalBasisZ')
    $axisX = $scene.FindName('LocalBasisX')
    $axisY = $scene.FindName('LocalBasisY')
    try {
        [IO.File]::WriteAllText($lua, $source)
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not open placement fixture.'
        Assert ($button.IsEnabled -and $button.ToolTip -ceq 'Система координат (Ctrl+Shift+M)') 'Basis tool unavailable.'
        Assert-ActionIcon $button 'ConstructionPlacementIcon' 22
        Invoke-LceShortcut $editor $editor.FindName('Constructions') M "Control, Shift"
        # Escape leaves the immediate picking mode for explicit manual input.
        Invoke-ModelingKey (Get-ModelingField $editor $card 0) Escape
        Assert ($card.FindName('Fields').Items.Count -eq 9 -and $axisX.Points.Count -eq 2 -and
            $axisY.Points.Count -eq 2 -and $axisZ.Points.Count -eq 2 -and -not $draft.Content) 'Basis not shown as auxiliary axes.'
        $preset = $card.FindName('BasisPreset')
        $direction = Get-ModelingField $editor $card 3
        Set-ModelingInput $direction '=1'
        Assert ($card.GetType().GetMethod('FinishInlineInput', $flags).Invoke($card, $null) -and
            $preset.SelectedIndex -eq 3 -and $axisZ.Points[1].X -gt $axisZ.Points[0].X) 'Axis formula did not refresh custom preset.'
        $preset.SelectedIndex = 0
        Assert ($preset.SelectedIndex -eq 0 -and $axisZ.Points[1].X -eq $axisZ.Points[0].X) 'XY preset failed to reset formula.'
        $direction = Get-ModelingField $editor $card 3
        Set-ModelingInput $direction '=1+'
        $preset.SelectedIndex = 2
        Assert ($preset.SelectedIndex -eq 0 -and $direction.Text -ceq '=1+') 'Rejected formula left preset inconsistent.'
        Invoke-ModelingKey $direction Escape
        if ($direction.Text -ceq '=1+') { Invoke-ModelingKey $direction Escape }

        (Get-ModelingField $editor $card 5).Text = '0'
        Assert ($axisZ.Points.Count -eq 0) 'Zero direction still displayed.'
        Confirm-ModelingDraftAtEmptyPixel $editor $scene
        Assert ([IO.File]::ReadAllText($lua) -ceq $source -and $card.IsVisible) 'Invalid basis was published.'
        $card.FindName('BasisPreset').SelectedIndex = 2
        Assert ($axisZ.Points[1].X -gt $axisZ.Points[0].X -and $axisZ.Points[0].Z -eq $axisZ.Points[1].Z) 'YZ preset did not direct Z along X.'
        (Get-ModelingField $editor $card 0).Text = '20'
        Confirm-ModelingDraftAtEmptyPixel $editor $scene
        $saved = [IO.File]::ReadAllText($lua)
        Assert ($saved.Contains('local placement_1 = Placement3D(Point3D(20, 0, 0), Vector3D(1, 0, 0), Vector3D(0, 1, 0))') -and
            -not $saved.Contains('AddSolid(placement_1)') -and $saved.Contains('-- Basis fixture: keep neighbor')) 'Basis Lua incorrect or published as body.'
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not reopen saved basis.'
        $row = $tree.Items | Where-Object Caption -ceq 'Система координат'
        Assert ($row.Node.Name -ceq 'placement_1') 'Basis node not restored.'
        Click-ModelingButton $palette.FindName('CreateCylinderButton')
        Assert ($card.FindName('Fields').Items.Label -contains 'Система координат' -and
            -not $card.FindName('PickPointButton').IsVisible -and $card.Items.Count -eq 1) 'The basis selector must be in the body table without a separate button or tab.'
        $reference = Get-ModelingPlacementChoice $editor $card
        Assert ($card.SelectedItem.Header -ceq 'Параметры тела' -and $reference.Items.Count -eq 2 -and
            $reference.SelectedItem.Name -ceq 'Глобальные координаты') 'Body table did not show global and named bases.'
        Select-ModelingPlacement $editor $card 'placement_1'
        Assert ($card.FindName('Fields').Items.Count -eq 4) 'Shared basis still exposed duplicate XYZ fields.'
        (Get-ModelingField $editor $card 0).Text = '20'
        (Get-ModelingField $editor $card 1).Text = '120'
        $bounds = $draft.Content.Bounds
        Assert ([Math]::Abs($bounds.X - 20) -lt 1e-8 -and [Math]::Abs($bounds.SizeX - 120) -lt 1e-8 -and
            [Math]::Abs($bounds.SizeY - 40) -lt 1e-8 -and [Math]::Abs($bounds.SizeZ - 40) -lt 1e-8) 'Cylinder did not follow local Z along X.'
        Invoke-ModelingKey (Get-ModelingField $editor $card 1) Enter
        $savedCylinder = [IO.File]::ReadAllText($lua)
        Assert ($savedCylinder.Contains('CreateRightCircularCylinder(20, 120, placement_1)') -and
            $savedCylinder.Contains('AddSolid(cylinder_1)') -and -not $savedCylinder.Contains('AddSolid(placement_1)')) 'Cylinder reference incorrect.'
        Assert ((Invoke-TestStyleTemplateOpen $editor $folder) -and $accepted.Content.Children.Count -eq 1) 'Named placement body did not reopen.'
        $bounds = $accepted.Content.Bounds
        Assert ([Math]::Abs($bounds.X - 20) -lt 1e-8 -and [Math]::Abs($bounds.SizeX - 120) -lt 1e-8) 'Reopened named placement changed orientation.'
        $row = $tree.Items | Where-Object Caption -ceq 'Система координат'
        $bodyRow = $tree.Items | Where-Object { $_.Node.Name -ceq 'cylinder_1' }
        Select-ConstructionRow $tree $row ([Windows.Input.ModifierKeys]::None)
        Select-ConstructionRow $tree $bodyRow ([Windows.Input.ModifierKeys]::Control)
        $editor.UpdateLayout()
        Assert ($row.IsSelectedInSet -and $bodyRow.IsSelectedInSet -and
            $axisZ.Points.Count -eq 2 -and $axisZ.Points[0].X -eq 20 -and $accepted.Content.Children.Count -eq 1) 'Selecting body and basis together lost a selection or its display.'
        Select-ConstructionRow $tree $bodyRow ([Windows.Input.ModifierKeys]::Control)
        $editor.UpdateLayout()
        Assert ($row.IsSelectedInSet -and -not $bodyRow.IsSelectedInSet -and $axisZ.Points.Count -eq 2) 'Reducing multiselection lost basis.'
        Select-ModelingNode $editor $tree 'placement_1'
        $origin = Get-ModelingField $editor $card 0
        $origin.Text = '60'
        Confirm-ModelingDraftAtEmptyPixel $editor $scene
        Assert ([Math]::Abs($accepted.Content.Bounds.X - 60) -lt 1e-8 -and
            [IO.File]::ReadAllText($lua).Contains('CreateRightCircularCylinder(20, 120, placement_1)')) 'Editing named basis did not update its cylinder.'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $savedCylinder -and [Math]::Abs($accepted.Content.Bounds.X - 20) -lt 1e-8) 'Basis edit was not one Undo step.'

        # A temporary choice of shared basis must not discard the original independent origin.
        $parameters = $originalJson | ConvertFrom-Json
        $parameters.styleParameters = @(@{ name = 'Dimensions'; text = 'Габариты'; params = @(
            @{ name = 'Offset'; text = 'Смещение'; type = 'Length'; default = 20 }
        ) })
        [IO.File]::WriteAllText($json, ($parameters | ConvertTo-Json -Depth 8))
        $fixture = @'
local offset = Style.GetParameterValues()["Dimensions"]["Offset"]
local placement_1 = Placement3D(Point3D(offset, 0, 0), Vector3D(1, 0, 0), Vector3D(0, 1, 0))
local cylinder_1 = CreateRightCircularCylinder(20, 120, placement_1)
local cylinder_2 = CreateRightCircularCylinder(30, 50, Placement3D(Point3D(offset / 2, 200, 0), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))
local result = ModelGeometry()
result:AddSolid(cylinder_1)
result:AddSolid(cylinder_2)
Style.SetDetailedGeometry(result)
'@
        [IO.File]::WriteAllText($lua, $fixture)
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not open shared origin fixture.'
        Select-ModelingNode $editor $tree 'cylinder_2'
        Assert ((Get-ModelingPlacementChoice $editor $card).SelectedItem.Name -ceq 'Встроенная СК (Lua)') 'Saved inline placement was labelled global.'
        $beforeBounds = $draft.Content.Bounds
        Select-ModelingPlacement $editor $card 'placement_1'
        Select-ModelingPlacement $editor $card 'Встроенная СК (Lua)'
        Assert ((Get-ModelingPlacementChoice $editor $card).SelectedItem.Name -ceq 'Встроенная СК (Lua)' -and
            $draft.Content.Bounds -eq $beforeBounds -and [IO.File]::ReadAllText($lua) -ceq $fixture) 'Temporary named choice lost original origin/formula.'
        Close-ModelingCard $editor $card

        Select-ModelingNode $editor $tree 'placement_1'
        Assert ($axisZ.Points.Count -eq 2 -and $axisZ.Points[0].X -eq 20) 'Saved basis not displayed.'
        $trials = $editor.FindName('SizeTrials')
        $enabled = $trials.FindName('TrialEnabled')
        $editor.FindName('InspectorTabs').SelectedItem = $editor.FindName('SizeTrialTab')
        $enabled.IsChecked = $true
        Set-ModelingInput (Get-TrialInput $editor $trials 'Габариты / Смещение') '60'
        Assert ($axisZ.Points.Count -eq 2 -and $axisZ.Points[0].X -eq 60) "Trial displayed stale saved axes (points=$($axisZ.Points.Count))."
        $trialCylinder = @($accepted.Content.Children | Where-Object { [Math]::Abs($_.Bounds.SizeX - 120) -lt 1e-8 })
        Assert ($trialCylinder.Count -eq 1 -and [Math]::Abs($trialCylinder[0].Bounds.X - 60) -lt 1e-8) "Trial cylinder did not use provisional origin: $($accepted.Content.Children.Bounds); $($trials.FindName('TrialError').Text)"
        Assert ([IO.File]::ReadAllText($lua) -ceq $fixture) 'Trial changed Lua.'
        $enabled.IsChecked = $false
        Assert ($axisZ.Points.Count -eq 2 -and $axisZ.Points[0].X -eq 20 -and
            [IO.File]::ReadAllText($lua) -ceq $fixture) 'Leaving trial did not restore saved axes.'

        Select-ModelingNode $editor $tree 'cylinder_1'
        Select-ModelingPlacement $editor $card 'Глобальные координаты'
        Assert ($draft.Content.Bounds.Z -eq 0 -and $draft.Content.Bounds.SizeZ -eq 120) 'Global placement did not restore the world axes.'
        Confirm-ModelingDraftAtEmptyPixel $editor $scene
        $detached = [IO.File]::ReadAllText($lua)
        Assert ($detached.Contains('CreateRightCircularCylinder(20, 120, Placement3D(Point3D(0, 0, 0)') -and
            $detached.Contains('local placement_1 = Placement3D')) 'Global placement change was not saved atomically.'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $fixture) 'Global placement was not one Undo step.'

        # An explicitly written identity placement is semantically global.
        # Merely inspecting or editing dimensions must retain its source expression.
        $identity = @'
local body = CreateBlock(100,100,100, Placement3D(Point3D(0,0,0), Vector3D(0,0,1), Vector3D(1,0,0)))
local result = ModelGeometry()
result:AddSolid(body)
Style.SetDetailedGeometry(result)
'@
        [IO.File]::WriteAllText($lua, $identity)
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not open inline identity fixture.'
        Select-ModelingNode $editor $tree 'body'
        Assert ((Get-ModelingPlacementChoice $editor $card).SelectedItem.Name -ceq 'Глобальные координаты' -and
            [IO.File]::ReadAllText($lua) -ceq $identity) 'Inline world frame was not recognized without a rewrite.'
        $field = Get-ModelingField $editor $card 0
        Set-ModelingInput $field '120'
        Finish-ModelingInput $field
        Assert ([IO.File]::ReadAllText($lua).Contains('CreateBlock(120,100,100, Placement3D(Point3D(0,0,0), Vector3D(0,0,1), Vector3D(1,0,0)))')) 'Editing dimensions rewrote explicit global placement.'
        [IO.File]::WriteAllText($lua, $fixture)

        # A stale saved parameter snapshot must stop single-field binding/conversion too.
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not reopen snapshot fixture.'
        Select-ModelingNode $editor $tree 'cylinder_1'
        $parameters.styleParameters[0].params += @{ name = 'Other'; text = 'Другой'; type = 'Length'; default = 30 }
        [IO.File]::WriteAllText($json, ($parameters | ConvertTo-Json -Depth 8))
        $commit = $editor.GetType().GetMethod('CommitFieldInput', $flags)
        $problem = $commit.Invoke($editor, @(0, '=Габариты.Смещение'))
        Assert ($problem -and [IO.File]::ReadAllText($lua) -ceq $fixture) 'Binding a named-placement body ignored an external JSON change.'


        $late = @'
local body = CreateBlock(100, 100, 100)
local placement_1 = Placement3D(Point3D(50, 0, 0), Vector3D(0, 0, 1), Vector3D(1, 0, 0))
local g = ModelGeometry()
g:AddSolid(body)
Style.SetDetailedGeometry(g)
'@
        [IO.File]::WriteAllText($lua, $late)
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not open prior LCE late basis.'
        Select-ModelingNode $editor $tree 'body'
        Select-ModelingPlacement $editor $card 'placement_1'
        Confirm-ModelingDraftAtEmptyPixel $editor $scene
        $promoted = [IO.File]::ReadAllText($lua)
        Assert ($promoted.IndexOf('local placement_1') -lt $promoted.IndexOf('local body') -and
            $promoted.Contains('CreateBlock(100, 100, 100, placement_1)') -and $accepted.Content.Bounds.X -eq 0) 'Late generated basis could not safely bind earlier body.'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $late) 'Promoting and binding one basis was not a single undo.'
    } finally {
        $lastPreset.SetValue($card, $originalPreset)
        [IO.File]::WriteAllText($json, $originalJson)
        [IO.File]::WriteAllText($lua, $originalLua)
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not restore template after basis checks.'
    }
}
