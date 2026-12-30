function Test-ConstructionCommit($editor, [string]$json, [string]$lua) {
    $palette = $editor.FindName('ModelingTools')
    $card = $editor.FindName('ModelingDraft')
    $scene = $editor.FindName('Scene')
    $tree = $editor.FindName('Constructions')

    $viewport = $scene.FindName('AcceptedGeometry')
    $edges = $scene.FindName('AcceptedEdges')
    $selectedEdges = $scene.FindName('SelectedEdges')
    $preview = $scene.FindName('DraftGeometry')
    $draftEdges = $scene.FindName('DraftEdges')
    $solidColor = [Windows.Media.ColorConverter]::ConvertFromString('#F5F5F5')
    $solidEdgeColor = [Windows.Media.ColorConverter]::ConvertFromString('#303030')
    $draftEdgeColor = [Windows.Media.ColorConverter]::ConvertFromString('#FF36FF')
    $blockButton = $palette.FindName('CreateBlockButton')
    $sources = $editor.FindName('SourcesPane')
    $luaView = $sources.FindName('LuaSource')
    $code = $luaView.FindName('Code')
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $edit = $editor.GetType().GetMethod('EditPrimitive', $flags)
    $sync = $sources.GetType().GetMethod('SynchronizeLua', $flags)
    $original = $code.Text
    $jsonHash = (Get-FileHash -LiteralPath $json).Hash

    Click-ModelingButton $blockButton
    $first = Get-ModelingField $editor $card 0
    $first.Text = '0'
    Assert (-not $preview.Content) 'Apply remained active for an invalid width.'
    $first.Text = '910'
    Assert ($null -ne $preview.Content) 'Apply did not recover when the input became valid.'
    Invoke-ModelingKey $first Escape
    Assert (-not $card.IsVisible -and -not $preview.Content -and $tree.Items.Count -eq 0 -and
        $code.Text -ceq $original) 'Escape left a construction after canceling creation.'

    $firstBasis = New-ModelingBasis $editor $card 0 0 35.25
    Click-ModelingButton $blockButton
    $first = Get-ModelingField $editor $card 0
    $first.Text = '1000'
    (Get-ModelingField $editor $card 1).Text = '300'
    (Get-ModelingField $editor $card 2).Text = '500'
    Select-ModelingPlacement $editor $card $firstBasis
    Invoke-ModelingKey (Get-ModelingField $editor $card 2) Enter
    $created = $code.Text
    Assert ($created -cmatch 'local block_1 = CreateBlock\(1000, 300, 500, placement_1\)' -and
        $created -match 'detailedGeometry:AddSolid\(block_1\)' -and $created -match 'Style.SetDetailedGeometry\(detailedGeometry\)' -and
        $tree.Items.Count -eq 2 -and $tree.SelectedItem.Node.Name -ceq 'block_1' -and -not $card.IsVisible -and -not $preview.Content -and
        $viewport.Content.Children.Count -eq 1 -and $viewport.Content.Bounds.SizeX -eq 1000 -and
        $viewport.Content.Bounds.SizeY -eq 300 -and $viewport.Content.Bounds.SizeZ -eq 500 -and
        $viewport.Content.Bounds.Z -eq 35.25 -and [IO.File]::ReadAllText($lua) -ceq $created) 'Enter did not publish and save the block with a decimal point.'
    if ($original.StartsWith('-- LCE: RengaObjectType=')) {
        Assert ($created.StartsWith($original)) 'Creating a body moved or removed the object type header.'
    }
    $editor.UpdateLayout()
    $item = $tree.ItemContainerGenerator.ContainerFromItem(($tree.Items | Where-Object { $_.Node.Name -ceq 'block_1' }))
    $icon = Find-ModelingVisual $item {
        param($element)
        $element -is [Windows.Controls.Image] -and $element.Name -eq 'ToolIcon'
    }
    Assert (($tree.Items | Where-Object { $_.Node.Name -ceq 'block_1' }).Caption -ceq 'Параллелепипед' -and $icon.IsVisible -and
        $icon.Source -eq $blockButton.Content.Source -and $icon.Parent.ToolTip -ceq 'block_1') 'The block row does not show the modeling icon and caption.'
    $id = ($tree.Items | Where-Object { $_.Node.Name -ceq 'block_1' }).Node.Id

    [void]$edit.Invoke($editor, @($id))
    Assert ($viewport.Content.Children.Count -eq 0 -and $edges.Points.Count -eq 0 -and $selectedEdges.Points.Count -eq 0 -and
        $preview.Content.Bounds.SizeX -eq 1000 -and $preview.Content.Material.Brush.Opacity -eq 0.5 -and
        $draftEdges.Color -eq $draftEdgeColor -and $draftEdges.Points.Count -eq 24) 'Editing shows the accepted body together with its draft.'
    (Get-ModelingField $editor $card 0).Text = '760'
    Close-ModelingCard $editor $card
    Assert (($tree.Items | Where-Object { $_.Node.Name -ceq 'block_1' }).Node.Id -eq $id -and $tree.SelectedItem.Node.Id -eq $id -and
        $viewport.Content.Bounds.SizeX -eq 1000 -and $code.Text -ceq $created -and [IO.File]::ReadAllText($lua) -ceq $created -and
        $edges.Points.Count -eq 0 -and $selectedEdges.Points.Count -eq 24 -and
        -not $preview.Content -and $draftEdges.Points.Count -eq 0 -and -not $card.IsVisible) 'Cancel did not restore the accepted size, edges and selection.'

    [void]$edit.Invoke($editor, @($id))
    (Get-ModelingField $editor $card 0).Text = '870'
    $newer = "-- Соседний комментарий`r`n" + $created
    $code.Text = $newer
    Submit-ModelingBody $editor $card
    Assert ($card.IsVisible -and $card.FindName('DraftError').Text -match 'Lua изменился' -and
        $code.Text -ceq $newer -and $preview.Content.Bounds.SizeX -eq 870) 'A Lua conflict closed the card, discarded the draft or overwrote Lua.'
    Invoke-ModelingKey (Get-ModelingField $editor $card 0) Escape
    Assert ($code.Text -ceq $newer -and $viewport.Content.Bounds.SizeX -eq 1000) 'Escape overwrote manual Lua edits.'

    [void]$edit.Invoke($editor, @($id))
    (Get-ModelingField $editor $card 0).Text = '640'
    $external = "-- Внешняя правка`r`n" + $created
    [IO.File]::WriteAllText($lua, $external)
    Submit-ModelingBody $editor $card
    Assert ($card.IsVisible -and $card.FindName('DraftError').Text.Contains('Не удалось сохранить script.lua.') -and
        $code.Text -ceq $newer -and [IO.File]::ReadAllText($lua) -ceq $external -and
        $preview.Content.Bounds.SizeX -eq 640 -and ($tree.Items | Where-Object { $_.Node.Name -ceq 'block_1' }).Node.Id -eq $id) 'A failed save changed the file or lost the draft.'
    [IO.File]::WriteAllText($lua, $created)
    Invoke-ModelingKey (Get-ModelingField $editor $card 0) Enter
    $updated = $newer.Replace('CreateBlock(1000,', 'CreateBlock(640,')
    Assert ($code.Text -ceq $updated -and [IO.File]::ReadAllText($lua) -ceq $updated -and
        $tree.Items.Count -eq 2 -and ($tree.Items | Where-Object { $_.Node.Name -ceq 'block_1' }).Node.Id -eq $id -and
        $viewport.Content.Bounds.SizeX -eq 640 -and $viewport.Content.Bounds.Z -eq 35.25 -and
        $viewport.Content.Children[0].Material.Brush.Color -eq $solidColor -and
        $viewport.Content.Children[0].Material.Brush.Opacity -eq 1 -and -not $preview.Content) 'Enter did not replace the draft with the opaque body or preserve its node and placement.'
    Assert ($tree.SelectedItem.Node.Id -eq $id -and $edges.Points.Count -eq 0 -and $draftEdges.Points.Count -eq 0 -and
        $selectedEdges.Points.Count -eq 24 -and $selectedEdges.Color -eq $draftEdgeColor -and
        $selectedEdges.Thickness -eq 1.25 -and $selectedEdges.Thickness -eq $edges.Thickness -and
        $selectedEdges.Thickness -eq $draftEdges.Thickness) 'Enter did not leave a single magenta outline with the standard edge thickness.'

    $secondBasis = New-ModelingBasis $editor $card 2500 0 0
    Click-ModelingButton $blockButton
    Select-ModelingPlacement $editor $card $secondBasis
    Invoke-ModelingKey $editor.FindName('Constructions') Enter
    Assert ([IO.File]::ReadAllText($lua) -ceq $code.Text -and $code.Text -cmatch 'local block_2 = CreateBlock') 'Apply did not save the second block.'
    Click-ModelingButton $blockButton
    Submit-ModelingBody $editor $card
    $final = $code.Text
    $geometry = $final.IndexOf('local detailedGeometry = ModelGeometry()')
    $publication = $final.IndexOf('Style.SetDetailedGeometry(detailedGeometry)')
    Assert ($tree.Items.Count -eq 5 -and $viewport.Content.Children.Count -eq 3 -and
        $geometry -ge 0 -and @([regex]::Matches($final, 'ModelGeometry\(\)')).Count -eq 1 -and
        @([regex]::Matches($final, 'Style\.SetDetailedGeometry\(')).Count -eq 1) 'The blocks do not share a single publication.'
    Assert ($edges.Points.Count -eq 48 -and $edges.Color -eq $solidEdgeColor -and
        $selectedEdges.Points.Count -eq 24) 'Selecting the new block did not leave the other two blocks with their usual edges.'
    foreach ($number in 1..3) {
        $declaration = $final.IndexOf("local block_$number = CreateBlock")
        $addSolid = $final.IndexOf("detailedGeometry:AddSolid(block_$number)")
        Assert ($declaration -ge 0 -and $declaration -lt $geometry -and $geometry -lt $addSolid -and
            $addSolid -lt $publication -and @([regex]::Matches($final, "detailedGeometry:AddSolid\(block_$number\)")).Count -eq 1) "Block $number was not declared and collected in order."
    }
    [void]$edit.Invoke($editor, @($id))
    Assert ($viewport.Content.Children.Count -eq 2 -and $edges.Points.Count -eq 24 -and $selectedEdges.Points.Count -eq 24 -and
        $viewport.Content.Bounds.Z -eq 0 -and $preview.Content.Bounds.Z -eq 35.25 -and
        $preview.Content.Bounds.SizeX -eq 640) 'Editing one body hid other bodies or kept its original visible.'
    Close-ModelingCard $editor $card
    Assert ($viewport.Content.Children.Count -eq 3 -and $edges.Points.Count -eq 48 -and $selectedEdges.Points.Count -eq 24 -and
        -not $preview.Content -and $code.Text -ceq $final) 'Cancel did not restore the whole scene.'
    Assert ([IO.File]::ReadAllText($lua) -ceq $final -and
        (Get-FileHash -LiteralPath $json).Hash -eq $jsonHash) 'Applying the draft did not save only the Lua file.'
    Assert (@([regex]::Matches($final, 'CreateBlock\(100, 100, 100\)')).Count -eq 1) 'The default block does not use the unplaced STDL call.'

    Test-ConstructionSelectionAndFit $editor $json $lua
    Test-ReopenStyleTemplate $editor $json $lua

    $existing = @(
        'local legacy = CreateBlock(800, 300, 500)',
        'local globe = CreateSphere(20)',
        'local block_2 = 42'
    ) -join "`r`n"
    $code.Text = $existing
    [void]$sync.Invoke($sources, $null)
    Click-ModelingButton $blockButton
    Submit-ModelingBody $editor $card
    Assert ($code.Text.StartsWith($existing) -and $code.Text -cmatch 'local block_3 = CreateBlock' -and
        $code.Text -cmatch 'detailedGeometry:AddSolid\(legacy\)' -and
        $code.Text -cmatch 'detailedGeometry:AddSolid\(globe\)') 'Manual names, primitive numbering or existing solids were lost.'
    $code.Text = $original
    Save-Source $luaView
    [void]$sync.Invoke($sources, $null)
}

