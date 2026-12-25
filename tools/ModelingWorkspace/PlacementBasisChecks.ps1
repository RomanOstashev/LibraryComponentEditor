function Test-PlacementBasis($editor, [string]$json, [string]$lua) {
    $originalLua = [IO.File]::ReadAllText($lua)
    $originalJson = [IO.File]::ReadAllText($json)
    $source = '-- Basis fixture: keep neighbor' + [Environment]::NewLine
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $folder = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $palette = $editor.FindName('ModelingTools')
    $button = $palette.FindName('CreatePlacementButton')
    $card = $editor.FindName('ModelingDraft')
    $tree = $editor.FindName('Constructions')
    $scene = $editor.FindName('Scene')
    $draft = $scene.FindName('DraftGeometry')
    $accepted = $scene.FindName('AcceptedGeometry')
    $axisZ = $scene.FindName('LocalBasisZ')
    $axisX = $scene.FindName('LocalBasisX')
    $axisY = $scene.FindName('LocalBasisY')
    try {
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not open placement fixture.'
        Assert ($button.IsEnabled -and $button.ToolTip -ceq 'Система координат') 'Basis tool unavailable.'
        Assert-ActionIcon $button 'ConstructionPlacementIcon' 22
        Click-ModelingButton $button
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
        Assert ($open.Invoke($editor, $folder)) 'Could not reopen saved basis.'
        $row = $tree.Items | Where-Object Caption -ceq 'Система координат'
        Assert ($row.Node.Name -ceq 'placement_1') 'Basis node not restored.'
        Click-ModelingButton $palette.FindName('CreateCylinderButton')
        $reference = $card.FindName('PlacementReferenceChoice')
        $editor.UpdateLayout()
        Assert (-not $reference.IsVisible) 'Shared basis dropdown was shown on body parameters.'
        Click-ModelingButton $card.FindName('PickPointButton')
        $editor.UpdateLayout()
        Assert ($card.SelectedItem.Header -ceq 'Система координат' -and $card.FindName('PlacementReferencePanel').Visibility -eq [Windows.Visibility]::Visible) "Placement tab did not show dropdown: $($card.SelectedItem.Header), $($card.FindName('PlacementReferencePanel').Visibility)."
        Assert ($reference.Items.Count -eq 2) "Named placement choice missing: $($reference.Items.Count)."
        $reference.SelectedIndex = 1
        Assert ($card.FindName('Fields').Visibility -eq [Windows.Visibility]::Collapsed) 'Shared basis still exposed duplicate XYZ fields.'
        (Get-ModelingField $editor $card 0).Text = '20'
        (Get-ModelingField $editor $card 1).Text = '120'
        $bounds = $draft.Content.Bounds
        Assert ([Math]::Abs($bounds.X - 20) -lt 1e-8 -and [Math]::Abs($bounds.SizeX - 120) -lt 1e-8 -and
            [Math]::Abs($bounds.SizeY - 40) -lt 1e-8 -and [Math]::Abs($bounds.SizeZ - 40) -lt 1e-8) 'Cylinder did not follow local Z along X.'
        Invoke-ModelingKey (Get-ModelingField $editor $card 1) Enter
        $savedCylinder = [IO.File]::ReadAllText($lua)
        Assert ($savedCylinder.Contains('CreateRightCircularCylinder(20, 120, placement_1)') -and
            $savedCylinder.Contains('AddSolid(cylinder_1)') -and -not $savedCylinder.Contains('AddSolid(placement_1)')) 'Cylinder reference incorrect.'
        Assert ($open.Invoke($editor, $folder) -and $accepted.Content.Children.Count -eq 1) 'Named placement body did not reopen.'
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
        Assert ($open.Invoke($editor, $folder)) 'Could not open shared origin fixture.'
        Select-ModelingNode $editor $tree 'cylinder_2'
        $origin = (Get-ModelingField $editor $card 2).Text
        Assert ($origin -like '=*') 'Own origin formula missing.'
        $beforeBounds = $draft.Content.Bounds
        $reference.SelectedIndex = 1
        $reference.SelectedIndex = 0
        Assert ((Get-ModelingField $editor $card 2).Text -ceq $origin -and
            $draft.Content.Bounds -eq $beforeBounds -and [IO.File]::ReadAllText($lua) -ceq $fixture) 'Temporary named choice lost original origin/formula.'
        Close-ModelingCard $editor $card

        Select-ModelingNode $editor $tree 'placement_1'
        Assert ($axisZ.Points.Count -eq 2 -and $axisZ.Points[0].X -eq 20) 'Saved basis not displayed.'
        $trials = $editor.FindName('SizeTrials')
        $enabled = $trials.FindName('TrialEnabled')
        $editor.FindName('InspectorTabs').SelectedItem = $editor.FindName('SizeTrialTab')
        $enabled.IsChecked = $true
        Set-ModelingInput (Get-TrialInput $editor $trials 'Габариты / Смещение') '60'
        Assert ($axisZ.Points.Count -eq 0) "Trial displayed stale saved axes (points=$($axisZ.Points.Count))."
        $trialCylinder = @($accepted.Content.Children | Where-Object { [Math]::Abs($_.Bounds.SizeX - 120) -lt 1e-8 })
        Assert ($trialCylinder.Count -eq 1 -and [Math]::Abs($trialCylinder[0].Bounds.X - 60) -lt 1e-8) "Trial cylinder did not use provisional origin: $($accepted.Content.Children.Bounds); $($trials.FindName('TrialError').Text)"
        Assert ([IO.File]::ReadAllText($lua) -ceq $fixture) 'Trial changed Lua.'
        $enabled.IsChecked = $false
        Assert ($axisZ.Points.Count -eq 2 -and $axisZ.Points[0].X -eq 20 -and
            [IO.File]::ReadAllText($lua) -ceq $fixture) 'Leaving trial did not restore saved axes.'

        Select-ModelingNode $editor $tree 'cylinder_1'
        [void]$card.GetType().GetMethod('ShowPlacement', $flags).Invoke($card, $null)
        $reference.SelectedIndex = 0
        $pointButton = $card.FindName('PickPointButton')
        Assert ($pointButton.IsEnabled) 'Point picker unavailable after explicit detach.'
        Click-ModelingButton $pointButton
        $apply = $editor.GetType().GetMethod('ApplyWorkPlanePoint', $flags)
        [void]$apply.Invoke($editor, @([Windows.Media.Media3D.Point3D]::new(120, 80, 0)))
        $detached = [IO.File]::ReadAllText($lua)
        Assert ($detached.Contains('CreateRightCircularCylinder(20, 120, Placement3D(Point3D(120, 80, 0)') -and
            $detached.Contains('local placement_1 = Placement3D')) 'Detached body point was not saved atomically.'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $fixture) 'Point selection plus detach was not one Undo step.'

        # A stale saved parameter snapshot must stop single-field binding/conversion too.
        Assert ($open.Invoke($editor, $folder)) 'Could not reopen snapshot fixture.'
        Select-ModelingNode $editor $tree 'cylinder_1'
        $parameters.styleParameters[0].params += @{ name = 'Other'; text = 'Другой'; type = 'Length'; default = 30 }
        [IO.File]::WriteAllText($json, ($parameters | ConvertTo-Json -Depth 8))
        $commit = $editor.GetType().GetMethod('CommitFieldInput', $flags)
        $problem = $commit.Invoke($editor, @(0, '=Габариты.Смещение'))
        Assert ($problem -and [IO.File]::ReadAllText($lua) -ceq $fixture) 'Binding a named-placement body ignored an external JSON change.'


    } finally {
        [IO.File]::WriteAllText($json, $originalJson)
        [IO.File]::WriteAllText($lua, $originalLua)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore template after basis checks.'
    }
}
