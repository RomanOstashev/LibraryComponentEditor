function Get-Editors {
    [Windows.PresentationSource]::CurrentSources | ForEach-Object { $_.RootVisual } |
        Where-Object { $_ -and $_.GetType().FullName -eq 'LibraryComponentEditor.EditorWindow' }
}
function Assert($condition, [string]$message) {
    if (-not $condition) { throw $message }
}

# Use the same entry point for all successful template opens and reopens.
# Tests of rejected opens still call it directly to inspect the out argument.
function Invoke-TestStyleTemplateOpen($editor, [string]$folder) {
    $method = $editor.GetType().GetMethod('TryOpenTemplate', [Reflection.BindingFlags]'Instance, NonPublic')
    $arguments = [object[]]@($folder, '')
    $opened = $method.Invoke($editor, $arguments)
    if (-not $opened) { Write-Warning "The template did not open: $($arguments[1])" }
    return $opened
}

function Assert-EntryIdentityFields($dialog) {
    $identity = $dialog.FindName('IdentityFields')
    Assert ($identity -and $identity.GetType().FullName -eq 'LibraryComponentEditor.EntryIdentityFields') 'The dialog does not use the shared identity editor.'
    $name = $identity.FindName('NameInput')
    $display = $identity.FindName('DisplayNameInput')
    $dialog.UpdateLayout()
    $zero = [Windows.Point]::new(0, 0)
    Assert ($name -and $display -and $identity.NameEditor -eq $name -and
        [Windows.Input.FocusManager]::GetFocusedElement($dialog) -eq $name -and
        [Math]::Abs($name.TranslatePoint($zero, $dialog).X - $display.TranslatePoint($zero, $dialog).X) -lt 1 -and
        [Windows.Automation.AutomationProperties]::GetName($name) -ceq 'Имя' -and
        [Windows.Automation.AutomationProperties]::GetName($display) -ceq 'Наименование') 'Shared identity field focus, alignment or accessible names changed.'
}

function Invoke-LceShortcut($editor, $source, [string]$key, [string]$modifiers, [bool]$handled = $true, [bool]$repeat = $false) {
    $method = $editor.GetType().GetMethod('TryHandleShortcut', [Reflection.BindingFlags]'Instance, NonPublic')
    $gesture = [Windows.Input.Key]$key
    $modifierKeys = [Windows.Input.ModifierKeys]::None
    foreach ($modifier in ($modifiers -split '[, ]+')) {
        if ($modifier) { $modifierKeys = $modifierKeys -bor [Windows.Input.ModifierKeys]$modifier }
    }
    $modifierKeys = [Windows.Input.ModifierKeys]$modifierKeys
    $result = $method.Invoke($editor, @($source, $gesture, $modifierKeys, $repeat))
    Assert ($result -eq $handled) "Unexpected shortcut handling: $modifiers+$key."
    $editor.UpdateLayout()
}

function Assert-ActionIcon($button, [string]$key, [double]$size = 24) {
    $image = $button.Content
    Assert ($image.Source -is [Windows.Media.DrawingImage] -and
        [object]::ReferenceEquals($image.Source, $image.TryFindResource($key)) -and
        $image.Width -eq $size -and $image.Height -eq $size) "Missing or incorrectly sized icon: $key."
}

function Test-TransparentCorner($bitmap) {
    $converted = [Windows.Media.Imaging.FormatConvertedBitmap]::new(
        $bitmap, [Windows.Media.PixelFormats]::Bgra32, $null, 0)
    $pixel = [byte[]]::new(4)
    $converted.CopyPixels([Windows.Int32Rect]::new(0, 0, 1, 1), $pixel, 4, 0)
    return $pixel[3] -eq 0
}

function Assert-LceLogo($window) {
    $logo = $window.Icon
    Assert ($logo -and $logo.ToString() -like '*/LceLogo.png' -and
        $logo.PixelWidth -eq 24 -and $logo.PixelHeight -eq 24) "Missing LCE logo on $($window.Title)."
    Assert (Test-TransparentCorner $logo) "Opaque logo background on $($window.Title)."
}

