function Clear-ConstructionSelection($tree) {
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    [void]$tree.GetType().GetMethod('ClearSelection', $flags).Invoke($tree, $null)
}

function Select-ConstructionRow($tree, $row, [Windows.Input.ModifierKeys]$modifiers) {
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    [void]$tree.GetType().GetMethod('ChooseRows', $flags).Invoke($tree, @($row.PSObject.BaseObject, $modifiers))
}

function Select-AllConstructions($editor, $source) {
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    return $editor.GetType().GetMethod('TrySelectAllConstructions', $flags).Invoke($editor, @($source))
}

function Toggle-ConstructionVisibility($editor, $row) {
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    [void]$editor.GetType().GetMethod('ToggleVisibility', $flags).Invoke($editor, @($row.PSObject.BaseObject))
}

function Find-ConstructionEye($container) {
    Find-ModelingVisual $container { param($element) $element -is [Windows.Controls.Button] -and $element.Name -eq 'VisibilityButton' }
}

function Click-ModelingButton($button) {
    $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
}

function Confirm-ModelingDraftAtEmptyPixel($editor, $scene) {
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $view = $scene.FindName('Viewport')
    $camera = $view.Camera
    $oldPosition = $camera.Position
    $oldDirection = $camera.LookDirection
    $oldUp = $camera.UpDirection
    try {
        $camera.Position = [Windows.Media.Media3D.Point3D]::new(500, 0, 1200)
        $camera.LookDirection = [Windows.Media.Media3D.Vector3D]::new(0, 0, -1200)
        $camera.UpDirection = [Windows.Media.Media3D.Vector3D]::new(0, 1, 0)
        $editor.UpdateLayout()
        $screen = [Windows.Point]::new($view.Viewport.ActualWidth / 2, $view.Viewport.ActualHeight / 2)
        Assert ($scene.GetType().GetMethod('SelectAt', $flags).Invoke($scene, @($screen))) 'Empty scene click was not consumed by the draft.'
    } finally {
        $camera.Position = $oldPosition
        $camera.LookDirection = $oldDirection
        $camera.UpDirection = $oldUp
    }
}

function Assert-ModelingActionColumns($editor, $palette, $buttons) {
    $editor.UpdateLayout()
    $zero = [Windows.Point]::new(0, 0)
    $origins = @($buttons | ForEach-Object { $_.TranslatePoint($zero, $palette).X })
    $primitiveOrigins = @($palette.FindName('Tools').Children | ForEach-Object { $_.TranslatePoint($zero, $palette).X })
    $spacing = $primitiveOrigins[1] - $primitiveOrigins[0]
    for ($i = 0; $i -lt $origins.Count; $i++) {
        Assert ([Math]::Abs($origins[$i] - ($primitiveOrigins[0] + $i * $spacing)) -le 1) 'Primitive and action buttons use different column spacing.'
        if ($i -gt 0) {
            Assert ([Math]::Abs(($origins[$i] - $origins[$i - 1]) - $spacing) -le 1) 'Action buttons are not evenly spaced.'
        }
    }
}

