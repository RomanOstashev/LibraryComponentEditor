function Test-ScaleActions($editor, [string]$json, [string]$lua, [string]$source) {
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $folder = [IO.Path]::GetDirectoryName($json)
    $root = $editor.FindName('Constructions')
    $palette = $editor.FindName('ModelingTools')
    $clone = $palette.FindName('CloneButton')
    $scale = $palette.FindName('ScaleButton')
    $card = $editor.FindName('ModelingDraft')
    $apply = $card.FindName('ApplyButton')
    $scene = $editor.FindName('Scene')
    $previewBody = $scene.FindName('DraftGeometry')
    $scalePoints = $scene.GetType().GetField('_scalePoints', $flags)
    $scaleOverlay = $scene.FindName('ScalePointsOverlay')
    Assert ($scale.IsEnabled -and $scale.IsVisible) 'Body scale action is unavailable.'
    Assert ($clone.ToolTip -ceq 'Копировать (Shift+C)' -and [Windows.Automation.AutomationProperties]::GetName($clone) -ceq 'Копировать' -and
        $scale.ToolTip -ceq 'Масштабировать (Shift+S)' -and [Windows.Automation.AutomationProperties]::GetName($scale) -ceq 'Масштабировать') 'Action labels contain redundant body wording.'
    Invoke-LceShortcut $editor $editor.FindName("Constructions") S Shift
    Assert (-not $apply.IsVisible -and -not $card.FindName('CancelButton').IsVisible) 'Scale exposes Apply or Cancel buttons.'
    Set-ModelingInput (Get-ModelingField $editor $card 0) '40'
    Set-ModelingInput (Get-ModelingField $editor $card 3) '0'
    Assert (-not $apply.IsEnabled -and [IO.File]::ReadAllText($lua) -ceq $source) 'Zero scale was accepted.'
    Confirm-ModelingDraftAtEmptyPixel $editor $scene
    Assert ([IO.File]::ReadAllText($lua) -ceq $source -and $card.IsVisible -and -not $apply.IsEnabled) 'Invalid Scale click changed source or discarded its draft.'
    Set-ModelingInput (Get-ModelingField $editor $card 3) '2'
    $bounds = $previewBody.Content.Bounds
    Assert ($bounds.X -eq -120 -and $bounds.SizeX -eq 160 -and $bounds.SizeY -eq 80 -and $bounds.SizeZ -eq 100) 'Scale did not preserve fixed X=40 or other extents.'
    $points = @($scalePoints.GetValue($scene))
    Assert ($points.Count -eq 1 -and $points[0].Item1.X -eq 40 -and $scaleOverlay.Children.Count -eq 1) 'Scale draft did not display the fixed point.'
    Test-ScaleDraftVisibility $editor $json $lua 40
    Confirm-ModelingDraftAtEmptyPixel $editor $scene
    $scaledSource = [IO.File]::ReadAllText($lua)
    Assert-ActionIcon $scale 'ScaleActionIcon' 22
    Assert ($scaledSource -ceq $source.Replace('CreateBlock(80, 80, 100)', 'CreateBlock(80, 80, 100):Scale(Point3D(40, 0, 0), 2, 1, 1)')) 'Scale altered source dimensions or unrelated text.'
    Assert ($card.SelectedItem.Header -ceq 'Масштабирование') 'Scale action card did not open after commit.'
    Assert (@($scalePoints.GetValue($scene)).Count -eq 1 -and $scaleOverlay.Children.Count -eq 1) 'Saved Scale selection did not display its point.'
    Set-ModelingInput (Get-ModelingField $editor $card 0) '60'
    Finish-ModelingInput (Get-ModelingField $editor $card 0)
    Test-ScaleDraftVisibility $editor $json $lua 60
    Invoke-ModelingKey $scene Escape
    Assert ([IO.File]::ReadAllText($lua) -ceq $scaledSource -and
        @($scalePoints.GetValue($scene)).Count -eq 1 -and $scalePoints.GetValue($scene)[0].Item1.X -eq 40) 'Cancel did not restore the saved scale point.'
    Click-ModelingButton $editor.FindName('UndoModelingButton')
    Assert ([IO.File]::ReadAllText($lua) -ceq $source) 'Undo did not restore scale source.'
    Click-ModelingButton $editor.FindName('RedoModelingButton')
    Assert ([IO.File]::ReadAllText($lua) -ceq $scaledSource) 'Redo did not restore scale.'
    Click-ModelingButton $editor.FindName('UndoModelingButton')
    Select-ModelingNode $editor $root 'block'
    # Reopen scaled cylinder to check the analytic normal is perpendicular
    # to its stretched tangent, rather than transformed like a displacement.
    $cylinderScaled = $source.Replace('Vector3D(1, 0, 0)))', 'Vector3D(1, 0, 0))):Scale(Point3D(0, 300, 0), 2, 1, 1)')
    [IO.File]::WriteAllText($lua, $cylinderScaled)
    Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not reopen scaled cylinder.'
    $cylinderRow = $root.Items | Where-Object { $_.Node.Name -ceq 'cylinder' }
    $scaleRow = $cylinderRow.Inputs | Where-Object { $_.Node.Operation -ceq 'Scale' }
    $src = $editor.FindName('SourcesPane')
    $shape = $src.GetType().GetMethod('GetWorkingBody', $flags).Invoke($src, @($scaleRow.Node.Id))
    $previewType = $editor.GetType().Assembly.GetType('LibraryComponentEditor.ModelingWorkspace.PrimitivePreview')
    $surfaceAt = $previewType.GetMethod('PortSurfaceAt', [Reflection.BindingFlags]'Static, NonPublic')
    $d = 20 / [Math]::Sqrt(2)
    $hit = [Windows.Media.Media3D.Point3D]::new(2 * $d, 300 + $d, 30)
    $surface = $surfaceAt.Invoke($null, @($shape, $hit, $false))
    $expected = [Windows.Media.Media3D.Vector3D]::new(1, 2, 0)
    $expected.Normalize()
    Assert ($surface.Item1 -eq $hit -and ($surface.Item2 - $expected).Length -lt 1e-8) 'Nonuniform scale transformed the surface normal as a direction.'
    # Fixed points are actual Scale arguments, not body-local points that
    # subsequent Shift or Rotate can carry to a different world coordinate.
    $chainSource = $source.Replace('CreateBlock(80, 80, 100)', 'CreateBlock(80, 80, 100):Scale(Point3D(radius, 0, 0), 2, 1, 1):Shift(100, 0, 0):Rotate(Axis3D(Point3D(0, 0, 0), Vector3D(0, 0, 1)), math.rad(90)):Scale(Point3D(0, 30, 0), 1, 2, 1)')
    [IO.File]::WriteAllText($lua, $chainSource)
    Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not reopen chained scale fixture.'
    Clear-ConstructionSelection $root
    Select-ModelingNode $editor $root 'block'
    $points = @($scalePoints.GetValue($scene) | ForEach-Object Item1)
    Assert ($points.Count -eq 2 -and @($points | Where-Object { $_.X -eq 20 -and $_.Y -eq 0 }).Count -eq 1 -and
        @($points | Where-Object { $_.X -eq 0 -and $_.Y -eq 30 }).Count -eq 1) 'Scale points were transformed, or a chain point was omitted.'
    $trials = $editor.FindName('SizeTrials')
    $editor.FindName('InspectorTabs').SelectedItem = $editor.FindName('SizeTrialTab')
    $trials.FindName('TrialEnabled').IsChecked = $true
    Set-ModelingInput (Get-TrialInput $editor $trials 'Габариты / Радиус') '25'
    $trialPoints = @($scalePoints.GetValue($scene) | ForEach-Object Item1)
    Assert (@($trialPoints | Where-Object { $_.X -eq 25 -and $_.Y -eq 0 }).Count -eq 1 -and
        [IO.File]::ReadAllText($lua) -ceq $chainSource) 'Scale marker did not follow trial geometry or changed source.'
    Click-ModelingButton $trials.FindName('ResetTrialsButton')
    $trials.FindName('TrialEnabled').IsChecked = $false
    $blockRow = $root.Items | Where-Object { $_.Node.Name -ceq 'block' }
    Toggle-ConstructionVisibility $editor $blockRow
    Assert ($scaleOverlay.Children.Count -eq 0) 'Hidden selected body retained the scale point overlay.'
    Toggle-ConstructionVisibility $editor $blockRow
    Assert ($scaleOverlay.Children.Count -eq 2) 'Showing selected body did not restore scale points.'
    Clear-ConstructionSelection $root
    Select-ModelingNode $editor $root 'cylinder'
    Assert ($scaleOverlay.Children.Count -eq 0) 'Scale points persisted after selection changed.'

    Test-ScaleSnapshotRefresh $editor $json $lua $source
    Test-SmallScaleGeometry $editor $json $lua

    [IO.File]::WriteAllText($lua, $source)
    Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not restore transform fixture.'
    Select-ModelingNode $editor $root 'block'
}