function Test-ConstructionSelectionAndFit($editor, [string]$json, [string]$lua) {
    $tree = $editor.FindName('Constructions')

    $inspector = $editor.FindName('InspectorTabs')
    $card = $editor.FindName('ModelingDraft')
    $scene = $editor.FindName('Scene')
    $viewport = $scene.FindName('Viewport')
    $geometry = $scene.FindName('AcceptedGeometry')
    $edges = $scene.FindName('AcceptedEdges')
    $outline = $scene.FindName('SelectedEdges')
    $draftEdges = $scene.FindName('DraftEdges')
    $draft = $scene.FindName('DraftGeometry')
    $fit = $scene.FindName('FitModelButton')
    $editColor = [Windows.Media.ColorConverter]::ConvertFromString('#FF36FF')
    $luaView = $editor.FindName('SourcesPane').FindName('LuaSource')
    $code = $luaView.FindName('Code')
    $saved = $code.Text
    $jsonHash = (Get-FileHash -LiteralPath $json).Hash
    $editor.UpdateLayout()
    $tree.ItemContainerGenerator.ContainerFromItem(($tree.Items | Where-Object { $_.Node.Name -ceq 'block_1' })).IsSelected = $true
    Assert ($card.IsVisible -and $inspector.IsVisible -and $draft.Content.Bounds.SizeX -eq 640 -and
        $draftEdges.Points.Count -eq 24 -and $draftEdges.Color -eq $editColor -and
        $outline.Points.Count -eq 0) 'Tree selection did not open the body editor and highlight its preview.'
    Clear-ConstructionSelection $tree
    Assert ($inspector.IsVisible -and -not $card.IsVisible -and $geometry.Content.Children.Count -eq 3 -and
        $edges.Points.Count -eq 72 -and $outline.Points.Count -eq 0) 'Clearing the selection did not restore the accepted scene and its usual edges.'

    $code.Text = $saved + "`r`n-- несохранённый комментарий"
    $pending = $code.Text
    $pane = $editor.FindName('ConstructionPane')
    $paneWidth = $pane.ActualWidth
    Test-FitAcceptedBodies $fit $viewport $geometry
    $wide = $viewport.ActualWidth
    Move-PaneSplitter $editor 'ConstructionSplitter' 1000 0
    Assert ($viewport.ActualWidth -lt $wide - 20) 'The fit test did not reach a narrow viewport.'
    Test-FitAcceptedBodies $fit $viewport $geometry
    Move-PaneSplitter $editor 'ConstructionSplitter' ($paneWidth - $pane.ActualWidth) 0
    Test-FitAcceptedBodies $fit $viewport $geometry
    # Fit is also available in orthographic mode. Force zoom and pan away
    # from the visible bodies before invoking the same toolbar command.
    Switch-GuideProjection $viewport
    try {
        $viewport.Camera.Width = 10
        $viewport.Camera.Position = [Windows.Media.Media3D.Point3D]::Add($viewport.Camera.Position,
            [Windows.Media.Media3D.Vector3D]::new(5000, 0, 0))
        Test-FitAcceptedBodies $fit $viewport $geometry
        Assert $viewport.Orthographic 'Fit unexpectedly changed the projection.'
        Move-PaneSplitter $editor 'ConstructionSplitter' 1000 0
        Test-FitAcceptedBodies $fit $viewport $geometry
        Move-PaneSplitter $editor 'ConstructionSplitter' ($paneWidth - $pane.ActualWidth) 0
    } finally {
        if ($viewport.Orthographic) { Switch-GuideProjection $viewport }
    }
    Assert ($null -eq $tree.SelectedItem -and $code.Text -ceq $pending -and
        [IO.File]::ReadAllText($lua) -ceq $saved -and (Get-FileHash -LiteralPath $json).Hash -eq $jsonHash) 'Fit changed selection, source text or template files.'

    $target = [Windows.Media.Media3D.Point3D]::new(2500, 0, 50)
    # Fit was checked above. Zoom toward the second body's interior so its
    # center pixel does not overlap the deliberately pickable basis halo.
    $offset = [Windows.Media.Media3D.Vector3D]::new(150, -250, 200)
    $viewport.Camera.Position = [Windows.Media.Media3D.Point3D]::Add($target, $offset)
    $viewport.Camera.LookDirection = [Windows.Media.Media3D.Vector3D]::Multiply($offset, -1)
    $viewport.Camera.UpDirection = [Windows.Media.Media3D.Vector3D]::new(0, 0, 1)
    $editor.UpdateLayout()
    $pickPoint = [HelixToolkit.Wpf.Viewport3DHelper]::Point3DtoPoint2D($viewport.Viewport, $target)
    $pick = $scene.GetType().GetMethod('SelectAt', [Reflection.BindingFlags]'Instance, NonPublic')
    [void]$pick.Invoke($scene, @($pickPoint))
    $editor.UpdateLayout()
    $selectedX = @($draftEdges.Points | ForEach-Object X | Sort-Object -Unique)
    Assert ($tree.SelectedItem.Node.Name -ceq 'block_2' -and $card.IsVisible -and $inspector.IsVisible -and
        $geometry.Content.Children.Count -eq 2 -and $draftEdges.Points.Count -eq 24 -and
        $draftEdges.Color -eq $editColor -and $outline.Points.Count -eq 0 -and
        ($selectedX -join '|') -ceq '2450|2550') 'Scene selection did not open the second body for editing directly.'
    # Ctrl-click the currently edited saved body: the hit is on DraftGeometry, not AcceptedGeometry.
    $additive = $scene.GetType().GetProperty('AdditiveSelection', [Reflection.BindingFlags]'Instance, NonPublic').GetSetMethod($true)
    $pickPoint = [HelixToolkit.Wpf.Viewport3DHelper]::Point3DtoPoint2D($viewport.Viewport, $target)
    [void]$additive.Invoke($scene, @($true))
    try { [void]$pick.Invoke($scene, @($pickPoint)) }
    finally { [void]$additive.Invoke($scene, @($false)) }
    Assert ($null -eq $tree.SelectedItem -and -not $card.IsVisible -and $geometry.Content.Children.Count -eq 3) 'Ctrl-click on the selected body preview did not toggle it off.'
    $editor.UpdateLayout()
    $pickPoint = [HelixToolkit.Wpf.Viewport3DHelper]::Point3DtoPoint2D($viewport.Viewport, $target)
    [void]$pick.Invoke($scene, @($pickPoint))

    $field = Get-ModelingField $editor $card 0
    $field.Text = '120'
    Invoke-ConfirmationDialog $editor { Clear-ConstructionSelection $tree } 'Несохранённое построение' 'CancelButton' 'Отбросить'
    Assert ($tree.SelectedItem.Node.Name -ceq 'block_2' -and $card.IsVisible -and
        $field.Text -ceq '120' -and $code.Text -ceq $pending) 'Declining to change selection lost the edit draft.'
    Invoke-ModelingKey $field Escape
    Assert ($tree.SelectedItem.Node.Name -ceq 'block_2' -and $code.Text -ceq $pending -and -not $card.IsVisible -and
        (@($geometry.Content.Children | Where-Object { $_.Bounds.X + $_.Bounds.SizeX / 2 -eq 2500 }).Bounds.SizeX -eq 100) -and $outline.Color -eq $editColor) 'Cancel did not restore the selected body and preserve Lua.'
    $editor.UpdateLayout()
    $pickPoint = [HelixToolkit.Wpf.Viewport3DHelper]::Point3DtoPoint2D($viewport.Viewport, $target)
    [void]$pick.Invoke($scene, @($pickPoint))
    $width = Get-ModelingField $editor $card 0
    Set-ModelingInput $width '160'
    Finish-ModelingInput $width
    $edited = $pending.Replace('local block_2 = CreateBlock(100,', 'local block_2 = CreateBlock(160,')
    Assert ($code.Text -ceq $edited -and [IO.File]::ReadAllText($lua) -ceq $edited -and
        $draft.Content.Bounds.SizeX -eq 160 -and $card.IsVisible) 'Leaving a body field should save its value and keep the card open.'
    Close-ModelingCard $editor $card
    Assert ((@($geometry.Content.Children | Where-Object { $_.Bounds.X + $_.Bounds.SizeX / 2 -eq 2500 }).Bounds.SizeX -eq 160)) 'Closing the card lost the saved width.'

    $code.Text = $edited.Replace('local block_2 = CreateBlock(160,', 'local block_2 = CreateBlock(175,')
    Save-Source $luaView
    Reset-SceneCamera $viewport
}

