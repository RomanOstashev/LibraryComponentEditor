function Test-BodyBounds($editor, [string]$json, [string]$lua) {
    $original = [IO.File]::ReadAllText($lua)
    $originalJson = [IO.File]::ReadAllText($json)
    $parameters = $originalJson | ConvertFrom-Json
    $parameters | Add-Member NoteProperty styleParameters @(@{ name = 'Dimensions'; text = 'Dimensions'; params = @(
        @{ name = 'Width'; text = 'Width'; type = 'Length'; default = 300; min = 100; max = 500 }
    ) }) -Force
    $source = @'
local width = Style.GetParameterValues()["Dimensions"]["Width"]
local body = CreateBlock(width,100,50):Rotate(Axis3D(Point3D(0,0,0),Vector3D(0,0,1)),math.rad(90))
local a = CreateBlock(100,100,100)
local b = CreateBlock(100,500,100):Shift(40,0,0)
local result = Intersect(a,b)
local other = CreateBlock(40,40,20):Shift(500,0,0)
local geometry = ModelGeometry()
geometry:AddSolid(body)
geometry:AddSolid(result)
geometry:AddSolid(other)
Style.SetDetailedGeometry(geometry)
'@
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $folder = [IO.Path]::GetDirectoryName($json)
    $tree = $editor.FindName('Constructions')
    $card = $editor.FindName('ModelingDraft')
    $palette = $editor.FindName('ModelingTools')
    $scene = $editor.FindName('Scene')
    $button = $editor.FindName('BodyBoundsButton')
    $legend = $scene.FindName('BodyBoundsLegend')
    $outline = $scene.FindName('BodyBoundsOutline')
    $dimensions = $scene.FindName('BodyBoundsDimensions')
    $boundsField = $scene.GetType().GetField('_measuredBounds', $flags)
    $trials = $editor.FindName('SizeTrials')
    $enabled = $trials.FindName('TrialEnabled')
    $undo = $editor.FindName('UndoModelingButton')
    $redo = $editor.FindName('RedoModelingButton')
    $none = [Windows.Input.ModifierKeys]::None
    $ctrl = [Windows.Input.ModifierKeys]::Control
    $pick = $editor.GetType().GetMethod('SelectSceneBody', $flags)
    $additivePick = $scene.GetType().GetProperty('AdditiveSelection', $flags).GetSetMethod($true)
    $draftProperty = $card.GetType().GetProperty('Draft', $flags)
    function Assert-BodyBoundsDraft([string]$operation, [bool]$saved) {
        $draft = $draftProperty.GetValue($card)
        Assert ($null -ne $draft -and $card.IsVisible) "The $operation measurement scenario has no open modeling card."
        $actual = $draft.GetType().GetProperty('Operation', $flags).GetValue($draft)
        $target = $draft.GetType().GetProperty('TargetId', $flags).GetValue($draft)
        Assert ($actual -ceq $operation -and ($null -ne $target) -eq $saved) "The $operation measurement scenario opened the wrong modeling card."
    }
    function Select-BodyForBoundsEdit {
        # Enter commits and closes the card, but keeps the selected tree row.
        # A fresh selection must raise the selection event to reopen editing.
        Clear-ConstructionSelection $tree
        Select-ModelingNode $editor $tree 'block'
        Assert-BodyBoundsDraft 'CreateBlock' $true
    }
    function Open-BodyBoundsAction([string]$name, [string]$operation) {
        $action = $palette.FindName($name)
        Assert ($action.IsVisible -and $action.IsEnabled) "The $name measurement action is unavailable."
        Click-ModelingButton $action
        Assert-BodyBoundsDraft $operation $false
    }
    function Assert-MeasuredBounds([double]$x, [double]$y, [double]$z) {
        $bounds = $boundsField.GetValue($scene)
        Assert ($legend.IsVisible -and -not $outline.IsHitTestVisible -and -not $outline.Data.IsEmpty() -and
            -not $bounds.IsEmpty -and [Math]::Abs($bounds.SizeX-$x) -lt 1e-6 -and
            [Math]::Abs($bounds.SizeY-$y) -lt 1e-6 -and [Math]::Abs($bounds.SizeZ-$z) -lt 1e-6 -and
            $dimensions.Text.Contains("X:") -and $dimensions.Text.Contains("Y:") -and $dimensions.Text.Contains("Z:")) 'The world-aligned dimensions are wrong or the frame is absent.'
    }
    try {
        [IO.File]::WriteAllText($json, ($parameters | ConvertTo-Json -Depth 8))
        [IO.File]::WriteAllText($lua, $source)
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not load bounding box fixture.'
        $expectedJson = [IO.File]::ReadAllText($json)
        Assert ($button.IsVisible -and $button.IsEnabled -and -not $button.Focusable -and -not $legend.IsVisible -and
            $button.Parent -eq $undo.Parent -and $null -eq $editor.FindName('ModelingTools').FindName('BodyBoundsButton')) 'Body bounds must be a non-focusable main toolbar command, enabled for visible geometry without selection.'
        Assert-ActionIcon $button 'BodyBoundsActionIcon'
        Assert ($button.ToolTip -ceq 'Показать габариты выделенных видимых тел. Без выбора тела: все видимые результаты (Ctrl+Shift+D)') 'Body bounds tooltip does not explain the selection scope.'
        Invoke-LceShortcut $editor $tree D "Control, Shift"
        Assert ($button.ToolTip -ceq 'Скрыть габариты (Ctrl+Shift+D)') 'Body bounds tooltip does not identify the active toggle.'
        Click-ModelingButton $scene.FindName('FitModelButton')
        # Published bodies only. The 500 mm deep consumed cutter must not contribute.
        Assert-MeasuredBounds 570 300 100
        # Fit preserves the incoming view direction, and earlier scenarios may leave
        # a camera looking along one axis. Test all edges in a controlled diagonal view.
        $view = $scene.FindName('Viewport')
        $camera = $view.Camera
        $oldPosition = $camera.Position
        $oldDirection = $camera.LookDirection
        $oldUp = $camera.UpDirection
        $orthographic = $camera -is [Windows.Media.Media3D.OrthographicCamera]
        $oldWidth = if ($orthographic) { $camera.Width } else { $camera.FieldOfView }
        $oldNear = $camera.NearPlaneDistance
        $oldFar = $camera.FarPlaneDistance
        try {
            $bounds = $boundsField.GetValue($scene)
            $center = [Windows.Media.Media3D.Point3D]::new(
                $bounds.X + $bounds.SizeX / 2, $bounds.Y + $bounds.SizeY / 2, $bounds.Z + $bounds.SizeZ / 2)
            $offset = [Windows.Media.Media3D.Vector3D]::new(3000, -4000, 3000)
            $camera.FarPlaneDistance = 100000
            $camera.NearPlaneDistance = 1
            $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(-3000, 4000, -3000)
            $camera.UpDirection = [Windows.Media.Media3D.Vector3D]::new(0, 0, 1)
            $camera.Position = [Windows.Media.Media3D.Point3D]::Add($center, $offset)
            if ($orthographic) { $camera.Width = 8000 } else { $camera.FieldOfView = 45 }
            $editor.UpdateLayout()
            # Read back the original stroked figures. WPF's flattening operation
            # can discard unfilled figures (all twelve here use isFilled:false).
            $figures = [Windows.Media.PathGeometry]::CreateFromGeometry($outline.Data).Figures
            Assert ($figures.Count -eq 12) "A diagonal view must project all twelve edges, got $($figures.Count); bounds=$($outline.Data.Bounds)."
            foreach ($figure in $figures) {
                Assert (-not $figure.IsClosed -and -not $figure.IsFilled -and $figure.Segments.Count -eq 1 -and
                    $figure.Segments[0].IsStroked) 'A projected bounding edge is not an open stroked segment.'
                $segment = $figure.Segments[0]
                Assert ($segment -is [Windows.Media.LineSegment] -or
                    ($segment -is [Windows.Media.PolyLineSegment] -and $segment.Points.Count -eq 1)) 'A projected box edge is not straight.'
                $end = if ($segment -is [Windows.Media.LineSegment]) { $segment.Point } else { $segment.Points[0] }
                Assert ($figure.StartPoint -ne $end) 'A projected edge collapsed into a point in the diagonal view.'
            }
        } finally {
            $camera.FarPlaneDistance = $oldFar
            $camera.NearPlaneDistance = $oldNear
            if ($orthographic) { $camera.Width = $oldWidth } else { $camera.FieldOfView = $oldWidth }
            $camera.Position = $oldPosition
            $camera.LookDirection = $oldDirection
            $camera.UpDirection = $oldUp
        }
        Select-ModelingNode $editor $tree 'body'
        Assert ($button.IsEnabled -and $button.IsVisible) 'Body bounds action unavailable.'
        Assert-MeasuredBounds 100 300 50
        $assertUndo = $undo.IsEnabled
        $assertRedo = $redo.IsEnabled
        $editor.FindName('InspectorTabs').SelectedItem = $editor.FindName('SizeTrialTab')
        $editor.UpdateLayout()
        $enabled.IsChecked = $true
        Set-ModelingInput (Get-TrialInput $editor $trials 'Dimensions / Width') '400'
        Assert-MeasuredBounds 100 400 50
        $enabled.IsChecked = $false
        Assert-MeasuredBounds 100 300 50
        Click-ModelingButton $button
        Assert (-not $legend.IsVisible -and $outline.Data.IsEmpty()) 'Bounds toggle did not hide the guide.'
        Click-ModelingButton $button
        Clear-ConstructionSelection $tree
        Assert-MeasuredBounds 570 300 100

        $bodyRow = $tree.Items | Where-Object { $_.Node.Name -ceq 'body' }
        $resultRow = $tree.Items | Where-Object { $_.Node.Name -ceq 'result' }
        $otherRow = $tree.Items | Where-Object { $_.Node.Name -ceq 'other' }
        Select-ConstructionRow $tree $bodyRow $none
        Select-ConstructionRow $tree $resultRow $ctrl
        Assert-MeasuredBounds 100 300 100
        $cutter = $resultRow.Inputs | Where-Object { $_.Node.Name -ceq 'b' }
        Assert ($null -ne $cutter) 'The consumed cutter row is absent.'
        Select-ConstructionRow $tree $cutter $none
        Assert-MeasuredBounds 100 500 100

        # Pick an exact terminal in the scene and Ctrl-pick another result.
        # This is the same editor entry point used by the viewport mouse handler.
        $model = $editor.GetType().GetField('_shownConstructionModel', $flags).GetValue($editor)
        $selectionRoot = $model.GetType().GetMethod('GetSceneSelectionRoot', $flags)
        $bodyResult = @($model.ResultSolids | Where-Object { $selectionRoot.Invoke($model, @($_.PSObject.BaseObject)).Id -eq $bodyRow.Node.Id })[0]
        $otherResult = @($model.ResultSolids | Where-Object { $selectionRoot.Invoke($model, @($_.PSObject.BaseObject)).Id -eq $otherRow.Node.Id })[0]
        [void]$pick.Invoke($editor, @($bodyResult.Id))
        [void]$additivePick.Invoke($scene, @($true))
        try { [void]$pick.Invoke($editor, @($otherResult.Id)) }
        finally { [void]$additivePick.Invoke($scene, @($false)) }
        Assert-MeasuredBounds 570 300 50
        Clear-ConstructionSelection $tree
        Assert-MeasuredBounds 570 300 100

        # Hidden bodies must not enlarge either the unselected or selected AABB.
        Toggle-ConstructionVisibility $editor $otherRow
        Assert-MeasuredBounds 100 300 100
        Select-ConstructionRow $tree $bodyRow $none
        Select-ConstructionRow $tree $otherRow $ctrl
        Assert-MeasuredBounds 100 300 50
        Clear-ConstructionSelection $tree
        Toggle-ConstructionVisibility $editor $otherRow
        Assert-MeasuredBounds 570 300 100
        Select-ModelingNode $editor $tree 'result'
        Assert-MeasuredBounds 60 100 100
        Toggle-ConstructionVisibility $editor $resultRow
        Assert (-not $legend.IsVisible -and -not $button.IsEnabled -and $outline.Data.IsEmpty()) 'Hidden result retained a measurement.'
        Toggle-ConstructionVisibility $editor $resultRow
        Assert ($button.IsEnabled -and -not $legend.IsVisible) 'Showing a body unexpectedly restored old measurement.'
        Clear-ConstructionSelection $tree
        Click-ModelingButton $button
        Assert (Select-AllConstructions $editor $scene) 'Ctrl+A in scene was not handled.'
        Assert-MeasuredBounds 570 300 100
        Toggle-ConstructionVisibility $editor $bodyRow
        Assert (-not $button.IsEnabled -and -not $legend.IsVisible) 'All hidden bodies left a false measurement.'
        Clear-ConstructionSelection $tree
        Assert (-not $button.IsEnabled -and -not $legend.IsVisible) 'All hidden bodies were measurable without selection.'
        Toggle-ConstructionVisibility $editor $resultRow
        Assert ($button.IsEnabled -and -not $legend.IsVisible) 'Showing a body unexpectedly restored the cleared measurement.'
        Assert ([IO.File]::ReadAllText($lua) -ceq $source -and [IO.File]::ReadAllText($json) -ceq $expectedJson -and
            $undo.IsEnabled -eq $assertUndo -and $redo.IsEnabled -eq $assertRedo) 'Measurement or trial changed source/history.'
        Click-ModelingButton $button
        Assert-MeasuredBounds 60 100 100
        [IO.File]::WriteAllText($lua, $source.Replace(':Shift(40,0,0)', ':Shift(200,0,0)'))
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not reopen empty intersection.'
        Assert ($button.IsEnabled -and -not $legend.IsVisible) 'Reopening a template retained the previous measurement.'
        Select-ModelingNode $editor $tree 'result'
        Assert (-not $button.IsEnabled -and -not $legend.IsVisible) 'An empty Boolean result acquired false dimensions.'

        # A draft temporarily replaces accepted geometry with a ghost. The
        # active measurement must resume after applying or cancelling it.
        $editable = @'
local block = CreateBlock(100, 100, 100)
local geometry = ModelGeometry()
geometry:AddSolid(block)
Style.SetDetailedGeometry(geometry)
'@
        [IO.File]::WriteAllText($lua, $editable)
        Assert (Invoke-TestStyleTemplateOpen $editor $folder) 'Could not load editable measurement fixture.'
        Select-BodyForBoundsEdit
        Assert ($button.IsEnabled -and -not $legend.IsVisible) 'The editable block cannot be measured or retained another template measurement.'
        Click-ModelingButton $button
        Assert-MeasuredBounds 100 100 100
        (Get-ModelingField $editor $card 0).Text = '200'
        Assert (-not $legend.IsVisible -and -not $button.IsEnabled) 'A dirty draft showed the old dimensions.'
        Invoke-ModelingKey (Get-ModelingField $editor $card 0) Enter
        Assert-MeasuredBounds 200 100 100
        $resized = [IO.File]::ReadAllText($lua)
        Assert ($resized.Contains('CreateBlock(200, 100, 100)') -and $undo.IsEnabled) 'Dimension edit was not saved.'

        Select-BodyForBoundsEdit
        Assert-MeasuredBounds 200 100 100
        (Get-ModelingField $editor $card 0).Text = '300'
        Assert (-not $legend.IsVisible -and -not $button.IsEnabled) 'A cancelled size edit showed stale dimensions.'
        Invoke-ModelingKey $scene Escape
        Assert-MeasuredBounds 200 100 100
        Assert ([IO.File]::ReadAllText($lua) -ceq $resized) 'Cancelling dimension edit changed Lua.'

        Select-BodyForBoundsEdit
        Open-BodyBoundsAction 'RotateButton' 'Rotate'
        $card.FindName('AxisPreset').SelectedIndex = 2
        Set-ModelingInput (Get-ModelingField $editor $card 0) '90'
        Assert (-not $button.IsEnabled -and -not $legend.IsVisible) 'An unfinished rotation showed stale dimensions.'
        $apply = $card.FindName('ApplyButton')
        Assert ($apply.IsVisible -and $apply.IsEnabled) 'Rotation draft cannot be applied.'
        Click-ModelingButton $apply
        Assert-MeasuredBounds 100 200 100
        $rotated = [IO.File]::ReadAllText($lua)
        Assert ($rotated.Contains(':Rotate(')) 'Rotation was not saved.'

        Open-BodyBoundsAction 'ShiftButton' 'Shift'
        Set-ModelingInput (Get-ModelingField $editor $card 0) '50'
        Assert (-not $button.IsEnabled -and -not $legend.IsVisible) 'An unfinished shift showed stale dimensions.'
        Invoke-ModelingKey $scene Escape
        Assert-MeasuredBounds 100 200 100
        Assert ([IO.File]::ReadAllText($lua) -ceq $rotated) 'Cancelling a shift changed Lua.'
        Open-BodyBoundsAction 'CreateBlockButton' 'CreateBlock'
        Assert (-not $button.IsEnabled -and -not $legend.IsVisible) 'A new construction draft retained a stale frame.'
        Invoke-ModelingKey $scene Escape
        Assert-MeasuredBounds 100 200 100
        Assert ([IO.File]::ReadAllText($lua) -ceq $rotated -and [IO.File]::ReadAllText($json) -ceq $expectedJson) 'Cancelling drafts or measurement changed source.'
    } finally {
        if ($enabled.IsChecked) { $enabled.IsChecked = $false }
        [IO.File]::WriteAllText($json, $originalJson)
        [IO.File]::WriteAllText($lua, $original)
        [void](Invoke-TestStyleTemplateOpen $editor $folder)
    }
}
