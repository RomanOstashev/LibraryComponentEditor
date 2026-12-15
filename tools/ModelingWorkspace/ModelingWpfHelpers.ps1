function Click-ModelingButton($button) {
    $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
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

function Get-ModelingField($editor, $card, [int]$index, [string]$name = 'ValueInput') {
    $editor.UpdateLayout()
    $table = $card.FindName('Fields')
    $item = $table.Items[$index]
    $column = $table.Columns[1]
    $table.ScrollIntoView($item, $column)
    $editor.UpdateLayout()
    $field = $column.GetCellContent($item)
    return $field.ContentTemplate.FindName($name, $field)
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

function Select-ModelingNode($editor, $root, [string]$name) {
    $editor.UpdateLayout()
    $row = $root.Items | Where-Object { $_.Node.Name -ceq $name }
    Assert ($null -ne $row) "No row for $name."
    $item = $root.ItemContainerGenerator.ContainerFromItem($row)
    Assert ($null -ne $item) "No tree container for $name."
    $item.IsSelected = $true
}
