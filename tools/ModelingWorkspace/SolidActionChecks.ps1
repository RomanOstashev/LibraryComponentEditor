function Test-SolidActionsAndSnap($editor, [string]$json, [string]$lua, [switch]$SkipSnap) {
    $originalJson = [IO.File]::ReadAllText($json)
    $originalLua = [IO.File]::ReadAllText($lua)
    $parameters = $originalJson | ConvertFrom-Json
    $parameters | Add-Member NoteProperty styleParameters @(@{ name = 'Dimensions'; text = 'Габариты'; params = @(
        @{ name = 'Width'; text = 'Ширина'; type = 'Length'; default = 800 },
        @{ name = 'Radius'; text = 'Радиус'; type = 'Length'; default = 20 },
        @{ name = 'Turn'; text = 'Поворот'; type = 'Angle'; default = 180 }
    ) }) -Force
    $source = @'
local radius = Style.GetParameterValues()["Dimensions"]["Radius"]
local block = CreateBlock(80, 80, 100) -- keep
local cylinder = CreateRightCircularCylinder(radius, 60, Placement3D(Point3D(0, 300, 0), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))
local geometry = ModelGeometry()
geometry:AddSolid(block) -- original publication
geometry:AddSolid(cylinder)
Style.SetDetailedGeometry(geometry)
'@
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $folder = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $root = $editor.FindName('Constructions')
    $palette = $editor.FindName('ModelingTools')
    $shift = $palette.FindName('ShiftButton')
    $rotate = $palette.FindName('RotateButton')
    $clone = $palette.FindName('CloneButton')
    $scale = $palette.FindName('ScaleButton')
    $card = $editor.FindName('ModelingDraft')
    $apply = $card.FindName('ApplyButton')
    $scene = $editor.FindName('Scene')
    $accepted = $scene.FindName('AcceptedGeometry')
    $previewBody = $scene.FindName('DraftGeometry')
    $viewport = $scene.FindName('Viewport')
    $snap = $scene.FindName('SnapMarker')
    $guide = $scene.FindName('RotationGuide')
    $scalePoints = $scene.GetType().GetField('_scalePoints', $flags)
    $scaleOverlay = $scene.FindName('ScalePointsOverlay')
    $camera = $viewport.Camera
    $oldPosition = $camera.Position
    $oldDirection = $camera.LookDirection
    $oldUp = $camera.UpDirection

    try {
        [IO.File]::WriteAllText($json, ($parameters | ConvertTo-Json -Depth 8))
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not load the transform fixture.'
        $hash = (Get-FileHash $json).Hash
        Assert (-not $shift.IsEnabled -and -not $rotate.IsEnabled -and -not $clone.IsEnabled -and $snap.Visibility -eq 'Collapsed') 'Actions were enabled with no selection.'

        Select-ModelingNode $editor $root 'block'
        Assert ($shift.IsVisible -and $rotate.IsVisible -and $clone.IsVisible -and
            $shift.IsEnabled -and $rotate.IsEnabled -and $clone.IsEnabled -and
            $palette.FindName('ReversePortAxisButton').Visibility -eq 'Collapsed') 'Selected solid did not show only solid actions.'
        Assert-ModelingActionColumns $editor $palette @($shift, $rotate, $clone, $scale)
        Assert ($scale.IsEnabled -and $scale.IsVisible) 'Body scale action is unavailable.'
        Assert ($clone.ToolTip -ceq 'Копировать' -and [Windows.Automation.AutomationProperties]::GetName($clone) -ceq 'Копировать' -and
            $scale.ToolTip -ceq 'Масштабировать' -and [Windows.Automation.AutomationProperties]::GetName($scale) -ceq 'Масштабировать') 'Action labels contain redundant body wording.'
        Click-ModelingButton $scale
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
        Confirm-ModelingDraftAtEmptyPixel $editor $scene
        $scaledSource = [IO.File]::ReadAllText($lua)
        Assert-ActionIcon $scale 'ScaleActionIcon' 22
        Assert ($scaledSource -ceq $source.Replace('CreateBlock(80, 80, 100)', 'CreateBlock(80, 80, 100):Scale(Point3D(40, 0, 0), 2, 1, 1)')) 'Scale altered source dimensions or unrelated text.'
        Assert ($card.SelectedItem.Header -ceq 'Масштабирование') 'Scale action card did not open after commit.'
        Assert (@($scalePoints.GetValue($scene)).Count -eq 1 -and $scaleOverlay.Children.Count -eq 1) 'Saved Scale selection did not display its point.'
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
        Assert ($open.Invoke($editor, $folder)) 'Could not reopen scaled cylinder.'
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
        Assert ($open.Invoke($editor, $folder)) 'Could not reopen chained scale fixture.'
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

        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore transform fixture.'
        Select-ModelingNode $editor $root 'block'
        Click-ModelingButton $shift
        $field = Get-ModelingField $editor $card 0
        Set-ModelingInput $field '=Габариты.Ширина/2'
        Invoke-ModelingKey $field Enter
        Assert ($previewBody.Content.Bounds.X -eq 360 -and [IO.File]::ReadAllText($lua) -ceq $source) 'Shift did not preview the formula before committing.'
        Click-ModelingButton $apply
        $committed = [IO.File]::ReadAllText($lua)
        Assert ($committed.Contains('local block = CreateBlock(80, 80, 100):Shift((Dimensions_Width/2), 0, 0) -- keep') -and
            $committed.Contains('geometry:AddSolid(block) -- original publication') -and -not $committed.Contains(':Clone()')) 'Shift did not extend the original solid or preserve its publication.'

        $rootBlock = $root.Items | Where-Object { $_.Node.Name -ceq 'block' }
        $shiftRow = $rootBlock.Inputs | Where-Object Caption -ceq 'Перемещение'
        Assert (($shiftRow.Inputs.Caption -join '|') -ceq 'dx' -and $root.Items.Caption -notcontains 'Перемещение' -and
            $card.Items.Count -eq 2 -and $card.Items[0].Header -ceq 'Параметры тела' -and
            $card.Items[1].Header -ceq 'Перемещение') 'Shift was not nested below the body or shown after the body tab.'
        $card.SelectedIndex = 0
        Assert ($editor.FindName('Constructions').SelectedItem.Node.Name -ceq 'block') 'The body tab did not select the original construction.'
        $card.SelectedIndex = 1
        Assert ($editor.FindName('Constructions').SelectedItem.Node.Operation -ceq 'Shift') 'The action tab did not select the corresponding tree row.'
        Set-ModelingInput (Get-ModelingField $editor $card 1) '10'
        Click-ModelingButton $apply
        $updated = [IO.File]::ReadAllText($lua)
        Assert ($updated -ceq $committed.Replace('Shift((Dimensions_Width/2), 0, 0)', 'Shift((Dimensions_Width/2), 10, 0)')) 'Editing accumulated a second shift or rewrote other code.'

        Click-ModelingButton $rotate
        $zeroAngle = Get-ModelingField $editor $card 0
        Assert ($zeroAngle.Text -ceq '0') 'A new rotation must default to zero degrees.'
        Set-ModelingInput $zeroAngle '=180-180'
        Invoke-ModelingKey $zeroAngle Enter
        Click-ModelingButton $apply
        $chained = [IO.File]::ReadAllText($lua)
        Assert ($chained.Contains('CreateBlock(80, 80, 100):Shift((Dimensions_Width/2), 10, 0):Rotate(Axis3D(Point3D(0, 0, 0), Vector3D(0, 0, 1)), math.rad((180-180))) -- keep') -and
            $chained.Contains('geometry:AddSolid(block)') -and -not $chained.Contains(':Clone()')) 'Rotate should extend the inline shift, with the angle formula inside math.rad.'
        $nested = ($root.Items | Where-Object { $_.Node.Name -ceq 'block' }).Inputs | Where-Object Caption -ceq 'Перемещение'
        Assert ($nested.Inputs.Caption -contains 'Поворот') 'Rotate is not shown as a dependency of the preceding shift.'
        Invoke-ModelingKey $editor.FindName('Constructions') Delete
        Assert ([IO.File]::ReadAllText($lua) -ceq $updated) 'Delete did not restore the original publication after removing an inline rotation.'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $chained) 'Undo did not restore the inline rotation.'

        $tree = $editor.FindName('Constructions')
        $editor.UpdateLayout()
        $blockRow = $root.Items | Where-Object { $_.Node.Name -ceq 'block' }
        $blockItem = $root.ItemContainerGenerator.ContainerFromItem($blockRow)
        $blockItem.SetCurrentValue([Windows.Controls.TreeViewItem]::IsExpandedProperty, $true)
        $editor.UpdateLayout()
        $blockShift = $blockRow.Inputs | Where-Object Caption -ceq 'Перемещение'
        $shiftItem = $blockItem.ItemContainerGenerator.ContainerFromItem($blockShift)
        $shiftItem.SetCurrentValue([Windows.Controls.TreeViewItem]::IsExpandedProperty, $true)
        Assert ($blockRow.IsExpanded -and $blockShift.IsExpanded) 'The tree containers did not record outer and nested expansion.'
        Select-ModelingNode $editor $root 'cylinder'
        $cylinderRow = $root.Items | Where-Object { $_.Node.Name -ceq 'cylinder' }
        $cylinderItem = $root.ItemContainerGenerator.ContainerFromItem($cylinderRow)
        $cylinderItem.SetCurrentValue([Windows.Controls.TreeViewItem]::IsExpandedProperty, $true)
        $editor.UpdateLayout()
        $assignment = $cylinderRow.Inputs | Where-Object Caption -ceq 'Назначение параметров'
        $assignmentItem = $cylinderItem.ItemContainerGenerator.ContainerFromItem($assignment)
        $assignmentItem.IsSelected = $true
        Assert ($card.SelectedItem.Header -ceq 'Параметры тела') 'Parameter assignments did not open body parameters.'
        $assignmentItem.SetCurrentValue([Windows.Controls.TreeViewItem]::IsExpandedProperty, $true)
        $editor.UpdateLayout()
        $coordinates = $assignment.Inputs | Where-Object Caption -ceq 'Система координат'
        $coordinateItem = $assignmentItem.ItemContainerGenerator.ContainerFromItem($coordinates)
        $coordinateItem.IsSelected = $true
        Assert ($card.SelectedItem.Header -ceq 'Система координат') 'Selecting Placement3D did not open the coordinate tab.'
        $radiusRow = $assignment.Inputs | Where-Object Caption -ceq 'radius'
        $radiusItem = $assignmentItem.ItemContainerGenerator.ContainerFromItem($radiusRow)
        $radiusItem.SetCurrentValue([Windows.Controls.TreeViewItem]::IsExpandedProperty, $true)
        $editor.UpdateLayout()
        $radiusItem.ItemContainerGenerator.ContainerFromItem($radiusRow.Inputs[0]).IsSelected = $true
        Assert ($card.SelectedItem.Header -ceq 'Параметры тела') 'Selecting a parameter reference did not reopen body parameters.'
        Select-ModelingNode $editor $root 'cylinder'
        Click-ModelingButton $clone
        $editor.UpdateLayout()
        $blockRow = $root.Items | Where-Object { $_.Node.Name -ceq 'block' }
        $blockItem = $root.ItemContainerGenerator.ContainerFromItem($blockRow)
        $blockShift = $blockRow.Inputs | Where-Object Caption -ceq 'Перемещение'
        Assert ($blockItem.IsExpanded -and $blockItem.ItemContainerGenerator.ContainerFromItem($blockShift).IsExpanded) 'Creating a copy collapsed an unrelated branch.'
        Assert ([IO.File]::ReadAllText($lua).Contains('local clone_1 = cylinder:Clone()')) 'Copy did not persist as a dependent clone.'
        Assert ($card.SelectedItem.Header -ceq 'Копия тела') 'Copy did not activate its own tab.'
        $card.SelectedIndex = 0
        Assert ($card.SelectedItem.Header -ceq 'Параметры тела' -and
            $editor.FindName('Constructions').SelectedItem.Node.Name -ceq 'cylinder') 'The body tab is inaccessible from the copy tab.'
        $card.SelectedIndex = 2
        Assert ($card.SelectedItem.Header -ceq 'Копия тела') 'Switching back to the copy did not activate its tab.'
        Click-ModelingButton $shift
        Set-ModelingInput (Get-ModelingField $editor $card 0) '75'
        Click-ModelingButton $apply
        Assert ($tree.SelectedItem.Node.Operation -ceq 'Shift' -and @($tree.SelectedItem.Inputs).Count -eq 0 -and $card.FindName('Fields').Items.Count -eq 3) 'Literal shift showed unbound inputs or lost editable coordinates.'
        # Select the actual clone row, rather than picking its transformed mesh.
        $copyRow = ($tree.Items | Where-Object { $_.Node.Name -ceq 'cylinder' }).Inputs | Where-Object Icon -eq 'Clone'
        Select-ConstructionRow $tree $copyRow ([Windows.Input.ModifierKeys]::None)
        Assert ($shift.IsVisible -and $rotate.IsVisible -and $clone.IsVisible -and
            $shift.IsEnabled -and $rotate.IsEnabled -and $clone.IsEnabled) 'Selecting a transformed clone in the tree lost its action panel.'
        Click-ModelingButton $rotate
        $axes = $card.FindName('AxisPreset')
        $fields = $card.FindName('Fields')
        $axes.SelectedIndex = 3
        $clip = $scene.GetType().GetMethod('ClipRotationAxis', [Reflection.BindingFlags]'Static, NonPublic')
        $alongX = [Windows.Media.Media3D.Vector3D]::new(1, 0, 0)
        $segment = $clip.Invoke($null, @([Windows.Media.Media3D.Point3D]::new(50, 0, 0), $alongX))
        Assert ($segment.Item1.X -eq -3000 -and $segment.Item2.X -eq 3000 -and
            $null -eq $clip.Invoke($null, @([Windows.Media.Media3D.Point3D]::new(0, 3500, 0), $alongX))) 'The axis extends beyond the grid-sized cube.'
        Assert ($fields.Items.Count -eq 7 -and $guide.Visibility -eq 'Visible' -and $guide.StrokeDashArray.Count -eq 2) 'The custom axis fields or dashed guide are missing.'
        foreach ($index in @(3, 4, 5, 6)) {
            [void]$editor.Activate()
            $inputBox = Get-ModelingField $editor $card $index
            $inputBox.BringIntoView()
            [void][Windows.Input.Keyboard]::Focus($inputBox)
            [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
            Assert $inputBox.IsKeyboardFocused "The rotation field $index could not get keyboard focus."
            Set-ModelingInput $inputBox '='
            [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
            Assert ($card.FindName('ParameterCompletion').IsOpen) "The rotation field $index did not open parameter completion."
            Invoke-ModelingKey $inputBox Right
            Assert ($card.FindName('CompletionParameters').Items.ChoiceHint -contains 'Dimensions.Radius') 'Rotation formula completion excluded existing length parameters.'
            Invoke-ModelingKey $inputBox Escape
            Set-ModelingInput $inputBox $inputBox.DataContext.Text
        }
        $direction = Get-ModelingField $editor $card 3
        Set-ModelingInput $direction '=Габариты.Радиус/Габариты.Радиус'
        Invoke-ModelingKey $direction Enter
        Assert ((Get-ModelingField $editor $card 3 'ValueUnit').Text -ceq '1') 'A direction formula with a dimensionless ratio did not evaluate.'
        $axes.SelectedIndex = 1
        Assert ($fields.Items.Count -eq 1 -and $fields.Items[0].Label -ceq 'Угол' -and
            $guide.Visibility -eq 'Collapsed') 'A preset axis should show only the angle.'
        $angle = Get-ModelingField $editor $card 0
        $beforeRotation = [IO.File]::ReadAllText($lua)
        Set-ModelingInput $angle '=180/0'
        Invoke-ModelingKey $angle Enter
        Assert ($card.FindName('DraftError').Text -match 'Деление на ноль' -and
            [IO.File]::ReadAllText($lua) -ceq $beforeRotation) 'Invalid rotation formula changed the script or lost its diagnostic.'
        Set-ModelingInput $angle '=Габариты.Поворот/2'
        Invoke-ModelingKey $angle Enter
        Assert ((Get-ModelingField $editor $card 0 'ValueUnit').Text -ceq '90 °') 'The rotation formula does not show its result in degrees.'
        Assert ([Math]::Abs($previewBody.Content.Bounds.SizeX - 60) -lt 1e-7 -and
            [Math]::Abs($previewBody.Content.Bounds.Z + 95) -lt 1e-7) 'The +Z cylinder was not rotated towards +X around Y.'
        Click-ModelingButton $apply
        $transformed = [IO.File]::ReadAllText($lua)
        Assert ($transformed.Contains('local clone_1 = cylinder:Clone():Shift(75, 0, 0):Rotate(Axis3D(Point3D(0, 0, 0), Vector3D(0, 1, 0)), math.rad((Dimensions_Turn/2)))') -and
            $transformed.Contains('geometry:AddSolid(cylinder)') -and $transformed.Contains('geometry:AddSolid(clone_1)') -and
            -not $transformed.Contains('local rotate_1') -and
            $transformed.Split([string[]]@('Style.SetDetailedGeometry('), [StringSplitOptions]::None).Count -eq 2) 'Rotate did not preserve the transformation order, source body or single publication.'

        Assert (($card.Items.Header -join '|') -ceq 'Параметры тела|Система координат|Копия тела|Перемещение|Поворот') 'Action tabs no longer follow the body in creation order.'
        $card.SelectedIndex = 0
        Assert ($editor.FindName('Constructions').SelectedItem.Node.Name -ceq 'cylinder') 'Switching to body parameters selected a different primitive.'
        $card.SelectedIndex = 4
        $rotation = $tree.SelectedItem.Node
        Assert ($rotation.Operation -ceq 'Rotate') 'Switching to the last action did not select the rotation.'
        [void]$editor.GetType().GetMethod('SelectSceneBody', $flags).Invoke($editor, @($rotation.Id))
        Assert ($tree.SelectedItem.Node.Name -ceq 'clone_1' -and $card.SelectedItem.Header -ceq 'Копия тела' -and
            $rotate.IsEnabled) 'Picking a transformed copy did not select the clone or keep the picked body available for actions.'
        $card.SelectedIndex = 0
        $switch = $editor.GetType().GetMethod('TrySwitchWorkspaceTab', $flags)
        Assert ($switch.Invoke($editor, @($card, $false)) -and $card.SelectedItem.Header -ceq 'Система координат') 'Ctrl+Tab did not advance to placement.'
        Assert ($switch.Invoke($editor, @($card, $true)) -and $card.SelectedItem.Header -ceq 'Параметры тела') 'Ctrl+Shift+Tab did not return to body parameters.'
        $inspector = $editor.FindName('InspectorTabs')
        $inspector.SelectedIndex = 0
        Assert ($switch.Invoke($editor, @($inspector, $true)) -and $inspector.SelectedItem.Header -ceq 'Проверка типоразмера') 'Reverse tab navigation did not wrap to the size trial.'
        Assert ($switch.Invoke($editor, @($inspector, $false)) -and $inspector.SelectedIndex -eq 0) 'Forward tab navigation did not wrap to metadata.'
        Assert ($open.Invoke($editor, $folder)) 'Could not reopen the transformed scene.'
        $copyRow = ($tree.Items | Where-Object { $_.Node.Name -ceq 'cylinder' }).Inputs | Where-Object Icon -eq 'Clone'
        Select-ConstructionRow $tree $copyRow ([Windows.Input.ModifierKeys]::None)
        Assert ($shift.IsEnabled -and $rotate.IsEnabled -and $clone.IsEnabled -and
            [IO.File]::ReadAllText($lua) -ceq $transformed) 'The reopened clone with two transforms lost its action panel or changed Lua.'
        Clear-ConstructionSelection $tree
        $trials = $editor.FindName('SizeTrials')
        $editor.FindName('InspectorTabs').SelectedItem = $editor.FindName('SizeTrialTab')
        $trials.FindName('TrialEnabled').IsChecked = $true
        Set-ModelingInput (Get-TrialInput $editor $trials 'Габариты / Ширина') '1000'
        Set-ModelingInput (Get-TrialInput $editor $trials 'Габариты / Радиус') '25'
        $bounds = @($accepted.Content.Children | ForEach-Object Bounds)
        Assert (@($bounds | Where-Object { $_.SizeX -eq 80 -and $_.X -eq 460 }).Count -eq 1 -and
            @($bounds | Where-Object { [Math]::Abs($_.SizeX - 60) -lt 1e-7 -and [Math]::Abs($_.SizeZ - 50) -lt 1e-7 }).Count -eq 1 -and
            @($bounds | Where-Object { [Math]::Abs($_.SizeX - 50) -lt 1e-7 -and $_.SizeZ -eq 60 -and $_.X -eq -25 }).Count -eq 1 -and
            [IO.File]::ReadAllText($lua) -ceq $transformed -and (Get-FileHash $json).Hash -eq $hash) 'Trials did not follow the formulas and shared geometry through the transformations.'
        Click-ModelingButton $trials.FindName('ResetTrialsButton')

        if (-not $SkipSnap) { Test-WorkPlaneSnap $editor $lua }
    } finally {
        $camera.Position = $oldPosition
        $camera.LookDirection = $oldDirection
        $camera.UpDirection = $oldUp
        [IO.File]::WriteAllText($json, $originalJson)
        [IO.File]::WriteAllText($lua, $originalLua)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore the template after the solid action checks.'
    }
}

function Start-WorkPlanePick($editor, $basisTool, $viewport) {
    Click-ModelingButton $basisTool
    $editor.UpdateLayout()
    $size = $viewport.Viewport.RenderSize
    return [Windows.Point]::new($size.Width / 2, $size.Height / 2)
}

function Test-WorkPlaneSnap($editor, [string]$lua) {
    $palette = $editor.FindName('ModelingTools')
    $card = $editor.FindName('ModelingDraft')
    $scene = $editor.FindName('Scene')
    $viewport = $scene.FindName('Viewport')
    $ghostAxis = $scene.FindName('BasisGhostZ')
    $camera = $viewport.Camera
    $oldPosition = $camera.Position
    $oldDirection = $camera.LookDirection
    $oldUp = $camera.UpDirection
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $before = [IO.File]::ReadAllText($lua)

    try {
        $camera.Position = [Windows.Media.Media3D.Point3D]::new(3398, -2903, 900)
        $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(-1200, 800, -900)
        $camera.UpDirection = [Windows.Media.Media3D.Vector3D]::new(0, 0, 1)
        $basisTool = $palette.FindName('CreatePlacementButton')
        $pick = $scene.GetType().GetMethod('PickWorkPlanePoint', $flags)
        $marker = $scene.GetType().GetMethod('RefreshPointGhost', $flags)
        $center = (Start-WorkPlanePick $editor $basisTool $viewport).PSObject.BaseObject
        [void]$marker.Invoke($scene, @($center, $true))
        Assert ($ghostAxis.Points.Count -eq 2 -and $ghostAxis.Points[0] -eq [Windows.Media.Media3D.Point3D]::new(2200, -2100, 0)) 'Holding Shift did not snap the basis ghost.'
        [void]$marker.Invoke($scene, @($center, $false))
        Assert ($ghostAxis.Points.Count -eq 2 -and $ghostAxis.Points[0] -eq [Windows.Media.Media3D.Point3D]::new(2198, -2103, 0) -and [IO.File]::ReadAllText($lua) -ceq $before) 'Releasing Shift did not restore the unsnapped ghost or changed Lua.'
        [void]$pick.Invoke($scene, @($center, $true))
        Assert ([IO.File]::ReadAllText($lua).Contains('Point3D(2200, -2100, 0)') -and $ghostAxis.Points.Count -eq 0) 'Snap did not round to the nearest grid intersection.'

        $center = (Start-WorkPlanePick $editor $basisTool $viewport).PSObject.BaseObject
        [void]$pick.Invoke($scene, @($center, $false))
        Assert ([IO.File]::ReadAllText($lua).Contains('Point3D(2198, -2103, 0)')) 'Disabling snap did not preserve the picked coordinates.'
    } finally {
        $camera.Position = $oldPosition
        $camera.LookDirection = $oldDirection
        $camera.UpDirection = $oldUp
    }
}
