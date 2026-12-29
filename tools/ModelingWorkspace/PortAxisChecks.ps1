function Select-AxisCheckPort($editor) {
    $editor.UpdateLayout()
    $root = $editor.FindName('Constructions')
    $row = $root.Items | Where-Object Icon -eq 'Port'
    $item = $root.ItemContainerGenerator.ContainerFromItem($row)
    Assert ($null -ne $item) 'No placed port in the tree.'
    $item.IsSelected = $true
    [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
}

function Test-PortAxisReversal($editor) {
    $folder = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString()))).FullName
    try {
        $json = Join-Path $folder 'parameters.json'
        $lua = Join-Path $folder 'script.lua'
        $parameters = '{"metadata":{"defaultName":"Port reversal"},"ports":[{"name":"Control","text":"Control","flowDirection":"InletAndOutlet","systemCategories":["PowerCircuit"]}],"styleParameters":[]}'
        $script = @'
-- Keep this comment
local block = CreateBlock(200, 200, 80)
local geometry = ModelGeometry()
geometry:AddSolid(block)
Style.SetDetailedGeometry(geometry)
Style.GetPort("Control"):SetPlacement(Placement3D(Point3D(20, 30, 40), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))
'@
        [IO.File]::WriteAllText($json, $parameters)
        [IO.File]::WriteAllText($lua, $script)
        Open-TestStyleTemplate $editor $folder
        $editor.UpdateLayout()
        $palette = $editor.FindName('ModelingTools')
        $button = $palette.FindName('ReversePortAxisButton')
        $frame = $palette.FindName('ActionsFrame')
        $solidActions = @('ShiftButton', 'RotateButton', 'CloneButton', 'ScaleButton', 'TransformButton', 'TangentEdgesButton') | ForEach-Object { $palette.FindName($_) }
        Assert ($button.Visibility -eq 'Collapsed' -and -not $button.IsEnabled -and $frame.Visibility -eq 'Collapsed') 'Actions are visible without a selected object.'
        Assert-ActionIcon $button 'ReversePortAxisIcon' 22
        $root = $editor.FindName('Constructions')
        Select-AxisCheckPort $editor
        Assert ($button.IsVisible -and $button.IsEnabled -and $frame.IsVisible -and
            @($solidActions | Where-Object Visibility -ne 'Collapsed').Count -eq 0) 'Port selection must show only reversal.'
        Assert ($editor.FindName('BodyBoundsButton').IsVisible -and $editor.FindName('BodyBoundsButton').IsEnabled) 'Selecting only a port must keep measurement of all visible solids available.'
        Assert-ModelingActionColumns $editor $palette @($button)

        $card = $editor.FindName('ModelingDraft')
        Test-PlacedPortFieldNavigation $editor $card $lua $json $script $parameters
        # History restores the selected port but closes its edit card. Re-select
        # it explicitly before testing point picking, just as a user would.
        Clear-ConstructionSelection $root
        Select-AxisCheckPort $editor
        Assert ($card.IsVisible -and $card.FindName('PickPointButton').IsEnabled) 'Reopened port card is unavailable after navigation/undo.'
        Click-ModelingButton ($card.FindName('PickPointButton'))
        Assert ($button.IsVisible -and -not $button.IsEnabled) 'Reversal must remain visible but disabled while picking a point.'
        Invoke-LceShortcut $editor $root I Shift
        Assert ([IO.File]::ReadAllText($lua) -ceq $script) 'Unavailable reversal changed Lua.'
        Invoke-ModelingKey (Get-ModelingField $editor $card 0) Escape
        Assert $button.IsEnabled 'Reversal did not become available after exiting point picking.'

        $scene = $editor.FindName('Scene')
        $flags = [Reflection.BindingFlags]'Instance, NonPublic'
        $guides = $scene.GetType().GetField('_portGuides', $flags)
        Invoke-LceShortcut $editor $root I Shift
        $flipped = $script.Replace('Vector3D(0, 0, 1)', 'Vector3D(0, 0, -1)')
        Assert ([IO.File]::ReadAllText($lua) -ceq $flipped -and [IO.File]::ReadAllText($json) -ceq $parameters) 'Reversal changed origin, X axis or JSON.'
        $guide = $guides.GetValue($scene)['Control']
        $axis = $guide.GetType().GetField('_axis', $flags).GetValue($guide)
        $position = $guide.GetType().GetField('_position', $flags).GetValue($guide)
        Assert ($axis.Z -eq -1 -and $position.X -eq 20 -and $position.Y -eq 30 -and $position.Z -eq 40) 'The marker did not reverse in place.'

        Click-ModelingButton $button
        Assert ([IO.File]::ReadAllText($lua) -ceq $script) 'Double reversal did not restore the placement.'
        Click-ModelingButton ($editor.FindName('UndoModelingButton'))
        Assert ([IO.File]::ReadAllText($lua) -ceq $flipped) 'Undo did not restore the previous direction.'
        Click-ModelingButton ($editor.FindName('RedoModelingButton'))
        Assert ([IO.File]::ReadAllText($lua) -ceq $script) 'Redo did not restore the original direction.'
        Select-ModelingNode $editor $root 'block'
        Assert ($button.Visibility -eq 'Collapsed' -and
            @($solidActions | Where-Object IsVisible).Count -eq 6) 'Switching to a body must hide reversal and show body actions.'
        Clear-ConstructionSelection $root
        Assert ($frame.Visibility -eq 'Collapsed') 'Clearing the tree selection must hide the action panel.'
        Open-TestStyleTemplate $editor $folder
        Assert ([IO.File]::ReadAllText($json) -ceq $parameters) 'Port metadata or flowDirection changed.'

        Test-PortAxisSourceConflicts $editor $folder $parameters $script $flipped
    } finally {
        [IO.Directory]::Delete($folder, $true)
    }
}


