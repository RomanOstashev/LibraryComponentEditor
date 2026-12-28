function Test-TangentEdges($editor, [string]$json, [string]$lua) {
    $old = [IO.File]::ReadAllText($lua)
    $hash = (Get-FileHash $json).Hash
    $folder = [IO.Path]::GetDirectoryName($lua)
    $source = @'
local body=CreateRightCircularCylinder(30,100) -- preserve
local g=ModelGeometry()
g:AddSolid(body)
Style.SetDetailedGeometry(g)
'@
    function Assert-TangentNode([string]$caption) {
        $bodyRow = $tree.Items | Where-Object { $_.Node.Name -ceq 'body' }
        $flagRows = @($bodyRow.Inputs | Where-Object Icon -eq 'ShowTangentEdges')
        Assert ($flagRows.Count -eq 1 -and $flagRows[0].Caption -ceq $caption -and
            $flagRows[0].Inputs.Count -eq 0) 'Tangent flag must be one descriptive leaf in the construction tree.'
    }
    try {
        [IO.File]::WriteAllText($lua,$source)
        Open-TestStyleTemplate $editor $folder
        $tree = $editor.FindName('Constructions')
        $scene = $editor.FindName('Scene')
        $button = $editor.FindName('ModelingTools').FindName('TangentEdgesButton')
        $geometry = $scene.FindName('AcceptedGeometry')
        $edges = $scene.FindName('AcceptedEdges')
        $selectedEdges = $scene.FindName('SelectedEdges')
        $bounds = $geometry.Content.Bounds
        $edgeCount = $edges.Points.Count
        Assert ($edgeCount -gt 0 -and $button.Visibility -eq 'Collapsed') 'Tangent action is available without selection or cylinder rims are missing.'
        Select-ModelingNode $editor $tree 'body'
        Assert ($button.IsEnabled -and $button.ToolTip -ceq 'Скрыть касательные рёбра') 'Default tangent action state is wrong.'
        Assert-ActionIcon $button 'TangentEdgesActionIcon' 22
        Click-ModelingButton $button
        $hidden = [IO.File]::ReadAllText($lua)
        Assert ($hidden -ceq $source.Replace('CreateRightCircularCylinder(30,100)', 'CreateRightCircularCylinder(30,100):ShowTangentEdges(false)')) 'Hidden flag did not save exactly one boolean call.'
        Assert-TangentNode 'Скрывать касательные рёбра'
        Assert ($geometry.Content.Bounds -eq $bounds) 'Hidden flag changed cylinder geometry.'
        # The command selects its action row; the scene moves the highlighted
        # cylinder's regular rims into SelectedEdges, not AcceptedEdges.
        Assert ($edges.Points.Count -eq 0 -and $selectedEdges.Points.Count -eq $edgeCount) 'Hidden flag removed or added highlighted cylinder rims.'
        Assert ($button.ToolTip -ceq 'Показать касательные рёбра') 'Hidden flag did not update the command state.'
        Click-ModelingButton $button
        $shown = [IO.File]::ReadAllText($lua)
        Assert ($shown -ceq $hidden.Replace('ShowTangentEdges(false)', 'ShowTangentEdges(true)')) 'Repeated toggle duplicated the terminal action.'
        Assert-TangentNode 'Показывать касательные рёбра'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $hidden) 'Undo did not restore hidden flag.'
        Assert-TangentNode 'Скрывать касательные рёбра'
        Click-ModelingButton $editor.FindName('RedoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $shown) 'Redo did not restore visible flag.'
        Assert-TangentNode 'Показывать касательные рёбра'
        Open-TestStyleTemplate $editor $folder
        Select-ModelingNode $editor $tree 'body'
        Assert ($button.ToolTip -ceq 'Скрыть касательные рёбра' -and (Get-FileHash $json).Hash -eq $hash) 'Reopened flag or parameters changed.'
        Assert-TangentNode 'Показывать касательные рёбра'
        Clear-ConstructionSelection $tree
        Assert ($edges.Points.Count -eq $edgeCount -and $selectedEdges.Points.Count -eq 0 -and $geometry.Content.Bounds -eq $bounds) 'Reopened cylinder lost its normal unselected rims or changed geometry.'
    } finally {
        [IO.File]::WriteAllText($lua,$old)
        Open-TestStyleTemplate $editor $folder
    }
}
