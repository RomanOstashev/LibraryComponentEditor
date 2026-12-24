function Test-TreeLayout($editor) {
    $folder = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString()))).FullName
    $tree = $editor.FindName('Constructions')
    $oldWidth = $tree.Width
    $oldHeight = $tree.Height
    try {
        $json = Join-Path $folder 'parameters.json'
        $lua = Join-Path $folder 'script.lua'
        $lines = @('local original = CreateBlock(100, 100, 100)')
        $previous = 'original'
        for ($i = 1; $i -le 16; $i++) {
            $lines += "local copy_$i = ${previous}:Clone():Shift(100,0,0)"
            $previous = "copy_$i"
        }
        $lines += @('local geometry = ModelGeometry()', "geometry:AddSolid($previous)", 'Style.SetDetailedGeometry(geometry)', 'local sibling = CreateBlock(20,20,20)')
        [IO.File]::WriteAllText($json, '{"metadata":{"defaultName":"Deep tree"}}')
        [IO.File]::WriteAllText($lua, ($lines -join "`n"))
        Open-TestStyleTemplate $editor $folder
        $tree.Width = 150
        $tree.Height = 100
        $flags = [Reflection.BindingFlags]'Instance, NonPublic'
        $wheel = $tree.GetType().GetMethod('PinnedWheelDistance', [Reflection.BindingFlags]'Static, NonPublic')
        Assert ($wheel.Invoke($null, @([int]120,[int]-1,[double]100)) -eq 100 -and $wheel.Invoke($null, @([int]-120,[int]-1,[double]100)) -eq -100 -and $wheel.Invoke($null, @([int]120,[int]3,[double]100)) -eq 60) 'Pinned wheel did not respect page scrolling or direction.'
        [void]$tree.GetType().GetMethod('SetExpansion', $flags).Invoke($tree, @($true))
        $editor.UpdateLayout()
        $row = $tree.Items | Where-Object { $_.Node.Name -ceq 'original' }
        $container = $tree.ItemContainerGenerator.ContainerFromItem($row)
        $firstEye = Find-ConstructionEye $container
        $deep = $container
        for ($i = 0; $i -lt 11; $i++) {
            $next = $row.Inputs | Where-Object { $_.Icon -in @('Clone', 'Shift') } | Select-Object -First 1
            $deep = $deep.ItemContainerGenerator.ContainerFromItem($next)
            $row = $next
        }
        Assert ($row.Icon -ceq 'Clone') 'Deep eye check must target a body, not a transformation.'
        $deepEye = Find-ConstructionEye $deep
        $zero = [Windows.Point]::new(0,0)
        $firstX = $firstEye.TranslatePoint($zero,$tree).X
        $deepX = $deepEye.TranslatePoint($zero,$tree).X
        Assert ($deepEye.IsVisible -and $firstEye.IsVisible -and [Math]::Abs($firstX-$deepX) -lt 2 -and $deepX+$deepEye.ActualWidth -le $tree.ActualWidth) 'Deep rows push eyes out of the fixed column.'
        $scroll = $tree.Template.FindName('TreeScrollViewer',$tree)
        $sticky = $tree.Template.FindName('StickyAncestorRows',$tree)
        $shadow = $tree.Template.FindName('StickyAncestorShadow',$tree)
        Assert ($shadow.Visibility -eq 'Collapsed' -and -not $shadow.IsHitTestVisible) 'The sticky shadow appeared without pinned rows or intercepted input.'
        $scroll.ScrollToVerticalOffset(85)
        $editor.UpdateLayout()
        Assert ($sticky.Items.Count -gt 0 -and $sticky.Items[0].Caption -and $sticky.Items.Count*20 -lt $scroll.ViewportHeight) 'Scrolling deep branches did not show a bounded sticky ancestor stack.'
        Assert ($shadow.Visibility -eq 'Visible' -and $shadow.Height -eq 6 -and $shadow.Background -is [Windows.Media.LinearGradientBrush]) 'Pinned rows have no soft shadow.'
        $scroll.ScrollToTop()
        $editor.UpdateLayout()
        Assert ($sticky.Items.Count -eq 0 -and $shadow.Visibility -eq 'Collapsed') 'Sticky ancestors or shadow remained after scrolling to the top.'
    } finally {
        $tree.Width = $oldWidth
        $tree.Height = $oldHeight
        [IO.Directory]::Delete($folder, $true)
    }
}