function Test-ScaleDraftVisibility($editor, [string]$json, [string]$lua, [double]$fixedX) {
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $tree = $editor.FindName('Constructions')
    $card = $editor.FindName('ModelingDraft')
    $scene = $editor.FindName('Scene')
    $pointsField = $scene.GetType().GetField('_scalePoints', $flags)
    $overlay = $scene.FindName('ScalePointsOverlay')
    $draftProperty = $card.GetType().GetProperty('Draft', $flags)
    $draft = $draftProperty.GetValue($card)
    $source = [IO.File]::ReadAllText($lua)
    $parameters = [IO.File]::ReadAllText($json)
    $ownBody = $tree.Items | Where-Object { $_.Node.Name -ceq 'block' }
    $otherBody = $tree.Items | Where-Object { $_.Node.Name -ceq 'cylinder' }
    foreach ($row in @($otherBody, $ownBody)) {
        Toggle-ConstructionVisibility $editor $row
        $points = @($pointsField.GetValue($scene))
        if ($row -eq $ownBody) {
            Assert ($points.Count -eq 0 -and $overlay.Children.Count -eq 0) 'Hiding the Scale draft body retained its fixed point.'
        } else {
            Assert ($points.Count -eq 1 -and $points[0].Item1.X -eq $fixedX -and $points[0].Item2 -and
                $overlay.Children.Count -eq 1) 'Hiding an unrelated body replaced the uncommitted fixed point.'
        }
        Toggle-ConstructionVisibility $editor $row
        $points = @($pointsField.GetValue($scene))
        Assert ($points.Count -eq 1 -and $points[0].Item1.X -eq $fixedX -and $points[0].Item2 -and
            $overlay.Children.Count -eq 1) 'Showing a body did not restore the uncommitted Scale fixed point.'
        Assert ([object]::ReferenceEquals($draft, $draftProperty.GetValue($card)) -and
            [IO.File]::ReadAllText($lua) -ceq $source -and [IO.File]::ReadAllText($json) -ceq $parameters) 'Visibility changed the Scale draft or persisted source.'
    }
}