function Test-PortAxisSourceConflicts($editor, [string]$folder, [string]$parameters, [string]$script, [string]$flipped) {
    $json = Join-Path $folder 'parameters.json'
    $lua = Join-Path $folder 'script.lua'
    $button = $editor.FindName('ModelingTools').FindName('ReversePortAxisButton')
    $scene = $editor.FindName('Scene')
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $guides = $scene.GetType().GetField('_portGuides', $flags)
    Select-AxisCheckPort $editor
    Assert $button.IsEnabled 'Reversal missing after reopening the template.'
    [IO.File]::WriteAllText($lua, $flipped)
    Click-ModelingButton $button
    Assert ([IO.File]::ReadAllText($lua) -ceq $flipped -and [IO.File]::ReadAllText($json) -ceq $parameters -and
        -not $editor.FindName('UndoModelingButton').IsEnabled -and
        $editor.FindName('ConstructionSourceStatus').IsVisible) 'Reversal overwrote external Lua or recorded a history step.'
    $guide = $guides.GetValue($scene)['Control']
    Assert ($guide.GetType().GetField('_axis', $flags).GetValue($guide).Z -eq -1 -and $button.IsEnabled) 'External Lua was not reflected in the selected marker and renewed action.'
    Click-ModelingButton $button
    Assert ([IO.File]::ReadAllText($lua) -ceq $script) 'Reversal did not work after reviewing external changes.'

    $changedJson = $parameters.Replace('"text":"Control"', '"text":"Renamed externally"')
    [IO.File]::WriteAllText($json, $changedJson)
    Click-ModelingButton $button
    Assert ([IO.File]::ReadAllText($lua) -ceq $script -and [IO.File]::ReadAllText($json) -ceq $changedJson) 'Reversal ignored an external JSON change.'

    $definition = ($parameters | ConvertFrom-Json).ports[0]
    foreach ($entries in @(@{ ports = @() }, @{ ports = @($definition, $definition) })) {
        $invalidJson = $parameters | ConvertFrom-Json
        $invalidJson.ports = $entries.ports
        $invalidText = $invalidJson | ConvertTo-Json -Depth 8
        [IO.File]::WriteAllText($json, $invalidText)
        Open-TestStyleTemplate $editor $folder
        Select-AxisCheckPort $editor
        Assert ($button.IsVisible -and -not $button.IsEnabled) 'Reversal was enabled without a unique JSON definition.'
        Click-ModelingButton $button
        Assert ([IO.File]::ReadAllText($lua) -ceq $script -and [IO.File]::ReadAllText($json) -ceq $invalidText) 'Invalid port definition was edited.'
    }
}


function Test-PlacedPortFieldNavigation($editor, $card, [string]$lua, [string]$json, [string]$script, [string]$parameters) {
    $x = Get-ModelingField $editor $card 0
    [void]$x.Focus()
    Set-ModelingInput $x '=20 + 5'
    Invoke-ModelingKey $x Tab
    [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
    $y = Get-ModelingField $editor $card 1
    $first = [IO.File]::ReadAllText($lua)
    Assert ($y.IsKeyboardFocused -and $first -ceq $script.Replace('Point3D(20, 30, 40)', 'Point3D((20 + 5), 30, 40)')) 'Tab lost the next port field after formula autosave/reload.'
    Set-ModelingInput $y '31'
    Invoke-ModelingKey $y Tab
    [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
    $z = Get-ModelingField $editor $card 2
    Assert ($z.IsKeyboardFocused -and [IO.File]::ReadAllText($lua) -ceq $first.Replace('), 30, 40)', '), 31, 40)') -and
        [IO.File]::ReadAllText($json) -ceq $parameters) 'Tab lost focus or changed unrelated port data after literal autosave.'
    $undo = $editor.FindName('UndoModelingButton')
    Click-ModelingButton $undo
    Assert ([IO.File]::ReadAllText($lua) -ceq $first) 'Tab did not create one undo step per saved port edit.'
    Click-ModelingButton $undo
    Assert ([IO.File]::ReadAllText($lua) -ceq $script) 'Undo did not restore the original port placement.'
}
