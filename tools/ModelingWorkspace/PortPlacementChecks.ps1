function Test-PortPlacement($editor) {
    $folder = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString()))).FullName
    try {
        $json = Join-Path $folder 'parameters.json'
        $lua = Join-Path $folder 'script.lua'
        $parameters = '{"metadata":{"defaultName":"Port placement"},"ports":[{"name":"Control","text":"Control","flowDirection":"InletAndOutlet","systemCategories":["PowerCircuit"]},{"name":"Aux","text":"AAA","flowDirection":"InletAndOutlet","systemCategories":["PowerCircuit"]}],"styleParameters":[{"name":"Dimensions","text":"Dimensions","params":[{"name":"Width","text":"Width","type":"Length","default":800,"min":100,"max":1200}]}]}'
        $script = @'
-- Keep this comment
local block = CreateBlock(200, 200, 80)
local geometry = ModelGeometry()
geometry:AddSolid(block)
Style.SetDetailedGeometry(geometry)
'@
        [IO.File]::WriteAllText($json, $parameters)
        [IO.File]::WriteAllText($lua, $script)
        Open-TestStyleTemplate $editor $folder
        $editor.FindName('InspectorTabs').SelectedIndex = 2
        $ports = $editor.FindName('Ports')
        $list = $ports.FindName('PortList')
        $list.SelectedItem = $list.Items | Where-Object Name -ceq 'Control'
        $palette = $editor.FindName('ModelingTools')
        $button = $palette.FindName('PlacePortButton')
        $card = $editor.FindName('ModelingDraft')
        $root = $editor.FindName('Constructions')
        $flags = [Reflection.BindingFlags]'Instance, NonPublic'
        $commit = $card.GetType().GetMethod('FinishInlineInput', $flags)
        Assert $button.IsEnabled 'An existing port cannot be placed from the 3D palette.'
        Assert-ActionIcon $button 'PortPlacementIcon' 22
        $block = $palette.FindName('CreateBlockButton')
        $origin = $block.TranslatePoint([Windows.Point]::new(0, 0), $palette)
        $portOrigin = $button.TranslatePoint([Windows.Point]::new(0, 0), $palette)
        Assert ($origin.X -eq $portOrigin.X -and $portOrigin.Y -gt $origin.Y) 'The port icon is not below the block.'

        Invoke-LceShortcut $editor $list T "Control, Shift"
        $editor.UpdateLayout()
        Assert ($card.IsVisible -and [Windows.Controls.Grid]::GetRow($card) -eq 2 -and
            $card.SelectedItem.Header -ceq 'Параметры порта' -and $null -eq $card.FindName('PortCaption')) 'The port card must be under the tree without the port name.'
        $labels = $card.FindName('Fields').Items.Label
        Assert ($labels[3] -ceq 'Вектор Z: Соотношение X' -and $labels[6] -ceq 'Вектор X: Соотношение X' -and
            -not $card.FindName('ApplyButton').IsVisible -and -not $card.FindName('CancelButton').IsVisible) 'Wrong vector labels or visible confirmation buttons.'
        $scene = $editor.FindName('Scene')
        $viewport = $scene.FindName('Viewport')
        $camera = $viewport.Camera
        $originalPosition = $camera.Position
        $originalDirection = $camera.LookDirection
        $originalUp = $camera.UpDirection
        $pick = $scene.GetType().GetMethod('PickWorkPlanePoint', $flags)
        $picking = $scene.GetType().GetProperty('IsPickingWorkPlanePoint', $flags)
        $pointButton = $card.FindName('PickPointButton')
        try {
            Assert ($picking.GetValue($scene)) 'The port tool did not immediately start point picking.'
            $bounds = $scene.FindName('AcceptedGeometry').Content.Bounds
            $bodyX = $bounds.X + $bounds.SizeX / 2
            $bodyY = $bounds.Y + $bounds.SizeY / 2
            $camera.Position = [Windows.Media.Media3D.Point3D]::new($bodyX, $bodyY, 1200)
            $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(0, 0, -1200)
            $camera.UpDirection = [Windows.Media.Media3D.Vector3D]::new(0, 1, 0)
            $editor.UpdateLayout()
            $center = [Windows.Point]::new($viewport.Viewport.ActualWidth / 2, $viewport.Viewport.ActualHeight / 2)
            [void]$pick.Invoke($scene, [object[]]@($center, $false))
            Assert (-not $picking.GetValue($scene) -and
                [double](Get-ModelingField $editor $card 2).Text -eq ($bounds.Z + $bounds.SizeZ)) 'The click picked XY instead of the visible face of the solid.'
            Assert ([IO.File]::ReadAllText($lua).Contains('GetPort("Control"):SetPlacement')) 'The first click did not save the selected point.'

            Click-ModelingButton $pointButton
            $camera.Position = [Windows.Media.Media3D.Point3D]::new(630, -160, 1200)
            [void]$pick.Invoke($scene, [object[]]@($center, $true))
            Assert ((Get-ModelingField $editor $card 0).Text -ceq '600' -and
                (Get-ModelingField $editor $card 1).Text -ceq '-200' -and
                (Get-ModelingField $editor $card 2).Text -ceq '0' -and
                (Get-ModelingField $editor $card 5).Text -ceq '1') 'XY snap did not update only the port origin.'
            Click-ModelingButton $pointButton
            Invoke-ModelingKey (Get-ModelingField $editor $card 0) Escape
            Assert ($card.IsVisible -and -not $picking.GetValue($scene)) 'Escape closed the port draft instead of leaving point picking.'
        } finally {
            $camera.Position = $originalPosition
            $camera.LookDirection = $originalDirection
            $camera.UpDirection = $originalUp
        }

        $snapSaved = [IO.File]::ReadAllText($lua)
        Assert ($snapSaved.Contains('Point3D(600, -200, 0)')) 'The second click did not save the snapped point.'
        $x = Get-ModelingField $editor $card 0
        Set-ModelingInput $x '=Dimensions.Width / 2'
        Assert ($x.GetValue([Windows.Documents.TextElement]::TextEffectsProperty).Count -eq 1) 'The port does not highlight its formula reference.'
        Assert ($commit.Invoke($card, $null)) 'Port X formula was not accepted by the field.'
        $z = Get-ModelingField $editor $card 2
        Set-ModelingInput $z '=500 / 2'
        Assert ($commit.Invoke($card, $null)) 'Port Z formula was not accepted by the field.'
        Set-ModelingInput (Get-ModelingField $editor $card 3) '1'
        Set-ModelingInput (Get-ModelingField $editor $card 5) '0'
        $axisZ = Get-ModelingField $editor $card 5
        [void]$axisZ.Focus()
        Invoke-ModelingKey $axisZ Tab
        [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
        Assert ((Get-ModelingField $editor $card 6).IsKeyboardFocused) 'Tab must let the user repair the other port axis after an invalid combination.'
        Assert ($card.IsVisible -and $card.FindName('DraftError').Text -and
            [IO.File]::ReadAllText($lua) -ceq $snapSaved) 'Invalid axes changed the script.'
        Set-ModelingInput (Get-ModelingField $editor $card 6) '0'
        Set-ModelingInput (Get-ModelingField $editor $card 8) '-1'
        Finish-ModelingInput (Get-ModelingField $editor $card 8)
        [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})

        $row = $root.Items | Where-Object Icon -eq 'Port'
        Assert ($row -and $row.Caption -ceq 'Порт' -and $row.Hint -ceq 'Control') 'Saving did not add the port to the construction tree.'
        $assignment = $row.Inputs | Where-Object Caption -ceq 'Назначение параметров'
        Assert ($assignment.Inputs[0].Caption -ceq 'x' -and $assignment.Inputs[0].Inputs[0].Caption -ceq 'Dimensions_Width') 'The port tree did not show the reusable parameter.'
        $guidesField = $scene.GetType().GetField('_portGuides', $flags)
        $guide = $guidesField.GetValue($scene)['Control']
        $guideType = $guide.GetType()
        $position = $guideType.GetField('_position', $flags).GetValue($guide)
        $axis = $guideType.GetField('_axis', $flags).GetValue($guide)
        Assert ($position.X -eq 400 -and $position.Z -eq 250 -and $axis.X -eq 1) 'The marker does not use the saved origin and local Z.'
        $saved = [IO.File]::ReadAllText($lua)
        Assert ([IO.File]::ReadAllText($json) -ceq $parameters -and
            $saved.Contains('-- Keep this comment') -and $saved.Contains('geometry:AddSolid(block)') -and
            $saved.Contains('local Dimensions_Width = Style.GetParameterValues()["Dimensions"]["Width"]') -and
            $saved.Contains('Point3D((Dimensions_Width / 2), -200, (500 / 2))')) 'Placement changed unrelated source or failed to declare a parameter.'

        Click-ModelingButton ($editor.FindName('UndoModelingButton'))
        Assert ([IO.File]::ReadAllText($lua) -ceq $snapSaved) 'Undo did not restore the port coordinates from the previous click.'
        Click-ModelingButton ($editor.FindName('RedoModelingButton'))
        Assert ($root.Items | Where-Object Icon -eq 'Port') 'Redo did not restore the port row.'
        Assert ([IO.File]::ReadAllText($lua) -ceq $saved) 'Redo did not restore the saved formula text.'
        Open-TestStyleTemplate $editor $folder
        $editor.UpdateLayout()
        $row = $root.Items | Where-Object Icon -eq 'Port'
        $item = $root.ItemContainerGenerator.ContainerFromItem($row)
        Assert ($null -ne $item) 'No port tree row after reopening the template.'
        $item.IsSelected = $true
        [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
        Assert ($card.IsVisible -and $card.SelectedItem.Header -ceq 'Параметры порта') 'Selecting the port node did not reopen its card.'
        $reopened = Get-ModelingField $editor $card 0
        Assert ($reopened.DataContext.Text -ceq '=Dimensions.Width / 2' -and
            $reopened.Text -ceq $reopened.DataContext.Text) "The reopened formula differs: field '$($reopened.DataContext.Text)', input '$($reopened.Text)'."

        $select = $scene.GetType().GetMethod('SelectAt', $flags)
        $hitOrigin = $guideType.GetField('_origin', $flags)
        $hitArrow = $guideType.GetField('_arrowPoints', $flags)
        $marker = $guideType.GetField('_marker', $flags)
        $arrowPath = $guideType.GetField('_arrow', $flags)
        try {
            $camera.Position = [Windows.Media.Media3D.Point3D]::new(700, -850, 700)
            $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(-300, 650, -450)
            $camera.UpDirection = [Windows.Media.Media3D.Vector3D]::new(0, 0, 1)
            $editor.UpdateLayout()
            $guide = $guidesField.GetValue($scene)['Control']
            $point = $hitOrigin.GetValue($guide)
            $arrow = $hitArrow.GetValue($guide)
            Assert ($null -ne $point -and $null -ne $arrow) 'The camera did not project the port marker.'
            Close-ModelingCard $editor $card
            $halo = [Windows.Point]::new($point.X, $point.Y + 7)
            [void]$select.Invoke($scene, @($halo))
            Assert ($card.IsVisible -and $card.SelectedItem.Header -ceq 'Параметры порта') 'Clicking the halo did not open the port card.'
            Close-ModelingCard $editor $card
            [void]$select.Invoke($scene, @($arrow.Item2))
            Assert ($card.IsVisible -and $card.SelectedItem.Header -ceq 'Параметры порта') 'Clicking the arrow did not open the port card.'
            Assert ($marker.GetValue($guide).Fill.Color -eq $scene.FindName('SelectedEdges').Color -and
                $arrowPath.GetValue($guide).Stroke.Color -eq $scene.FindName('SelectedEdges').Color) 'Port selection does not use the solid edge color.'
        } finally {
            $camera.Position = $originalPosition
            $camera.LookDirection = $originalDirection
            $camera.UpDirection = $originalUp
        }
        Assert ($editor.GetType().GetProperty('CanRemoveSelectedConstruction', $flags).GetValue($editor)) 'Delete is disabled for a selected port.'
        Invoke-ModelingKey ($editor.FindName('Constructions')) Delete
        Assert (-not ($root.Items | Where-Object Icon -eq 'Port') -and [IO.File]::ReadAllText($json) -ceq $parameters -and
            [IO.File]::ReadAllText($lua) -notmatch '\r?\n[ \t]*\r?\n\z') 'Delete did not remove the placement and its trailing blank lines.'
        Click-ModelingButton ($editor.FindName('UndoModelingButton'))
        Assert ([IO.File]::ReadAllText($lua) -ceq $saved) 'Undo did not restore the placement exactly.'
        Invoke-ModelingKey ($editor.FindName('Constructions')) Delete
        Assert (-not ($root.Items | Where-Object Icon -eq 'Port')) 'Delete did not remove the restored placement.'
        Click-ModelingButton ($editor.FindName('UndoModelingButton'))

        $editor.FindName('InspectorTabs').SelectedIndex = 2
        $ports = $editor.FindName('Ports')
        $actions = $ports.FindName('PortActions')
        $editor.UpdateLayout()
        $edit = $actions.Template.FindName('ActionRow', $actions).Children[2]
        Invoke-EditorDialog $editor $edit 'LibraryComponentEditor.PortWindow' {
            param($dialog)
            $dialog.FindName('IdentityFields').FindName('NameInput').Text = 'ControlNew'
            Invoke-ParameterButton $dialog.FindName('SaveButton')
            Assert ($dialog.DialogResult -eq $true) 'The placed port could not be renamed.'
        }
        Assert ([IO.File]::ReadAllText($lua) -ceq $saved.Replace('GetPort("Control")', 'GetPort("ControlNew")') -and
            ([IO.File]::ReadAllText($json) | ConvertFrom-Json).ports[0].name -ceq 'ControlNew') 'Renaming did not update Lua and JSON together.'
        Click-ModelingButton ($editor.FindName('UndoModelingButton'))
        Assert ([IO.File]::ReadAllText($lua) -ceq $saved -and [IO.File]::ReadAllText($json) -ceq $parameters) 'Undo did not restore both files after rename.'
        Click-ModelingButton $button
        try {
            $bounds = $scene.FindName('AcceptedGeometry').Content.Bounds
            $camera.Position = [Windows.Media.Media3D.Point3D]::new(1200, 20, 45)
            $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(-1200, 0, 0)
            $camera.UpDirection = [Windows.Media.Media3D.Vector3D]::new(0, 0, 1)
            $editor.UpdateLayout()
            $center = [Windows.Point]::new($viewport.Viewport.ActualWidth / 2, $viewport.Viewport.ActualHeight / 2)
            $frameAt = $scene.GetType().GetMethod('PortFrameAt', $flags)
            $ghost = $frameAt.Invoke($scene, [object[]]@($center, $false))
            Assert ([Math]::Abs($ghost.Item1.X - 100) -lt 1e-6 -and [Math]::Abs($ghost.Item1.Y - 20) -lt 1e-6 -and
                [Math]::Abs($ghost.Item1.Z - 45) -lt 1e-6 -and $ghost.Item2.X -eq 1) 'The phantom did not follow the side face or its normal.'
            [void]$pick.Invoke($scene, [object[]]@($center, $false))
            Assert ([IO.File]::ReadAllText($lua).Contains('Point3D(100, 20, 45), Vector3D(1, 0, 0)')) 'Ordinary click did not store the hit and normal.'
            Click-ModelingButton $pointButton
            [void]$pick.Invoke($scene, [object[]]@($center, $true))
            $linked = [IO.File]::ReadAllText($lua)
            Assert (-not $linked.Contains('PortFace=') -and $linked.Contains('Point3D(100, 0, 40), Vector3D(1, 0, 0)')) 'Shift did not pick the face center and its outward normal as numbers.'
            $portChoice = $card.FindName('PortChoice')
            Assert ($portChoice.IsEnabled -and $portChoice.SelectedValue -ceq 'Control') 'The tool ignored the port selected in the right pane.'
            $portChoice.SelectedItem = $portChoice.Items | Where-Object Name -ceq 'Aux'
            [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
            Assert ([IO.File]::ReadAllText($lua) -ceq $linked.Replace('GetPort("Control"):SetPlacement', 'GetPort("Aux"):SetPlacement') -and
                [IO.File]::ReadAllText($json) -ceq $parameters) "Reassignment changed the placement or declared ports. Card: $($card.FindName('DraftError').Text). Selection: $($portChoice.SelectedValue)."
            Click-ModelingButton ($editor.FindName('UndoModelingButton'))
            Assert ([IO.File]::ReadAllText($lua) -ceq $linked) 'Undo did not restore the original binding.'
        } finally {
            $camera.Position = $originalPosition
            $camera.LookDirection = $originalDirection
            $camera.UpDirection = $originalUp
        }
        # A second saved port is visible even when the first is selected; clicking it changes only selection.
        $twoPorts = [IO.File]::ReadAllText($lua) + "`r`n" +
            'Style.GetPort("Aux"):SetPlacement(Placement3D(Point3D(100, -200, 250), Vector3D(1, 0, 0), Vector3D(0, 0, -1)))'
        [IO.File]::WriteAllText($lua, $twoPorts)
        Open-TestStyleTemplate $editor $folder
        try {
            $camera.Position = [Windows.Media.Media3D.Point3D]::new(700, -850, 700)
            $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(-450, 650, -450)
            $camera.UpDirection = [Windows.Media.Media3D.Vector3D]::new(0, 0, 1)
            $editor.UpdateLayout()
            $guides = $guidesField.GetValue($scene)
            Assert ($guides.Count -eq 2) 'Not all saved ports have a marker in the viewport.'
            $controlPoint = $hitOrigin.GetValue($guides['Control'])
            $auxPoint = $hitOrigin.GetValue($guides['Aux'])
            Assert ($null -ne $controlPoint -and $null -ne $auxPoint) 'The viewport did not project both saved ports.'
            [void]$select.Invoke($scene, @($controlPoint))
            Assert ($card.FindName('PortChoice').SelectedValue -ceq 'Control') 'Clicking Control selected the wrong port.'
            [void]$select.Invoke($scene, @($auxPoint))
            Assert ($card.FindName('PortChoice').SelectedValue -ceq 'Aux' -and
                $marker.GetValue($guides['Aux']).Fill.Color -eq $scene.FindName('SelectedEdges').Color -and
                $marker.GetValue($guides['Control']).Fill.Color -eq [Windows.Media.Colors]::DeepSkyBlue -and
                [IO.File]::ReadAllText($lua) -ceq $twoPorts) 'Clicking Aux did not move selection without editing saved Lua.'
        } finally {
            $camera.Position = $originalPosition
            $camera.LookDirection = $originalDirection
            $camera.UpDirection = $originalUp
        }

        Test-PortTrialAndManualEntry $editor $folder $script $parameters
        Test-BooleanPortPlacement $editor $folder $parameters
    } finally {
        [IO.Directory]::Delete($folder, $true)
    }
}

function Test-PortTrialAndManualEntry($editor, [string]$folder, [string]$script, [string]$parameters) {
    $json = Join-Path $folder 'parameters.json'
    $lua = Join-Path $folder 'script.lua'
    $ports = $editor.FindName('Ports')
    $list = $ports.FindName('PortList')
    $button = $editor.FindName('ModelingTools').FindName('PlacePortButton')
    $card = $editor.FindName('ModelingDraft')
    $scene = $editor.FindName('Scene')
    $pointButton = $card.FindName('PickPointButton')
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $picking = $scene.GetType().GetProperty('IsPickingWorkPlanePoint', $flags)
    [IO.File]::WriteAllText($lua, $script)
    Open-TestStyleTemplate $editor $folder
    $editor.FindName('InspectorTabs').SelectedIndex = 2
    $list.SelectedItem = $list.Items | Where-Object Name -ceq 'Control'
    Click-ModelingButton $button
    Assert ($picking.GetValue($scene)) 'Port picker did not start before the size trial.'
    $trialTab = $editor.FindName('SizeTrialTab')
    $editor.FindName('InspectorTabs').SelectedItem = $trialTab
    $trials = $editor.FindName('SizeTrials')
    $enabled = $trials.FindName('TrialEnabled')
    $enabled.IsChecked = $true
    $editor.UpdateLayout()
    $trialInput = Get-TrialInput $editor $trials 'Dimensions / Width'
    Set-ModelingInput $trialInput '1000'
    Assert (-not $picking.GetValue($scene) -and -not $button.IsEnabled -and -not $pointButton.IsEnabled -and
        [IO.File]::ReadAllText($lua) -ceq $script) 'Size trials did not prevent storing a picked trial coordinate.'
    $enabled.IsChecked = $false
    $inputX = Get-ModelingField $editor $card 0
    Set-ModelingInput $inputX '=Dimensions.Width / 2'
    Invoke-ModelingKey $inputX Enter
    Assert ([IO.File]::ReadAllText($lua).Contains('Point3D((Dimensions_Width / 2), 0, 0)') -and
        [IO.File]::ReadAllText($json) -ceq $parameters) 'Enter did not save the first placement typed in the port card.'
    $manual = [IO.File]::ReadAllText($lua)
    $axisX = Get-ModelingField $editor $card 3
    Set-ModelingInput $axisX '1'
    Finish-ModelingInput $axisX
    [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
    Assert (-not $editor.FindName('UndoModelingButton').IsEnabled) 'Undo remained enabled with an invalid port draft.'
    $editor.FindName('InspectorTabs').SelectedIndex = 2
    $editor.UpdateLayout()
    $toolbar = $ports.FindName('PortActions')
    $editPort = $toolbar.Template.FindName('ActionRow', $toolbar).Children[2]
    Invoke-EditorDialog $editor $editPort 'LibraryComponentEditor.PortWindow' {
        param($dialog)
        $dialog.FindName('IdentityFields').FindName('NameInput').Text = 'Renamed'
        Invoke-ParameterButton $dialog.FindName('SaveButton')
        Assert ($dialog.IsVisible -and $dialog.FindName('ErrorText').Text -like '*карточке порта*') 'Renaming did not protect the unsaved port draft.'
    }
    Assert ($card.IsVisible -and (Get-ModelingField $editor $card 3).Text -ceq '1' -and
        [IO.File]::ReadAllText($lua) -ceq $manual -and [IO.File]::ReadAllText($json) -ceq $parameters) 'Renaming lost the draft or modified the sources.'
    $axisX = Get-ModelingField $editor $card 3
    Set-ModelingInput $axisX '0'
    Finish-ModelingInput $axisX
    [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
    Click-ModelingButton ($editor.FindName('UndoModelingButton'))
    Assert ([IO.File]::ReadAllText($lua) -ceq $script) 'Undo did not restore the unplaced port.'
}

function Test-BooleanPortPlacement($editor, [string]$folder, [string]$parameters) {
    $lua = Join-Path $folder 'script.lua'
    $json = Join-Path $folder 'parameters.json'
    $ports = $editor.FindName('Ports')
    $list = $ports.FindName('PortList')
    $button = $editor.FindName('ModelingTools').FindName('PlacePortButton')
    $card = $editor.FindName('ModelingDraft')
    $scene = $editor.FindName('Scene')
    $viewport = $scene.FindName('Viewport')
    $camera = $viewport.Camera
    $originalPosition = $camera.Position
    $originalDirection = $camera.LookDirection
    $originalUp = $camera.UpDirection
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $pick = $scene.GetType().GetMethod('PickWorkPlanePoint', $flags)
    $picking = $scene.GetType().GetProperty('IsPickingWorkPlanePoint', $flags)
    $frameAt = $scene.GetType().GetMethod('PortFrameAt', $flags)
    $accepted = $scene.FindName('AcceptedGeometry')
    $base = 'local a = CreateBlock(100, 100, 100)' + "`r`n"
    $publication = "`r`n" + 'local geometry = ModelGeometry()' + "`r`n" +
        'geometry:AddSolid(result)' + "`r`n" + 'Style.SetDetailedGeometry(geometry)'
    try {
        # Through hole: pick the top face, whose actual planar centroid is in the void.
        $source = $base + 'local b = CreateRightCircularCylinder(20, 100)' + "`r`n" +
            'local result = Subtract(a, b)' + $publication
        [IO.File]::WriteAllText($lua, $source)
        [IO.File]::WriteAllText($json, $parameters)
        Open-TestStyleTemplate $editor $folder
        $editor.FindName('InspectorTabs').SelectedIndex = 2
        $list.SelectedItem = $list.Items | Where-Object Name -ceq 'Control'
        Click-ModelingButton $button
        $camera.Position = [Windows.Media.Media3D.Point3D]::new(35, 0, 1200)
        $camera.UpDirection = [Windows.Media.Media3D.Vector3D]::new(0, 1, 0)
        $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(0, 0, -1200)
        $editor.UpdateLayout()
        $center = [Windows.Point]::new($viewport.Viewport.ActualWidth / 2, $viewport.Viewport.ActualHeight / 2)
        $frame = $frameAt.Invoke($scene, [object[]]@($center, $false))
        Assert ($null -ne $frame -and [Math]::Abs($frame.Item1.X - 35) -lt 1e-6 -and
            [Math]::Abs($frame.Item1.Z - 100) -lt 1e-6 -and $frame.Item2.Z -gt 0.999999) 'The Boolean cut did not expose a pickable top surface and normal.'
        $snapped = $frameAt.Invoke($scene, [object[]]@($center, $true))
        Assert ($null -ne $snapped -and [Math]::Abs($snapped.Item1.X - 35) -lt 1e-6) 'Shift moved the Boolean port into the through hole.'
        [void]$pick.Invoke($scene, [object[]]@($center, $true))
        $saved = [IO.File]::ReadAllText($lua)
        Assert (-not $picking.GetValue($scene) -and $saved.Contains('Point3D(35, 0, 100), Vector3D(0, 0, 1)') -and
            $saved.Contains('geometry:AddSolid(result)') -and [IO.File]::ReadAllText($json) -ceq $parameters) 'A Boolean face pick did not persist just the numeric port placement.'
        Click-ModelingButton ($editor.FindName('UndoModelingButton'))
        Assert ([IO.File]::ReadAllText($lua) -ceq $source) 'Undo did not restore the Boolean template after port placement.'
        Click-ModelingButton ($editor.FindName('RedoModelingButton'))
        Assert ([IO.File]::ReadAllText($lua) -ceq $saved) 'Redo did not restore the Boolean face placement.'

        # Connected coplanar top triangles of a union must snap to the face center, not triangle centers.
        $offset = 'local b = CreateBlock(100, 100, 100, Placement3D(Point3D(40, 0, 0), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))' + "`r`n"
        $source = $base + $offset + 'local result = Unite(a, b)' + $publication
        [IO.File]::WriteAllText($lua, $source)
        Open-TestStyleTemplate $editor $folder
        $editor.FindName('InspectorTabs').SelectedIndex = 2
        $list.SelectedItem = $list.Items | Where-Object Name -ceq 'Control'
        Click-ModelingButton $button
        $camera.Position = [Windows.Media.Media3D.Point3D]::new(-20, 20, 1200)
        $camera.UpDirection = [Windows.Media.Media3D.Vector3D]::new(0, 1, 0)
        $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(0, 0, -1200)
        $editor.UpdateLayout()
        $center = [Windows.Point]::new($viewport.Viewport.ActualWidth / 2, $viewport.Viewport.ActualHeight / 2)
        [void]$pick.Invoke($scene, [object[]]@($center, $true))
        Assert ([IO.File]::ReadAllText($lua).Contains('Point3D(20, 0, 100), Vector3D(0, 0, 1)')) 'Union face snap did not use the complete planar patch.'

        # Rotation of an intersection: a +Z face becomes +X; the port follows the exact transformed mesh.
        $source = $base + $offset + 'local overlap = Intersect(a, b)' + "`r`n" +
            'local result = overlap:Rotate(Axis3D(Point3D(0, 0, 0), Vector3D(0, 1, 0)), math.rad(90))' + $publication
        [IO.File]::WriteAllText($lua, $source)
        Open-TestStyleTemplate $editor $folder
        $editor.FindName('InspectorTabs').SelectedIndex = 2
        $list.SelectedItem = $list.Items | Where-Object Name -ceq 'Control'
        Click-ModelingButton $button
        $camera.Position = [Windows.Media.Media3D.Point3D]::new(1200, 10, -20)
        $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(-1200, 0, 0)
        $camera.UpDirection = [Windows.Media.Media3D.Vector3D]::new(0, 0, 1)
        $editor.UpdateLayout()
        $center = [Windows.Point]::new($viewport.Viewport.ActualWidth / 2, $viewport.Viewport.ActualHeight / 2)
        $frame = $frameAt.Invoke($scene, [object[]]@($center, $false))
        Assert ($null -ne $frame -and [Math]::Abs($frame.Item1.X - 100) -lt 1e-6 -and
            [Math]::Abs($frame.Item1.Y - 10) -lt 1e-6 -and [Math]::Abs($frame.Item1.Z + 20) -lt 1e-6 -and
            $frame.Item2.X -gt 0.999999) 'Port on a transformed intersection did not follow its world-space surface.'
        [void]$pick.Invoke($scene, [object[]]@($center, $false))
        Assert (-not $picking.GetValue($scene) -and [Math]::Abs([double](Get-ModelingField $editor $card 0).Text - 100) -lt 1e-6 -and
            [double](Get-ModelingField $editor $card 3).Text -gt 0.999999) 'Could not commit the transformed intersection port.'

        # A valid empty intersection exposes no phantom surface, but ordinary XY placement still works.
        $source = $base + $offset.Replace('Point3D(40,', 'Point3D(200,') + 'local result = Intersect(a, b)' + $publication
        [IO.File]::WriteAllText($lua, $source)
        Open-TestStyleTemplate $editor $folder
        Assert ($accepted.Content.Children.Count -eq 0) 'Empty Boolean has pickable geometry.'
        $editor.FindName('InspectorTabs').SelectedIndex = 2
        $list.SelectedItem = $list.Items | Where-Object Name -ceq 'Control'
        Click-ModelingButton $button
        $camera.Position = [Windows.Media.Media3D.Point3D]::new(0, 0, 1200)
        $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(0, 0, -1200)
        $camera.UpDirection = [Windows.Media.Media3D.Vector3D]::new(0, 1, 0)
        $editor.UpdateLayout()
        $center = [Windows.Point]::new($viewport.Viewport.ActualWidth / 2, $viewport.Viewport.ActualHeight / 2)
        [void]$pick.Invoke($scene, [object[]]@($center, $false))
        Assert ([IO.File]::ReadAllText($lua).Contains('Point3D(0, 0, 0), Vector3D(0, 0, 1)')) 'Empty result prevented placement on XY.'
    } finally {
        $camera.Position = $originalPosition
        $camera.LookDirection = $originalDirection
        $camera.UpDirection = $originalUp
    }
}