function Invoke-EditorDialog($editor, $button, [string]$type, [scriptblock]$check) {
    Invoke-ModalEditorAction $editor { $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent)) } $type $check
}

function Invoke-ModalEditorAction($editor, [scriptblock]$action, [string]$type, [scriptblock]$check) {
    $result = @{ Error = $null }
    # The dispatcher runs this callback inside ShowDialog's nested message loop.
    $inspect = [Action]{
        $dialog = [Windows.PresentationSource]::CurrentSources | ForEach-Object { $_.RootVisual } |
            Where-Object { $_ -and $_.GetType().FullName -eq $type }
        try {
            Assert ($dialog -and $dialog.Owner -eq $editor) "The $type dialog must belong to the editor."
            & $check $dialog
        } catch {
            $result.Error = $_
        } finally {
            if ($dialog -and $dialog.IsVisible) { $dialog.Close() }
        }
    }
    $pending = $editor.Dispatcher.BeginInvoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, $inspect)
    & $action
    if ($result.Error) { throw $result.Error }
    Assert ($pending.Status -eq 'Completed') "The editor did not open $type."
}

function Invoke-ConfirmationDialog(
    $editor, [scriptblock]$action, [string]$title, [string]$buttonName,
    [string]$label, [string]$message, [string]$alternateLabel, [switch]$cancelWithEnter, [switch]$confirmOnEnter
) {
    Invoke-ModalEditorAction $editor $action 'LibraryComponentEditor.ConfirmationWindow' {
        param($dialog)
        Assert-LceLogo $dialog
        $cancel = $dialog.FindName('CancelButton')
        $accept = $dialog.FindName('ConfirmButton')
        $alternate = $dialog.FindName('AlternateButton')
        $prompt = $dialog.FindName('MessageText').Text
        $keyboardConfirmation = [bool]$confirmOnEnter
        Assert ($dialog.Title -ceq $title -and $dialog.Background.Color -eq $editor.Background.Color -and
            $cancel.Content -ceq 'Отмена' -and $cancel.IsDefault -eq (-not $keyboardConfirmation) -and $cancel.IsCancel -and
            $accept.IsDefault -eq $keyboardConfirmation -and $accept.Content -ceq $label) "Incorrect LCE confirmation for $title."
        Assert ($prompt -and (-not $message -or $prompt -ceq $message)) "Incorrect prompt for $title."
        Assert ($alternate.IsVisible -eq [bool]$alternateLabel) "The alternate action has the wrong visibility for $title."
        if ($alternateLabel) {
            Assert ($alternate.Content -ceq $alternateLabel) "Incorrect alternate action for $title."
        }

        if ($keyboardConfirmation) {
            # Exercise the modal keyboard route, including an explicit keyboard choice of Cancel.
            $target = if ($cancelWithEnter) { $cancel } else { $accept }
            [void]$target.Focus()
            $key = if ($buttonName -eq 'ConfirmButton' -or $cancelWithEnter) { [Windows.Input.Key]::Enter } else { [Windows.Input.Key]::Escape }
            $source = [Windows.PresentationSource]::FromVisual($target)
            $event = [Windows.Input.KeyEventArgs]::new([Windows.Input.Keyboard]::PrimaryDevice,
                $source, [Environment]::TickCount, $key)
            $event.RoutedEvent = [Windows.Input.Keyboard]::PreviewKeyDownEvent
            $target.RaiseEvent($event)
            Assert $event.Handled "The confirmation dialog did not handle $key."
        } else {
            # OnClick executes the IsCancel command as well as the button's Click handler.
            $button = $dialog.FindName($buttonName)
            $click = $button.GetType().GetMethod('OnClick', [Reflection.BindingFlags]'Instance, NonPublic')
            [void]$click.Invoke($button, $null)
        }
        Assert ($dialog.DialogResult -eq ($buttonName -ne 'CancelButton')) "Unexpected confirmation result for $title."
    }
}