function Test-FitAcceptedBodies($fit, $viewport, $geometry) {
    $camera = $viewport.Camera
    $before = $camera.LookDirection
    Click-ModelingButton $fit
    $after = $camera.LookDirection
    $dot = [Windows.Media.Media3D.Vector3D]::DotProduct($before, $after) / ($before.Length * $after.Length)
    $bounds = $geometry.Content.Bounds
    $center = [Windows.Media.Media3D.Point3D]::new(
        $bounds.X + $bounds.SizeX / 2, $bounds.Y + $bounds.SizeY / 2, $bounds.Z + $bounds.SizeZ / 2)
    $target = [Windows.Media.Media3D.Point3D]::Add($camera.Position, $after)
    Assert ($fit.IsEnabled -and $dot -gt 0.999999 -and ($target - $center).Length -lt 0.001) 'Fit changed direction or did not use only model bounds.'
    foreach ($x in $bounds.X, ($bounds.X + $bounds.SizeX)) {
        foreach ($y in $bounds.Y, ($bounds.Y + $bounds.SizeY)) {
            foreach ($z in $bounds.Z, ($bounds.Z + $bounds.SizeZ)) {
                $corner = [Windows.Media.Media3D.Point3D]::new($x, $y, $z)
                $point = [HelixToolkit.Wpf.Viewport3DHelper]::Point3DtoPoint2D($viewport.Viewport, $corner)
                $depth = [Windows.Media.Media3D.Vector3D]::DotProduct(($corner - $camera.Position), $after) / $after.Length
                Assert ($point.X -ge 0 -and $point.X -le $viewport.Viewport.ActualWidth -and
                    $point.Y -ge 0 -and $point.Y -le $viewport.Viewport.ActualHeight -and
                    $depth -gt $camera.NearPlaneDistance -and $depth -lt $camera.FarPlaneDistance) "Fit clipped the model corner $corner."
            }
        }
    }
}
