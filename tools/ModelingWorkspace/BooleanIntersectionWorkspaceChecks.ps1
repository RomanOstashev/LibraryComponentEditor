function Test-BooleanIntersectionWorkspace($editor, [string]$json, [string]$lua) {
    $original = [IO.File]::ReadAllText($lua)
    $originalJson = [IO.File]::ReadAllText($json)
    $parameters = $originalJson | ConvertFrom-Json
    $parameters | Add-Member NoteProperty styleParameters @(@{ name = 'Dimensions'; text = 'Dimensions'; params = @(
        @{ name = 'Offset'; text = 'Offset'; type = 'Length'; default = 40; min = 0; max = 200 }
    ) }) -Force
    $source = @'
local offset = Style.GetParameterValues()["Dimensions"]["Offset"]
local a = CreateBlock(100, 100, 100)
local b = CreateBlock(100, 100, 100, Placement3D(Point3D(offset,0,0), Vector3D(0,0,1), Vector3D(1,0,0)))
local geometry = ModelGeometry()
geometry:AddSolid(a)
geometry:AddSolid(b)
Style.SetDetailedGeometry(geometry)
'@
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $folder = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $tree = $editor.FindName('Constructions')
    $palette = $editor.FindName('ModelingTools')
    $button = $palette.FindName('IntersectButton')
    $card = $editor.FindName('ModelingDraft')
    $scene = $editor.FindName('Scene')
    $phantom = $scene.FindName('DraftGeometry')
    $accepted = $scene.FindName('AcceptedGeometry')
    $apply = $card.FindName('ApplyButton')
    $cancel = $card.FindName('CancelButton')
    $trialTab = $editor.FindName('SizeTrialTab')
    $trials = $editor.FindName('SizeTrials')
    $enabled = $trials.FindName('TrialEnabled')
    $status = $editor.FindName('ConstructionSourceStatus')
    try {
        [IO.File]::WriteAllText($json, ($parameters | ConvertTo-Json -Depth 8))
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not load intersection fixture.'
        Assert (-not $button.IsEnabled) 'Intersection available without selection.'
        $none = [Windows.Input.ModifierKeys]::None
        $ctrl = [Windows.Input.ModifierKeys]::Control
        $a = $tree.Items | Where-Object { $_.Node.Name -ceq 'a' }
        $b = $tree.Items | Where-Object { $_.Node.Name -ceq 'b' }
        Select-ConstructionRow $tree $a $none
        Select-ConstructionRow $tree $b $ctrl
        Assert ($button.IsEnabled) 'Two valid operands did not enable intersection.'
        Assert-ActionIcon $button 'IntersectActionIcon' 22
        Invoke-LceShortcut $editor $tree I Alt
        Assert ($card.FindName('BodyTab').Header -ceq 'Пересечение' -and
            (Get-BooleanOperandChoice $editor $card 0).DataContext.Label -ceq 'Операнд 1' -and
            (Get-BooleanOperandChoice $editor $card 1).DataContext.Label -ceq 'Операнд 2') 'Intersection card labels changed.'
        Assert ($apply.IsEnabled -and [Math]::Abs($phantom.Content.Bounds.SizeX - 60) -lt 1e-6 -and
            [Math]::Abs((Get-BooleanMeshVolume $phantom.Content) - 600000) -lt 0.01 -and
            [IO.File]::ReadAllText($lua) -ceq $source) 'Intersection phantom is wrong or changed saved source.'
        Invoke-ModelingKey $tree Enter
        $saved = [IO.File]::ReadAllText($lua)
        Assert ($saved.Contains('Intersect(a, b)') -and $accepted.Content.Children.Count -eq 1) 'Intersection did not publish one body.'
        $result = $tree.Items | Where-Object { $_.Node.Operation -ceq 'Intersect' }
        Assert ($result.Caption -ceq 'Пересечение' -and ($result.Inputs.Caption -join '|') -ceq 'Параллелепипед · Операнд 1|Параллелепипед · Операнд 2') 'Intersection tree labels changed.'
        $expectedJson = [IO.File]::ReadAllText($json)
        $editor.FindName('InspectorTabs').SelectedItem = $trialTab
        $editor.UpdateLayout()
        $enabled.IsChecked = $true
        $trialInput = Get-TrialInput $editor $trials 'Dimensions / Offset'
        Set-ModelingInput $trialInput '120'
        Assert ($accepted.Content.Children.Count -eq 0 -and $status.Text.Contains('не содержит объёма') -and
            [IO.File]::ReadAllText($lua) -ceq $saved -and [IO.File]::ReadAllText($json) -ceq $expectedJson) 'Separated trial displayed stale geometry or saved trial values.'
        $enabled.IsChecked = $false
        Assert ($accepted.Content.Children.Count -eq 1 -and [Math]::Abs($accepted.Content.Bounds.SizeX - 60) -lt 1e-6 -and
            -not $status.Text.Contains('не содержит объёма')) 'Reset did not restore overlapping geometry or clear warning.'
        # Empty is a valid result, not a bad native input. Save it and preserve both operands.
        [IO.File]::WriteAllText($lua, $source.Replace('Point3D(offset,0,0)', 'Point3D(120,0,0)'))
        Assert ($open.Invoke($editor, $folder)) 'Could not open separated fixture.'
        $a = $tree.Items | Where-Object { $_.Node.Name -ceq 'a' }
        $b = $tree.Items | Where-Object { $_.Node.Name -ceq 'b' }
        Select-ConstructionRow $tree $a $none
        Select-ConstructionRow $tree $b $ctrl
        Click-ModelingButton $button
        Assert ($apply.IsEnabled -and $null -eq $phantom.Content -and $accepted.Content.Children.Count -eq 0 -and
            $card.FindName('DraftError').Text.Contains('не оставила объёма')) 'Empty intersection is not distinguishable from failure or left stale geometry.'
        # Actual routed mouse input with a valid empty draft. There is no phantom to hit anywhere.
        $view = $scene.FindName('Viewport')
        $press = [Windows.Input.MouseButtonEventArgs]::new([Windows.Input.Mouse]::PrimaryDevice,
            [Environment]::TickCount, [Windows.Input.MouseButton]::Left)
        $press.RoutedEvent = [Windows.Input.Mouse]::PreviewMouseDownEvent
        $view.Viewport.RaiseEvent($press)
        Assert ($press.Handled -and $accepted.Content.Children.Count -eq 0 -and
            [IO.File]::ReadAllText($lua).Contains('Intersect(a, b)')) 'A click could not confirm a valid empty result.'
        Assert ($open.Invoke($editor, $folder) -and $accepted.Content.Children.Count -eq 0) 'Reopening empty intersection restored false volume.'
        $result = $tree.Items | Where-Object { $_.Node.Operation -ceq 'Intersect' }
        Assert ($result -and ($result.Inputs.Node.Name -join '|') -ceq 'a|b' -and
            -not ($tree.Items | Where-Object { $_.Node.Name -in @('a','b') })) 'Empty result lost nested editable operands.'
        Select-ModelingNode $editor $tree $result.Node.Name
        Invoke-ModelingKey $tree Delete
        Assert ($accepted.Content.Children.Count -eq 2) 'Deleting empty result did not restore both inputs.'
    } finally {
        if ($enabled.IsChecked) { $enabled.IsChecked = $false }
        if ($card.IsVisible) { Invoke-ModelingKey $tree Escape }
        [IO.File]::WriteAllText($json, $originalJson)
        [IO.File]::WriteAllText($lua, $original)
        [void]$open.Invoke($editor, $folder)
    }
}
