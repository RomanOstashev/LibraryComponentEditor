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
local b = CreateBlock(100,100,100):Shift(40,0,0)
local result = Intersect(a,b)
local geometry = ModelGeometry()
geometry:AddSolid(body)
geometry:AddSolid(result)
Style.SetDetailedGeometry(geometry)
'@
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $folder = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $tree = $editor.FindName('Constructions')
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
        Assert ($open.Invoke($editor, $folder)) 'Could not load bounding box fixture.'
        $expectedJson = [IO.File]::ReadAllText($json)
        Assert ($button.IsVisible -and -not $button.IsEnabled -and -not $button.Focusable -and -not $legend.IsVisible -and
            $button.Parent -eq $undo.Parent -and $null -eq $editor.FindName('ModelingTools').FindName('BodyBoundsButton')) 'Body bounds must be a non-focusable main toolbar command, visible but disabled without selection.'
        Select-ModelingNode $editor $tree 'body'
        Assert ($button.IsEnabled -and $button.IsVisible) 'Body bounds action unavailable.'
        Assert-ActionIcon $button 'BodyBoundsActionIcon'
        Click-ModelingButton $button
        Click-ModelingButton $scene.FindName('FitModelButton')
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
        Assert (-not $button.IsEnabled -and -not $legend.IsVisible) 'Deselection retained a measured body.'
        Select-ModelingNode $editor $tree 'result'
        Click-ModelingButton $button
        Assert-MeasuredBounds 60 100 100
        $resultRow = $tree.Items | Where-Object { $_.Node.Name -ceq 'result' }
        Toggle-ConstructionVisibility $editor $resultRow
        Assert (-not $legend.IsVisible -and -not $button.IsEnabled -and $outline.Data.IsEmpty()) 'Hidden result retained a measurement.'
        Toggle-ConstructionVisibility $editor $resultRow
        Assert ($button.IsEnabled -and -not $legend.IsVisible) 'Showing a body unexpectedly restored old measurement.'
        Assert ([IO.File]::ReadAllText($lua) -ceq $source -and [IO.File]::ReadAllText($json) -ceq $expectedJson -and
            $undo.IsEnabled -eq $assertUndo -and $redo.IsEnabled -eq $assertRedo) 'Measurement or trial changed source/history.'
        [IO.File]::WriteAllText($lua, $source.Replace(':Shift(40,0,0)', ':Shift(200,0,0)'))
        Assert ($open.Invoke($editor, $folder)) 'Could not reopen empty intersection.'
        Select-ModelingNode $editor $tree 'result'
        Assert (-not $button.IsEnabled -and -not $legend.IsVisible) 'An empty Boolean result acquired false dimensions.'
    } finally {
        if ($enabled.IsChecked) { $enabled.IsChecked = $false }
        [IO.File]::WriteAllText($json, $originalJson)
        [IO.File]::WriteAllText($lua, $original)
        [void]$open.Invoke($editor, $folder)
    }
}