function Test-SmallScaleGeometry($editor, [string]$json, [string]$lua) {
    $fixture = @'
local tiny = CreateBlock(100,100,100)
local thin = CreateRightCircularCone(100,100,Placement3D(Point3D(300,0,0),Vector3D(0,0,1),Vector3D(1,0,0))):Scale(Point3D(300,0,0),1,1,1e-8)
local collapsed = CreateBlock(100,100,100):Scale(Point3D(0,0,0),1e-5,1e-5,1e-5):Shift(1e20,0,0)
local shifted = CreateBlock(10,10,10):Shift(1e20,0,0)
local geometry = ModelGeometry()
geometry:AddSolid(tiny)
geometry:AddSolid(thin)
geometry:AddSolid(collapsed)
geometry:AddSolid(shifted)
Style.SetDetailedGeometry(geometry)
'@
    [IO.File]::WriteAllText($lua, $fixture)
    Open-TestStyleTemplate $editor ([IO.Path]::GetDirectoryName($json))
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $tree = $editor.FindName('Constructions')
    $card = $editor.FindName('ModelingDraft')
    $scene = $editor.FindName('Scene')
    $accepted = $scene.FindName('AcceptedGeometry')
    Assert ($accepted.Content.Children.Count -eq 2) "Valid thin cone or block is missing, or collapsed geometry was rendered (children=$($accepted.Content.Children.Count))."
    Assert ($editor.FindName('ConstructionSourceStatus').Text -match 'shifted') 'A collapsed pure Shift did not report the missing mesh.'
    Select-ModelingNode $editor $tree 'tiny'
    Click-ModelingButton ($editor.FindName('ModelingTools').FindName('ShiftButton'))
    Set-ModelingInput (Get-ModelingField $editor $card 0) '1e20'
    Assert (-not $card.FindName('ApplyButton').IsEnabled -and -not $scene.FindName('DraftGeometry').Content) 'An overflowing Shift displayed a degenerate preview.'
    Submit-ModelingBody $editor $card
    Assert ([IO.File]::ReadAllText($lua) -ceq $fixture -and -not $editor.FindName('UndoModelingButton').IsEnabled -and $card.IsVisible) 'An invalid Shift changed the source or history.'
    Invoke-ModelingKey $scene Escape
    if ($card.IsVisible) { Close-ModelingCard $editor $card }
    Clear-ConstructionSelection $tree
    Select-ModelingNode $editor $tree 'tiny'
    Click-ModelingButton ($editor.FindName('ModelingTools').FindName('ScaleButton'))
    for ($i = 3; $i -lt 6; $i++) {
        Set-ModelingInput (Get-ModelingField $editor $card $i) '0.00001'
    }
    $draftBounds = $scene.FindName('DraftGeometry').Content.Bounds
    Assert ([Math]::Abs($draftBounds.SizeX - 0.001) -lt 1e-10 -and
        [Math]::Abs($draftBounds.SizeY - 0.001) -lt 1e-10 -and
        [Math]::Abs($draftBounds.SizeZ - 0.001) -lt 1e-10) 'Small nonsingular Scale has no valid preview.'
    Confirm-ModelingDraftAtEmptyPixel $editor $scene
    Assert ([IO.File]::ReadAllText($lua) -cne $fixture -and $editor.FindName('UndoModelingButton').IsEnabled) 'Small valid Scale failed to persist.'
    Clear-ConstructionSelection $tree
    $small = @($accepted.Content.Children | Where-Object { [Math]::Abs($_.Bounds.SizeX - 0.001) -lt 1e-10 })
    Assert ($small.Count -eq 1 -and $accepted.Content.Children.Count -eq 2) 'Small valid body or thin cone disappeared after commit.'

    $sourcePane = $editor.FindName('SourcesPane')
    $getBody = $sourcePane.GetType().GetMethod('GetWorkingBody', $flags)
    $previewType = $editor.GetType().Assembly.GetType('LibraryComponentEditor.ModelingWorkspace.PrimitivePreview')
    $surfaceAt = $previewType.GetMethod('PortSurfaceAt', [Reflection.BindingFlags]'Static, NonPublic')
    foreach ($case in @(@('tiny', [Windows.Media.Media3D.Point3D]::new(0,0,0)), @('thin', [Windows.Media.Media3D.Point3D]::new(300,0,0)))) {
        $row = $tree.Items | Where-Object { $_.Node.Name -ceq $case[0] }
        $action = $row.Inputs | Where-Object { $_.Node.Operation -ceq 'Scale' }
        $shape = $getBody.Invoke($sourcePane, @($action.Node.Id))
        $surface = $surfaceAt.Invoke($null, @($shape, $case[1], $true))
        Assert ($null -ne $surface -and ($surface.Item1 - $case[1]).Length -lt 1e-10 -and
            $surface.Item2 -eq [Windows.Media.Media3D.Vector3D]::new(0,0,-1)) 'Valid base plane could not host a port after a small Scale.'
        if ($case[0] -eq 'thin') {
            $apex = [Windows.Media.Media3D.Point3D]::new(300,0,1e-6)
            Assert ($null -eq $surfaceAt.Invoke($null, @($shape, $apex, $true))) 'Thin cone apex acquired a fictitious normal.'
        }
    }
}