function Invoke-ModelingKey($control, [Windows.Input.Key]$key, [bool]$handled = $true) {
    $inputSource = [Windows.PresentationSource]::FromVisual($control)
    Assert ($null -ne $inputSource) "The field for $key is no longer in the visible table."
    $event = [Windows.Input.KeyEventArgs]::new([Windows.Input.Keyboard]::PrimaryDevice,
        $inputSource, [Environment]::TickCount, $key)
    $event.RoutedEvent = [Windows.Input.Keyboard]::PreviewKeyDownEvent
    $control.RaiseEvent($event)
    Assert ($event.Handled -eq $handled) "Unexpected handling for $key."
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

function Get-ModelingField($editor, $card, [int]$index, [string]$name = 'ValueInput') {
    $editor.UpdateLayout()
    $table = $card.FindName('Fields')
    # Existing field checks use STDL argument order, regardless of which body tab shows the field.
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $draft = $card.GetType().GetProperty('Draft', $flags).GetValue($card)
    if ($draft.GetType().GetProperty('IsPrimitive', $flags).GetValue($draft)) {
        $originIndex = $draft.GetType().GetProperty('OriginIndex', $flags).GetValue($draft)
        if ($index -ge $originIndex) {
            Assert (-not $draft.GetType().GetProperty('SupportsNamedPlacement', $flags).GetValue($draft)) 'Named placement must not expose numeric origin fields.'
            if (-not $card.GetType().GetProperty('IsPlacementSelected', $flags).GetValue($card)) {
                [void]$card.GetType().GetMethod('ShowPlacement', $flags).Invoke($card, $null)
                $editor.UpdateLayout()
            }
            $index -= $originIndex
        } elseif ($card.SelectedIndex -ne 0) {
            $card.SelectedIndex = 0
            $editor.UpdateLayout()
        }
    }
    $numericRows = @($table.Items | Where-Object { -not $_.IsBaseSelector -and -not $_.IsPlacementSelector })
    $item = $numericRows[$index]
    $column = $table.Columns[1]
    $table.ScrollIntoView($item, $column)
    $editor.UpdateLayout()
    $field = $column.GetCellContent($item)
    $input = $field.ContentTemplate.FindName($name, $field)
    Assert ($null -ne $input) "Missing editor $name at row $index on $($card.SelectedItem.Header)."
    return $input
}

# The placement selector shares the ordinary two-column parameter table.
function Get-ModelingPlacementChoice($editor, $card) {
    $editor.UpdateLayout()
    $table = $card.FindName('Fields')
    $rows = @($table.Items | Where-Object IsPlacementSelector)
    Assert ($rows.Count -eq 1) 'The current parameter table must contain exactly one placement selector.'
    $row = $rows[0]
    $column = $table.Columns[1]
    $table.ScrollIntoView($row, $column)
    $editor.UpdateLayout()
    $content = $column.GetCellContent($row)
    $combo = $content.ContentTemplate.FindName('PlacementReferenceChoice', $content)
    Assert ($null -ne $combo -and $combo.Visibility -eq [Windows.Visibility]::Visible) 'Shared basis dropdown not visible in entry table.'
    return $combo
}

function Select-ModelingPlacement($editor, $card, [string]$name) {
    $combo = Get-ModelingPlacementChoice $editor $card
    $choice = $combo.Items | Where-Object Name -ceq $name
    Assert ($null -ne $choice) "Shared basis '$name' missing from list."
    $combo.SelectedItem = $choice
    $editor.UpdateLayout()
}

function New-ModelingBasis($editor, $card, [double]$x, [double]$y, [double]$z) {
    Click-ModelingButton $editor.FindName('ModelingTools').FindName('CreatePlacementButton')
    Invoke-ModelingKey (Get-ModelingField $editor $card 0) Escape
    (Get-ModelingField $editor $card 0).Text = [string]$x
    (Get-ModelingField $editor $card 1).Text = [string]$y
    (Get-ModelingField $editor $card 2).Text = [string]$z
    Invoke-ModelingKey (Get-ModelingField $editor $card 2) Enter
    $result = $editor.FindName('Constructions').SelectedItem.Node.Name
    Close-ModelingCard $editor $card
    return $result
}

function Find-ModelingVisual($root, [scriptblock]$matches) {
    $pending = [Collections.Generic.Queue[Windows.DependencyObject]]::new()
    $pending.Enqueue($root)
    while ($pending.Count -gt 0) {
        $visual = $pending.Dequeue()
        if (& $matches $visual) {
            return $visual
        }
        for ($i = 0; $i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($visual); $i++) {
            $pending.Enqueue([Windows.Media.VisualTreeHelper]::GetChild($visual, $i))
        }
    }
}

function Submit-ModelingBody($editor, $card) {
    Invoke-ModelingKey (Get-ModelingField $editor $card 0) Enter
}

function Close-ModelingCard($editor, $card) {
    Invoke-ModelingKey (Get-ModelingField $editor $card 0) Escape
    if ($card.IsVisible) {
        Invoke-ModelingKey (Get-ModelingField $editor $card 0) Escape
    }
}

function Select-ModelingNode($editor, $root, [string]$name) {
    $editor.UpdateLayout()
    $direct = $root.Items | Where-Object { $_.Node.Name -ceq $name }
    if ($direct) {
        $item = $root.ItemContainerGenerator.ContainerFromItem($direct)
        Assert ($null -ne $item) "No tree container for $name."
        $item.IsSelected = $true
        return
    }

    $rows = [Collections.Generic.Queue[object]]::new()
    foreach ($row in $root.Items) { $rows.Enqueue($row) }
    $match = $null
    while ($rows.Count -gt 0) {
        $row = $rows.Dequeue()
        if ($row.Node.Name -ceq $name) {
            $match = $row
            break
        }
        foreach ($child in $row.Inputs) { $rows.Enqueue($child) }
    }
    Assert ($null -ne $match) "No row for $name."
    $tree = $editor.FindName('Constructions')
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $tree.GetType().GetMethod('RestoreSelection', $flags).Invoke($tree, @($match.Node.Id, $false))
    $editor.GetType().GetMethod('ActivateConstructionSelection', $flags).Invoke($editor, $null)
}
