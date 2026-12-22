function Test-PortVisibility($editor) {
    $folder = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString()))).FullName
    try {
        $json = Join-Path $folder 'parameters.json'
        $lua = Join-Path $folder 'script.lua'
        $parameters = '{"metadata":{"defaultName":"Port visibility"},"ports":[{"name":"Control","text":"Контроль","flowDirection":"InletAndOutlet","systemCategories":["PowerCircuit"]},{"name":"Aux","text":"Запасной","flowDirection":"InletAndOutlet","systemCategories":["PowerCircuit"]}]}'
        $script = 'Style.GetPort("Control"):SetPlacement(Placement3D(Point3D(0, 0, 0), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))'
        [IO.File]::WriteAllText($json, $parameters)
        [IO.File]::WriteAllText($lua, $script)
        Open-TestStyleTemplate $editor $folder
        $scene = $editor.FindName('Scene')
        $toggle = $scene.FindName('TogglePortsButton')
        $notice = $scene.FindName('UnplacedPortsNotice')
        $hoverNotice = $scene.FindName('PortHoverNotice')
        $viewport = $scene.FindName('Viewport')
        Reset-SceneCamera $viewport
        $editor.UpdateLayout()
        $flags = [Reflection.BindingFlags]'Instance, NonPublic'
        $guides = $scene.GetType().GetField('_portGuides', $flags).GetValue($scene)
        Assert ($toggle.IsEnabled -and $guides.Count -eq 1 -and $notice.IsVisible -and
            $scene.FindName('UnplacedPortsText').Text -ceq 'Без положения: Запасной (Aux)') 'Unplaced ports must have a distinct status and no fictional 3D position.'
        $guide = $guides['Control']
        $guideType = $guide.GetType()
        $point = $guideType.GetField('_origin', $flags).GetValue($guide)
        $marker = $guideType.GetField('_marker', $flags).GetValue($guide)
        $arrow = $guideType.GetField('_arrow', $flags).GetValue($guide)
        Assert ($null -ne $point -and $marker.Visibility -eq 'Visible' -and $arrow.Visibility -eq 'Visible') 'The placed port did not appear.'
        $hit = $scene.GetType().GetMethod('HitPortMarker', $flags)
        $hover = $scene.GetType().GetMethod('UpdatePortHover', $flags)
        $select = $scene.GetType().GetMethod('SelectAt', $flags)
        [void]$hover.Invoke($scene, @($point))
        Assert ($hoverNotice.IsVisible -and $scene.FindName('PortHoverText').Text -ceq 'Контроль (Control)') 'Hover did not show the port name.'
        [void]$select.Invoke($scene, @($point))
        $card = $editor.FindName('ModelingDraft')
        Assert $card.IsVisible 'Visible marker did not select the port.'
        Click-ModelingButton $toggle
        Assert ($marker.Visibility -eq 'Collapsed' -and $arrow.Visibility -eq 'Collapsed' -and
            -not $notice.IsVisible -and -not $hoverNotice.IsVisible -and $null -eq $hit.Invoke($scene, @($point)) -and
            $card.IsVisible) 'Hiding markers must remove hit testing and hover without dropping selection.'
        $root = $editor.FindName('Constructions').FindName('TemplateRoot')
        Assert ($root.Items | Where-Object Icon -eq 'Port') 'Visibility removed the port tree row.'
        Click-ModelingButton ($card.FindName('PickPointButton'))
        $picking = $scene.GetType().GetProperty('IsPickingWorkPlanePoint', $flags)
        Assert ($picking.GetValue($scene)) 'Hiding markers stopped placement.'
        Click-ModelingButton $toggle
        [void]$hover.Invoke($scene, @($point))
        Assert (-not $hoverNotice.IsVisible -and $picking.GetValue($scene)) 'Point picking showed a saved marker hover or was stopped by the toggle.'
        $scene.GetType().GetMethod('SetWorkPlanePicking', $flags).Invoke($scene, @($false))
        [void]$hover.Invoke($scene, @($point))
        Assert ($marker.Visibility -eq 'Visible' -and $arrow.Visibility -eq 'Visible' -and
            $notice.IsVisible -and $hoverNotice.IsVisible -and $hit.Invoke($scene, @($point)) -ceq 'Control') 'Showing markers did not restore visuals, hover and hit testing.'
        Assert ([IO.File]::ReadAllText($json) -ceq $parameters -and [IO.File]::ReadAllText($lua) -ceq $script) 'Visibility changed Lua or JSON.'

        $empty = [IO.Directory]::CreateDirectory((Join-Path $folder 'empty')).FullName
        [IO.File]::WriteAllText((Join-Path $empty 'parameters.json'), '{"metadata":{"defaultName":"No ports"}}')
        [IO.File]::WriteAllText((Join-Path $empty 'script.lua'), '')
        Open-TestStyleTemplate $editor $empty
        Assert (-not $toggle.IsEnabled -and -not $notice.IsVisible -and -not $hoverNotice.IsVisible -and $guides.Count -eq 0) 'Port visibility is available or leaves stale markers without ports.'
    } finally {
        [IO.Directory]::Delete($folder, $true)
    }
}
