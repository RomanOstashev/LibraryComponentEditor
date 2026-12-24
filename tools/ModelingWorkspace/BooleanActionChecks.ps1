function Get-BooleanMeshVolume($model) {
    $mesh = $model.Geometry
    $origin = $mesh.Positions[0]
    [double]$sum = 0
    for ($i = 0; $i -lt $mesh.TriangleIndices.Count; $i += 3) {
        $a = $mesh.Positions[$mesh.TriangleIndices[$i]] - $origin
        $b = $mesh.Positions[$mesh.TriangleIndices[$i + 1]] - $origin
        $c = $mesh.Positions[$mesh.TriangleIndices[$i + 2]] - $origin
        $sum += [Windows.Media.Media3D.Vector3D]::DotProduct($a, [Windows.Media.Media3D.Vector3D]::CrossProduct($b, $c))
    }
    return $sum / 6
}

function Get-BooleanOperandChoice($editor, $card, [int]$index) {
    $editor.UpdateLayout()
    $table = $card.FindName('BooleanOperandsPanel')
    $item = $table.Items[$index]
    $column = $table.Columns[1]
    $table.ScrollIntoView($item, $column)
    $editor.UpdateLayout()
    $field = $column.GetCellContent($item)
    $choice = $field.ContentTemplate.FindName('BooleanOperandChoice', $field)
    Assert ($null -ne $choice) "Missing Boolean operand row $index."
    return $choice
}

function Choose-BooleanOperand($editor, $card, [int]$index, [string]$name) {
    $choice = Get-BooleanOperandChoice $editor $card $index
    $choice.SelectedItem = @($choice.Items | Where-Object Name -ceq $name)[0]
    return $choice
}

