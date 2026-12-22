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
        $solidActions = @('ShiftButton', 'RotateButton', 'CloneButton') | ForEach-Object { $palette.FindName($_) }
        Assert ($button.Visibility -eq 'Collapsed' -and -not $button.IsEnabled -and $frame.Visibility -eq 'Collapsed') 'Actions are visible without a selected object.'
        Assert-ActionIcon $button 'ReversePortAxisIcon' 22
        $root = $editor.FindName('Constructions').FindName('TemplateRoot')
        $row = $root.Items | Where-Object Icon -eq 'Port'
        $item = $root.ItemContainerGenerator.ContainerFromItem($row)
        Assert ($null -ne $item) 'No placed port in the tree.'
        $item.IsSelected = $true
        [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
        Assert ($button.IsVisible -and $button.IsEnabled -and $frame.IsVisible -and
            @($solidActions | Where-Object Visibility -ne 'Collapsed').Count -eq 0) 'Port selection must show only reversal.'
        $editor.UpdateLayout()
        $zero = [Windows.Point]::new(0, 0)
        Assert ([Math]::Abs($button.TranslatePoint($zero, $palette).X -
            $palette.FindName('CreateBlockButton').TranslatePoint($zero, $palette).X) -le 1) 'The port action did not move to the first column.'

        $card = $editor.FindName('ModelingDraft')
        Click-ModelingButton ($card.FindName('PickPointButton'))
        Assert ($button.IsVisible -and -not $button.IsEnabled) 'Reversal must remain visible but disabled while picking a point.'
        Invoke-ModelingKey (Get-ModelingField $editor $card 0) Escape
        Assert $button.IsEnabled 'Reversal did not become available after exiting point picking.'

        $scene = $editor.FindName('Scene')
        $flags = [Reflection.BindingFlags]'Instance, NonPublic'
        $guides = $scene.GetType().GetField('_portGuides', $flags)
        Click-ModelingButton $button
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
            @($solidActions | Where-Object IsVisible).Count -eq 3) 'Switching to a body must hide reversal and show body actions.'
        $root.IsSelected = $true
        Assert ($frame.Visibility -eq 'Collapsed') 'Selecting template root must hide the action panel.'
        Open-TestStyleTemplate $editor $folder
        Assert ([IO.File]::ReadAllText($json) -ceq $parameters) 'Port metadata or flowDirection changed.'
    } finally {
        [IO.Directory]::Delete($folder, $true)
    }
}
