# Loaded by Test-EditorWindow.ps1 against the installed plugin and its WPF window.
function Test-ModelingWorkspace($editor, [string]$json, [string]$lua) {
    $palette = $editor.FindName('ModelingTools')
    $card = $editor.FindName('ModelingDraft')
    $scene = $editor.FindName('Scene')
    $visual = $scene.FindName('DraftGeometry')
    $button = $palette.FindName('PreviewButton')
    $inspector = $editor.FindName('InspectorTabs')
    $sources = $editor.FindName('SourcesPane')
    $luaBuffer = $sources.FindName('LuaSource').FindName('Code')
    $initialText = $luaBuffer.Text
    $initialJson = (Get-FileHash -LiteralPath $json).Hash
    $initialLua = (Get-FileHash -LiteralPath $lua).Hash
    $constructions = $editor.FindName('Constructions').FindName('TemplateRoot')
    Assert ($palette.IsVisible -and $button.IsVisible -and -not $card.IsVisible -and -not $visual.Content) 'Invalid modeling state on opening a template.'
    Assert-ActionIcon $button 'PreviewActionIcon' 22
    foreach ($name in 'Tools', 'Actions') {
        $items = $palette.FindName($name)
        $panel = $items.ItemsPanel.LoadContent()
        Assert ($panel -is [Windows.Controls.Primitives.UniformGrid] -and $panel.Columns -eq 5) "$name does not use a five-column palette."
    }

    $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    $editor.UpdateLayout()
    Assert ($card.IsVisible -and -not $inspector.IsVisible -and $visual.Content.Bounds.SizeX -eq 800 -and
        $visual.Content.Bounds.X -eq -400 -and $visual.Content.Bounds.Z -eq 0) 'The initial preview does not match the draft.'
    $paletteRight = $palette.TranslatePoint([Windows.Point]::new($palette.ActualWidth, 0), $editor).X
    $cardLeft = $card.TranslatePoint([Windows.Point]::new(0, 0), $editor).X
    Assert ($paletteRight -lt $cardLeft) 'The modeling palette overlaps the draft card.'

    $fields = $card.FindName('Fields')
    $first = $fields.ItemContainerGenerator.ContainerFromIndex(0)
    $textBox = $first.ContentTemplate.FindName('ValueInput', $first)
    Assert ($textBox -is [Windows.Controls.TextBox]) 'Missing draft dimension input.'
    $textBox.Text = '1000'
    Assert ($visual.Content.Bounds.SizeX -eq 1000 -and $visual.Content.Bounds.X -eq -500) 'The mesh did not follow the draft width.'
    foreach ($invalid in '0', '-1', 'ошибка', '1e500') {
        $textBox.Text = $invalid
        Assert (-not $visual.Content -and $card.FindName('DraftError').IsVisible) "Invalid input displayed a stale preview: $invalid."
    }
    $textBox.Text = '450'
    Assert ($visual.Content.Bounds.SizeX -eq 450 -and -not $card.FindName('DraftError').IsVisible) 'The draft did not recover from invalid input.'

    Test-SceneCamera $scene.FindName('Viewport')
    $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    Assert (-not $card.IsVisible -and $inspector.IsVisible -and -not $visual.Content) 'The preview remained in the scene after closing the card.'
    Assert ($luaBuffer.Text -ceq $initialText -and $constructions.Items.Count -eq 0 -and
        (Get-FileHash -LiteralPath $json).Hash -eq $initialJson -and
        (Get-FileHash -LiteralPath $lua).Hash -eq $initialLua) 'Editing the draft changed the template.'
}