function Test-ScaleSnapshotRefresh($editor, [string]$json, [string]$lua, [string]$source) {
    $originalJson = [IO.File]::ReadAllText($json)
    $fixture = $source.Replace('CreateBlock(80, 80, 100)', 'CreateBlock(80, 80, 100):Scale(Point3D(radius, 0, 0), 2, 1, 1)')
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $folder = [IO.Path]::GetDirectoryName($json)
    $tree = $editor.FindName('Constructions')
    $card = $editor.FindName('ModelingDraft')
    $scene = $editor.FindName('Scene')
    $palette = $editor.FindName('ModelingTools')
    $parametersView = $editor.FindName('SourcesPane').FindName('ParametersSource')
    $draftProperty = $card.GetType().GetProperty('Draft', $flags)
    $parameters = $originalJson | ConvertFrom-Json
    $radius = (($parameters.styleParameters | Where-Object name -ceq 'Dimensions').params | Where-Object name -ceq 'Radius')
    try {
        [IO.File]::WriteAllText($lua, $fixture)
        Open-TestStyleTemplate $editor $folder
        $scaleRow = ($tree.Items | Where-Object { $_.Node.Name -ceq 'block' }).Inputs | Where-Object { $_.Node.Operation -ceq 'Scale' }
        Select-ModelingNode $editor $tree $scaleRow.Node.Name
        $draft = $draftProperty.GetValue($card)
        $target = $draft.GetType().GetProperty('TargetId', $flags)
        $snapshot = $draft.GetType().GetProperty('ModelParameterSnapshot', $flags)
        $radius.default = 25
        $parametersView.FindName('Code').Text = $parameters | ConvertTo-Json -Depth 8
        Save-Source $parametersView
        $updated = $draftProperty.GetValue($card)
        Assert ($target.GetValue($updated) -eq $scaleRow.Node.Id -and
            $snapshot.GetValue($updated) -ceq [IO.File]::ReadAllText($json) -and
            [IO.File]::ReadAllText($lua) -ceq $fixture) 'Clean saved Scale card retained a stale parameter snapshot or rewrote Lua.'
        Set-ModelingInput (Get-ModelingField $editor $card 3) '3'
        Confirm-ModelingDraftAtEmptyPixel $editor $scene
        $accepted = [IO.File]::ReadAllText($lua)
        Assert ($accepted.Contains('Scale(Point3D(radius, 0, 0), 3, 1, 1)') -and
            $editor.FindName('UndoModelingButton').IsEnabled) 'A refreshed Scale card could not apply one edit.'

        Set-ModelingInput (Get-ModelingField $editor $card 3) '4'
        Finish-ModelingInput (Get-ModelingField $editor $card 3)
        $dirtyDraft = $draftProperty.GetValue($card)
        $oldSnapshot = $snapshot.GetValue($dirtyDraft)
        $radius.default = 30
        $parametersView.FindName('Code').Text = $parameters | ConvertTo-Json -Depth 8
        Save-Source $parametersView
        $savedJson = [IO.File]::ReadAllText($json)
        Assert ($snapshot.GetValue($draftProperty.GetValue($card)) -ceq $oldSnapshot -and
            $oldSnapshot -cne $savedJson) 'Dirty Scale draft silently adopted different saved parameters.'
        Confirm-ModelingDraftAtEmptyPixel $editor $scene
        Assert ([IO.File]::ReadAllText($lua) -ceq $accepted -and [IO.File]::ReadAllText($json) -ceq $savedJson -and
            $card.IsVisible -and -not $card.FindName('ApplyButton').IsEnabled) 'A stale dirty Scale committed or discarded user input.'
        Invoke-ModelingKey $scene Escape
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $fixture -and [IO.File]::ReadAllText($json) -ceq $savedJson -and
            -not $editor.FindName('UndoModelingButton').IsEnabled) 'Rejected stale Scale consumed or inserted a history step.'

        Clear-ConstructionSelection $tree
        Select-ModelingNode $editor $tree 'block'
        Click-ModelingButton ($palette.FindName('ScaleButton'))
        $radius.default = 35
        $parametersView.FindName('Code').Text = $parameters | ConvertTo-Json -Depth 8
        Save-Source $parametersView
        Assert ($null -eq $draftProperty.GetValue($card) -and [IO.File]::ReadAllText($lua) -ceq $fixture -and
            $palette.FindName('ScaleButton').IsEnabled) 'Clean new Scale became a detached action instead of closing after model refresh.'
    } finally {
        [IO.File]::WriteAllText($json, $originalJson)
        [IO.File]::WriteAllText($lua, $source)
        Open-TestStyleTemplate $editor $folder
    }
}
