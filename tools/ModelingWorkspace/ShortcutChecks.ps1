function Test-LceShortcutContracts($editor, [string]$json, [string]$lua) {
    $palette = $editor.FindName('ModelingTools')
    $tree = $editor.FindName('Constructions')
    $scene = $editor.FindName('Scene')
    $view = $scene.FindName('Viewport')
    $card = $editor.FindName('ModelingDraft')
    $sources = $editor.FindName('SourcesPane')
    $before = [IO.File]::ReadAllText($lua)
    $hash = (Get-FileHash -LiteralPath $json).Hash

    $expectedPalette = [ordered]@{
        CreateBlockButton = 'Ctrl+Shift+B'; CreateCylinderButton = 'Ctrl+Shift+C'
        CreateSphereButton = 'Ctrl+Shift+S'; CreateConeButton = 'Ctrl+Shift+N'
        CreatePyramidButton = 'Ctrl+Shift+P'; CreatePrismButton = 'Ctrl+Shift+R'
        PlacePortButton = 'Ctrl+Shift+T'; CreatePlacementButton = 'Ctrl+Shift+M'
        ShiftButton = 'Shift+M'; RotateButton = 'Shift+R'; CloneButton = 'Shift+C'
        ScaleButton = 'Shift+S'; TransformButton = 'Shift+T'; TangentEdgesButton = 'Shift+E'
        ReversePortAxisButton = 'Shift+I'
        SubtractButton = 'Alt+S'; UniteButton = 'Alt+U'; IntersectButton = 'Alt+I'
    }
    foreach ($name in $expectedPalette.Keys) {
        $button = $palette.FindName($name)
        Assert ($button.ToolTip.EndsWith("($($expectedPalette[$name]))")) "Missing shortcut tooltip for $name."
    }
    $expectedTop = [ordered]@{
        UndoModelingButton = 'Ctrl+Z'; RedoModelingButton = 'Ctrl+Shift+Z'
        NewStyleButton = 'Ctrl+N'; OpenStyleButton = 'Ctrl+O'
        ExportRstButton = 'Ctrl+E'; BodyBoundsButton = 'Ctrl+Shift+D'
    }
    foreach ($name in $expectedTop.Keys) {
        Assert ($editor.FindName($name).ToolTip.EndsWith("($($expectedTop[$name]))")) "Missing top toolbar shortcut for $name."
    }
    Assert (-not $view.IsMoveEnabled -and -not ($view.CommandBindings | Where-Object { $_.Command -eq [Windows.Input.ApplicationCommands]::Copy })) 'Retired Helix keyboard movement/copy is still enabled.'

    # Wrong context or unavailable action must not create even a draft.
    Invoke-LceShortcut $editor $tree S Alt
    Invoke-LceShortcut $editor $tree C Shift
    Invoke-LceShortcut $editor $tree I Shift
    Invoke-LceShortcut $editor $tree B "Control, Shift" $true $true
    Assert (-not $card.IsVisible -and [IO.File]::ReadAllText($lua) -ceq $before) 'Unavailable/repeating actions created or saved a construction.'

    $sources.SelectedIndex = 1
    $editor.UpdateLayout()
    $code = $sources.FindName('LuaSource').FindName('Code')
    [void]$code.TextArea.Focus()
    Invoke-LceShortcut $editor $code.TextArea S Shift $false
    Invoke-LceShortcut $editor $code.TextArea B "Control, Shift" $false
    Invoke-LceShortcut $editor $code.TextArea Z Control $false
    Invoke-LceShortcut $editor $code.TextArea Y Control $false
    Invoke-LceShortcut $editor $code.TextArea Insert Control
    Invoke-LceShortcut $editor $code.TextArea Delete Shift
    Invoke-LceShortcut $editor $code.TextArea Insert Shift
    Invoke-LceShortcut $editor $code.TextArea Enter Shift
    Assert (-not $card.IsVisible -and $code.Text -ceq $before -and (Get-FileHash -LiteralPath $json).Hash -eq $hash) 'Shortcut policy changed the source editor or model.'
    [void]$tree.Focus()

    # New template runs the existing owned dialog and can be canceled.
    Invoke-ModalEditorAction $editor { Invoke-LceShortcut $editor $tree N Control } 'LibraryComponentEditor.NewStyleTemplateWindow' {
        param($dialog)
        Assert ($dialog.FindName('CreateButton') -ne $null) 'Ctrl+N did not open the existing template dialog.'
        $dialog.Close()
    }
    Assert ([IO.File]::ReadAllText($lua) -ceq $before) 'Canceling Ctrl+N changed the template.'

    # The validation report permits window commands outside its read-only text;
    # neither a focused report textbox nor the validation surface can launch modeling.
    $sources.SelectedItem = $sources.FindName('ValidationTab')
    $editor.UpdateLayout()
    $validation = $sources.FindName('Validation')
    Invoke-LceShortcut $editor $validation.FindName('ResultText') N Control $false
    Invoke-LceShortcut $editor $validation B 'Control, Shift' $false
    Invoke-ModalEditorAction $editor { Invoke-LceShortcut $editor $validation N Control } 'LibraryComponentEditor.NewStyleTemplateWindow' {
        param($dialog)
        Assert ($dialog.FindName('CreateButton') -ne $null) 'Ctrl+N did not open the template dialog from validation.'
        $dialog.Close()
    }
    Assert ([IO.File]::ReadAllText($lua) -ceq $before) 'Canceling Ctrl+N from validation changed Lua.'
    $sources.SelectedIndex = 1
    $editor.UpdateLayout()
    [void]$tree.Focus()

    # Test the original scene clipboard command and the old disabled gestures on the actual viewport.
    $previousClipboard = [Windows.Clipboard]::GetDataObject()
    try {
        [Windows.Clipboard]::SetText('lce-hotkey-clipboard')
        Invoke-LceShortcut $editor $view C Control
        Invoke-LceShortcut $editor $view Insert Control
        Assert ([Windows.Clipboard]::GetText() -ceq 'lce-hotkey-clipboard') 'Retired 3D image copy shortcuts still write the clipboard.'
        Invoke-LceShortcut $editor $view Insert "Control, Shift"
        Assert ([Windows.Clipboard]::ContainsImage()) 'Ctrl+Shift+Insert did not copy the viewport image.'
    } finally {
        if ($null -ne $previousClipboard) { [Windows.Clipboard]::SetDataObject($previousClipboard, $true) }
        else { [Windows.Clipboard]::Clear() }
    }
}