function Test-BooleanSubtraction($editor, [string]$json, [string]$lua) {
    $original = [IO.File]::ReadAllText($lua)
    $originalJson = [IO.File]::ReadAllText($json)
    $source = @'
local a = CreateBlock(100, 100, 100)
local b = CreateBlock(60, 100, 100, Placement3D(Point3D(45, 0, 0), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))
local note = 42 -- keep
local geometry = ModelGeometry()
geometry:AddSolid(a) -- keep publication comment
geometry:AddSolid(b)
Style.SetDetailedGeometry(geometry)
'@
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $folder = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $tree = $editor.FindName('Constructions')
    $palette = $editor.FindName('ModelingTools')
    $button = $palette.FindName('SubtractButton')
    $card = $editor.FindName('ModelingDraft')
    $scene = $editor.FindName('Scene')
    $phantom = $scene.FindName('DraftGeometry')
    $accepted = $scene.FindName('AcceptedGeometry')
    $undo = $editor.FindName('UndoModelingButton')
    $redo = $editor.FindName('RedoModelingButton')
    $apply = $card.FindName('ApplyButton')
    $cancel = $card.FindName('CancelButton')
    $none = [Windows.Input.ModifierKeys]::None
    $ctrl = [Windows.Input.ModifierKeys]::Control
    try {
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not open subtraction fixture.'
        Assert ($button.Visibility -eq 'Collapsed') 'Subtraction visible without two bodies.'
        $a = $tree.Items | Where-Object { $_.Node.Name -ceq 'a' }
        $b = $tree.Items | Where-Object { $_.Node.Name -ceq 'b' }
        # Pick opposite to declaration order. The role is assigned explicitly, never by enumeration.
        Select-ConstructionRow $tree $b $none
        Select-ConstructionRow $tree $a $ctrl
        Assert ($button.IsEnabled -and $button.IsVisible) 'Two valid operands did not enable subtraction.'
        Click-ModelingButton $button
        $roles = Get-BooleanOperandChoice $editor $card 0
        Assert ($card.FindName('BodyTab').Header -ceq 'Вычитание' -and
            $roles.DataContext.Label -ceq 'Исходное тело' -and
            (Get-BooleanOperandChoice $editor $card 1).DataContext.Label -ceq 'Режущее тело') 'Subtraction card labels changed.'
        Assert ($roles.SelectedIndex -eq -1 -and -not $apply.IsEnabled -and -not $apply.IsVisible -and -not $cancel.IsVisible -and
            $null -eq $phantom.Content) 'Subtraction guessed the source operand or showed obsolete buttons.'
        # An invalid confirmation must not accidentally clear the selection or persist incomplete roles.
        $view = $scene.FindName('Viewport')
        $screen = [Windows.Point]::new($view.Viewport.ActualWidth / 2, $view.Viewport.ActualHeight / 2)
        Assert ($scene.GetType().GetMethod('SelectAt', $flags).Invoke($scene, @($screen)) -and
            $card.IsVisible -and $roles.SelectedIndex -eq -1 -and [IO.File]::ReadAllText($lua) -ceq $source -and
            -not $undo.IsEnabled) 'A click confirmed invalid operands or cleared the pending subtraction.'
        $roles = Choose-BooleanOperand $editor $card 0 'a'
        Assert ($apply.IsEnabled -and (Get-BooleanOperandChoice $editor $card 1).SelectedItem.Name -ceq 'b' -and
            [Math]::Abs($phantom.Content.Bounds.SizeX - 65) -lt 1e-6 -and
            [Math]::Abs((Get-BooleanMeshVolume $phantom.Content) - 650000) -lt 0.01 -and
            [IO.File]::ReadAllText($lua) -ceq $source -and -not $undo.IsEnabled) 'Forward subtraction geometry or draft isolation is wrong.'
        $roles = Choose-BooleanOperand $editor $card 0 'b'
        Assert ((Get-BooleanOperandChoice $editor $card 1).SelectedItem.Name -ceq 'a' -and
            [Math]::Abs($phantom.Content.Bounds.SizeX - 25) -lt 1e-6 -and
            [Math]::Abs((Get-BooleanMeshVolume $phantom.Content) - 250000) -lt 0.01) 'Reversing operands did not reverse the subtraction.'
        Invoke-ModelingKey $roles Escape
        Assert ($accepted.Content.Children.Count -eq 2 -and $null -eq $phantom.Content -and
            [IO.File]::ReadAllText($lua) -ceq $source -and -not $undo.IsEnabled -and $button.IsEnabled) 'Cancel changed source, selection or publication.'

        # Select the same pair from 3D, again in reverse declaration order.
        Clear-ConstructionSelection $tree
        $selectScene = $editor.GetType().GetMethod('SelectSceneBody', $flags)
        $additive = $scene.GetType().GetProperty('AdditiveSelection', $flags).GetSetMethod($true)
        [void]$selectScene.Invoke($editor, @($b.Node.Id))
        [void]$additive.Invoke($scene, @($true))
        try { [void]$selectScene.Invoke($editor, @($a.Node.Id)) }
        finally { [void]$additive.Invoke($scene, @($false)) }
        Assert ($button.IsEnabled) 'Additive 3D selection did not enable the Boolean action.'
        Click-ModelingButton $button
        $roles = Choose-BooleanOperand $editor $card 0 'a'
        # Confirm at an empty pixel: the camera looks straight down far outside both bodies.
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
            Assert ($scene.GetType().GetMethod('SelectAt', $flags).Invoke($scene, @($screen))) 'Empty scene click was not consumed by the Boolean draft.'
        } finally {
            $camera.Position = $oldPosition
            $camera.LookDirection = $oldDirection
            $camera.UpDirection = $oldUp
        }
        $saved = [IO.File]::ReadAllText($lua)
        Assert ($saved.Contains('local subtract_1 = Subtract(a, b)') -and $saved.Contains('geometry:AddSolid(subtract_1)') -and
            -not $saved.Contains('AddSolid(a)') -and -not $saved.Contains('AddSolid(b)') -and $saved.Contains('-- keep publication comment') -and
            $accepted.Content.Children.Count -eq 1 -and [Math]::Abs($accepted.Content.Bounds.SizeX - 65) -lt 1e-6) 'Apply failed to publish just the Boolean result.'
        $row = $tree.Items | Where-Object { $_.Node.Name -ceq 'subtract_1' }
        Assert ($row.Caption -ceq 'Вычитание' -and ($row.Inputs.Caption -join '|') -ceq 'Параллелепипед · Исходное тело|Параллелепипед · Режущее тело' -and
            ($row.Inputs.Node.Name -join '|') -ceq 'a|b' -and
            -not ($tree.Items | Where-Object { $_.Node.Name -in @('a','b') })) 'Consumed operands are not nested with explicit roles.'
        Click-ModelingButton $undo
        Assert ([IO.File]::ReadAllText($lua) -ceq $source -and $accepted.Content.Children.Count -eq 2 -and
            @($tree.Items | Where-Object { $_.Node.Name -in @('a','b') }).Count -eq 2) 'Undo did not restore both inputs as roots.'
        Click-ModelingButton $redo
        Assert ([IO.File]::ReadAllText($lua) -ceq $saved -and $accepted.Content.Children.Count -eq 1 -and
            (($tree.Items | Where-Object { $_.Node.Name -ceq 'subtract_1' }).Inputs.Node.Name -join '|') -ceq 'a|b') 'Redo did not restore the nested result.'
        Assert ($open.Invoke($editor, $folder) -and $accepted.Content.Children.Count -eq 1 -and
            [Math]::Abs($accepted.Content.Bounds.SizeX - 65) -lt 1e-6) 'Reopen did not rebuild the mesh.'
        Select-ModelingNode $editor $tree 'subtract_1'
        $roles = Get-BooleanOperandChoice $editor $card 0
        Assert ($roles.SelectedItem.Name -ceq 'a' -and (Get-BooleanOperandChoice $editor $card 1).SelectedItem.Name -ceq 'b' -and
            [IO.File]::ReadAllText($lua) -ceq $saved -and $accepted.Content.Children.Count -eq 1 -and
            $null -eq $phantom.Content -and -not $undo.IsEnabled) 'Reselecting a saved subtraction did not open a clean table.'
        $roles = Choose-BooleanOperand $editor $card 1 'a'
        Assert ((Get-BooleanOperandChoice $editor $card 0).SelectedItem.Name -ceq 'b' -and [IO.File]::ReadAllText($lua) -ceq $saved) 'Changing the cutter did not swap roles in a draft.'
        Invoke-ModelingKey $roles Escape
        Assert ([IO.File]::ReadAllText($lua) -ceq $saved -and $accepted.Content.Children.Count -eq 1 -and -not $undo.IsEnabled) 'Esc changed a saved operation.'
        Clear-ConstructionSelection $tree
        Select-ModelingNode $editor $tree 'subtract_1'
        $roles = Choose-BooleanOperand $editor $card 0 'b'
        Invoke-ModelingKey $roles Enter
        $swapped = [IO.File]::ReadAllText($lua)
        Assert ($swapped.Contains('local subtract_1 = Subtract(b, a)') -and $accepted.Content.Children.Count -eq 1 -and
            [Math]::Abs($accepted.Content.Bounds.SizeX - 25) -lt 1e-6) 'Enter did not replace the saved subtraction.'
        Click-ModelingButton $undo
        Assert ([IO.File]::ReadAllText($lua) -ceq $saved) 'Undo did not restore saved operands.'
        Click-ModelingButton $redo
        Assert ([IO.File]::ReadAllText($lua) -ceq $swapped) 'Redo did not restore edited operands.'
        Click-ModelingButton $undo
        Select-ModelingNode $editor $tree 'subtract_1'
        Invoke-ModelingKey $tree Delete
        Assert ([IO.File]::ReadAllText($lua).Contains('geometry:AddSolid(a)') -and
            [IO.File]::ReadAllText($lua).Contains('geometry:AddSolid(b)') -and
            $accepted.Content.Children.Count -eq 2) 'Deleting subtraction did not release its operands.'

        # A saved nested operation can also choose another previously declared body.
        $nested = @'
local a = CreateBlock(100, 100, 100)
local b = CreateBlock(20, 20, 100)
local c = CreateBlock(10, 10, 100)
local cut = Subtract(a, b)
local later = CreateBlock(5, 5, 5)
local geometry = ModelGeometry()
local final = Unite(cut, later)
geometry:AddSolid(final)
geometry:AddSolid(c)
Style.SetDetailedGeometry(geometry)
'@
        [IO.File]::WriteAllText($lua, $nested)
        Assert ($open.Invoke($editor, $folder)) 'Could not open nested subtraction.'
        Select-ModelingNode $editor $tree 'cut'
        $choice = Get-BooleanOperandChoice $editor $card 1
        Assert (($choice.Items.Name -join '|') -ceq 'a|b|c' -and $choice.SelectedItem.Name -ceq 'b') 'Nested subtraction omitted a valid operand or offered a later/dependent body.'
        $choice = Choose-BooleanOperand $editor $card 1 'c'
        Assert ([IO.File]::ReadAllText($lua) -ceq $nested) 'Selecting another cutter committed without confirmation.'
        Invoke-ModelingKey $choice Enter
        $edited = [IO.File]::ReadAllText($lua)
        Assert ($edited.Contains('local cut = Subtract(a, c)') -and $edited.Contains('local final = Unite(cut, later)') -and
            $edited.Contains('geometry:AddSolid(b)') -and -not $edited.Contains('geometry:AddSolid(c)')) 'Nested edit lost dependent geometry or publication.'
        Click-ModelingButton $undo
        Assert ([IO.File]::ReadAllText($lua) -ceq $nested) 'Nested edit was not one undo step.'

        # The saved cutter is valid at the Boolean declaration even though its
        # physical body is moved later for independent publication. Reselecting
        # the cut must show the original roles and safely swap their order.
        $historical = @'
local a = CreateBlock(100, 100, 100)
local b = CreateBlock(60, 100, 100, Placement3D(Point3D(45, 0, 0), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))
local cut = Subtract(a, b)
local moved = b:Shift(100, 0, 0)
local geometry = ModelGeometry()
geometry:AddSolid(cut)
geometry:AddSolid(moved)
Style.SetDetailedGeometry(geometry)
'@
        [IO.File]::WriteAllText($lua, $historical)
        Assert ($open.Invoke($editor, $folder) -and $accepted.Content.Children.Count -eq 2) 'Could not open historical cutter fixture.'
        Select-ModelingNode $editor $tree 'cut'
        $choice = Get-BooleanOperandChoice $editor $card 0
        Assert (($choice.Items.Name -join '|') -ceq 'a|b' -and $choice.SelectedItem.Name -ceq 'a' -and
            (Get-BooleanOperandChoice $editor $card 1).SelectedItem.Name -ceq 'b' -and -not $undo.IsEnabled) 'Historical cutter lost its saved roles or offered a later binding.'
        $choice = Choose-BooleanOperand $editor $card 0 'b'
        Assert ($apply.IsEnabled -and [Math]::Abs((Get-BooleanMeshVolume $phantom.Content) - 250000) -lt 0.01 -and
            [IO.File]::ReadAllText($lua) -ceq $historical) 'Swapping the historical cutter did not preview its original shape.'
        Invoke-ModelingKey $choice Enter
        Assert ([IO.File]::ReadAllText($lua) -ceq $historical.Replace('Subtract(a, b)', 'Subtract(b, a)') -and
            $accepted.Content.Children.Count -eq 2) 'Swapping historical roles changed the later body or publication.'
        Click-ModelingButton $undo
        Assert ([IO.File]::ReadAllText($lua) -ceq $historical) 'Historical role edit was not one undo step.'

        # Cylindrical cutter and offset bound to parameters: geometry is rebuilt from the saved script
        # and parameters on reopen, not from the old phantom.
        $metadata = $originalJson | ConvertFrom-Json
        $metadata | Add-Member NoteProperty styleParameters @(@{ name = 'Dimensions'; text = 'Размеры'; params = @(
            @{ name = 'Radius'; text = 'Радиус'; type = 'Length'; default = 20 },
            @{ name = 'Offset'; text = 'Смещение'; type = 'Length'; default = 0 }
        ) }) -Force
        [IO.File]::WriteAllText($json, ($metadata | ConvertTo-Json -Depth 8))
        $cylinderSource = @'
local radius = Style.GetParameterValues()["Dimensions"]["Radius"]
local offset = Style.GetParameterValues()["Dimensions"]["Offset"]
local box = CreateBlock(100, 100, 100)
local cylinder = CreateRightCircularCylinder(radius, 120, Placement3D(Point3D(offset, 0, -10), Vector3D(0, 0, 1), Vector3D(1, 0, 0)))
local cut = Subtract(box, cylinder)
local geometry = ModelGeometry()
geometry:AddSolid(cut)
Style.SetDetailedGeometry(geometry)
'@
        [IO.File]::WriteAllText($lua, $cylinderSource)
        Assert ($open.Invoke($editor, $folder) -and $accepted.Content.Children.Count -eq 1) 'Parameterized cylindrical cut could not be opened.'
        $expected = 1000000 - 32 * 20 * 20 * [Math]::Sin(2 * [Math]::PI / 64) * 100
        Assert ([Math]::Abs((Get-BooleanMeshVolume $accepted.Content.Children[0]) - $expected) -lt 0.1) 'Cylinder did not make a through hole.'
        $metadata.styleParameters[0].params[0].default = 25
        $metadata.styleParameters[0].params[1].default = 100
        [IO.File]::WriteAllText($json, ($metadata | ConvertTo-Json -Depth 8))
        Assert ($open.Invoke($editor, $folder) -and [Math]::Abs((Get-BooleanMeshVolume $accepted.Content.Children[0]) - 1000000) -lt 0.1 -and
            [IO.File]::ReadAllText($lua) -ceq $cylinderSource) 'Changing radius and offset did not recompute the saved Boolean.'
    } finally {
        [IO.File]::WriteAllText($lua, $original)
        [IO.File]::WriteAllText($json, $originalJson)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore pre-Boolean test fixture.'
    }
}
