function Test-TreeSelectionControls($editor, [string]$json, [string]$lua) {
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $folder = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $original = [IO.File]::ReadAllText($lua)
    $source = @'
local left = CreateBlock(100, 100, 100):Shift(100, 0, 0)
local right = CreateBlock(100, 100, 100):Shift(400, 0, 0)
local third = CreateBlock(100, 100, 100, Placement3D(Point3D(700,0,0), Vector3D(0,0,1), Vector3D(1,0,0)))
local geometry = ModelGeometry()
geometry:AddSolid(left)
geometry:AddSolid(right)
geometry:AddSolid(third)
Style.SetDetailedGeometry(geometry)
'@
    try {
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not load tree selection fixture.'
        $tree = $editor.FindName('Constructions')
        $scene = $editor.FindName('Scene')
        $card = $editor.FindName('ModelingDraft')
        $selectedEdges = $scene.FindName('SelectedEdges')
        $choose = $tree.GetType().GetMethod('ChooseRows', $flags)
        $selectedRows = $tree.GetType().GetProperty('SelectedRows', $flags)
        $left = $tree.Items | Where-Object { $_.Node.Name -ceq 'left' }
        $right = $tree.Items | Where-Object { $_.Node.Name -ceq 'right' }
        $third = $tree.Items | Where-Object { $_.Node.Name -ceq 'third' }
        $none = [Windows.Input.ModifierKeys]::None
        $ctrl = [Windows.Input.ModifierKeys]::Control
        $shift = [Windows.Input.ModifierKeys]::Shift
        $collapse = $editor.FindName('CollapseConstructionButton')
        $expand = $editor.FindName('ExpandConstructionButton')
        Click-ModelingButton $expand
        Assert ($left.IsExpanded -and $right.IsExpanded) 'Expand all did not expand both branches.'
        [void]$choose.Invoke($tree, @($left.PSObject.BaseObject, $none))
        Click-ModelingButton $collapse
        Assert (-not $left.IsExpanded -and $right.IsExpanded) 'Collapse selected changed unrelated branch.'
        Click-ModelingButton $expand
        Assert ($left.IsExpanded -and $right.IsExpanded) 'Expand selected did not reopen branch.'
        Clear-ConstructionSelection $tree
        Click-ModelingButton $collapse
        Assert (-not $left.IsExpanded -and -not $right.IsExpanded) 'Collapse all left a branch expanded.'

        [void]$choose.Invoke($tree, @($left.PSObject.BaseObject, $none))
        [void]$choose.Invoke($tree, @($right.PSObject.BaseObject, $ctrl))
        Assert ($selectedRows.GetValue($tree).Count -eq 2 -and $left.IsSelectedInSet -and $right.IsSelectedInSet -and
            -not $card.IsVisible -and $selectedEdges.Points.Count -eq 48) 'Ctrl-selection did not synchronize the two bodies and close the card.'
        [void]$choose.Invoke($tree, @($left.PSObject.BaseObject, $ctrl))
        Assert ($selectedRows.GetValue($tree).Count -eq 1 -and $right.IsSelectedInSet -and -not $left.IsSelectedInSet -and
            $card.IsVisible) 'Ctrl-selection did not toggle an existing selection.'
        [void]$choose.Invoke($tree, @($left.PSObject.BaseObject, $none))
        [void]$choose.Invoke($tree, @($third.PSObject.BaseObject, $shift))
        Assert ($selectedRows.GetValue($tree).Count -eq 3 -and -not $card.IsVisible -and
            $selectedEdges.Points.Count -eq 72) 'Shift-selection did not select the visible range.'

        # Exercise the editor's scene-pick entry point with the same additive flag as Ctrl+click.
        $model = $editor.GetType().GetField('_shownConstructionModel', $flags).GetValue($editor)
        $selectionRoot = $model.GetType().GetMethod('GetSceneSelectionRoot', $flags)
        $rightResult = @($model.ResultSolids | Where-Object { $selectionRoot.Invoke($model, @($_.PSObject.BaseObject)).Id -eq $right.Node.Id })[0]
        Assert ($null -ne $rightResult) 'The right branch has no visible result.'
        $sceneFlag = $scene.GetType().GetProperty('AdditiveSelection', $flags).GetSetMethod($true)
        $sceneFlag.Invoke($scene, @($true))
        try { [void]$editor.GetType().GetMethod('SelectSceneBody', $flags).Invoke($editor, @($rightResult.Id)) }
        finally { [void]$sceneFlag.Invoke($scene, @($false)) }
        Assert ($selectedRows.GetValue($tree).Count -eq 2 -and -not $right.IsSelectedInSet -and
            $selectedEdges.Points.Count -eq 48) 'Ctrl-pick in the scene did not toggle the associated tree row.'
        Clear-ConstructionSelection $tree
        $selectAll = $editor.GetType().GetMethod('TrySelectAllConstructions', $flags)
        Assert ($selectAll.Invoke($editor, @($tree))) 'Ctrl+A in tree was not handled.'
        Assert ($selectedRows.GetValue($tree).Count -gt 3 -and $left.IsSelectedInSet -and $right.IsSelectedInSet -and
            $third.IsSelectedInSet -and $selectedEdges.Points.Count -eq 72 -and -not $card.IsVisible) 'Tree select all missed collapsed descendants or geometry.'
        Clear-ConstructionSelection $tree
        Assert ($selectAll.Invoke($editor, @($scene))) 'Ctrl+A in scene was not handled.'
        Assert ($selectedRows.GetValue($tree).Count -eq 3 -and $selectedEdges.Points.Count -eq 72 -and
            -not $card.IsVisible) 'Scene select all did not select the three visible bodies.'
        Clear-ConstructionSelection $tree
        Assert ($selectedRows.GetValue($tree).Count -eq 0 -and -not $card.IsVisible -and
            $selectedEdges.Points.Count -eq 0 -and [IO.File]::ReadAllText($lua) -ceq $source) 'Clearing the selection changed the model or left highlighting.'
    } finally {
        [IO.File]::WriteAllText($lua, $original)
        [void]$open.Invoke($editor, $folder)
    }
}
