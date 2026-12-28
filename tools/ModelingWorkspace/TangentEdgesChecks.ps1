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
    try {
        [IO.File]::WriteAllText($lua,$source)
        Open-TestStyleTemplate $editor $folder
        $tree = $editor.FindName('Constructions')
        $scene = $editor.FindName('Scene')
        $button = $editor.FindName('ModelingTools').FindName('TangentEdgesButton')
        $geometry = $scene.FindName('AcceptedGeometry')
        $edges = $scene.FindName('AcceptedEdges')
        $bounds = $geometry.Content.Bounds
        $edgeCount = $edges.Points.Count
        Assert ($edgeCount -gt 0 -and $button.Visibility -eq 'Collapsed') 'Tangent action is available without selection or cylinder rims are missing.'
        Select-ModelingNode $editor $tree 'body'
        Assert ($button.IsEnabled -and $button.ToolTip -ceq 'Скрыть касательные рёбра') 'Default tangent action state is wrong.'
        Assert-ActionIcon $button 'TangentEdgesActionIcon' 22
        Click-ModelingButton $button
        $hidden = [IO.File]::ReadAllText($lua)
        Assert ($hidden -ceq $source.Replace('CreateRightCircularCylinder(30,100)', 'CreateRightCircularCylinder(30,100):ShowTangentEdges(false)') -and
            $geometry.Content.Bounds -eq $bounds -and $edges.Points.Count -eq $edgeCount -and $button.ToolTip -ceq 'Показать касательные рёбра') 'Hidden flag rewrote source, removed sharp rims or changed geometry.'
        Click-ModelingButton $button
        $shown = [IO.File]::ReadAllText($lua)
        Assert ($shown -ceq $hidden.Replace('ShowTangentEdges(false)', 'ShowTangentEdges(true)')) 'Repeated toggle duplicated the terminal action.'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $hidden) 'Undo did not restore hidden flag.'
        Click-ModelingButton $editor.FindName('RedoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $shown) 'Redo did not restore visible flag.'
        Open-TestStyleTemplate $editor $folder
        Select-ModelingNode $editor $tree 'body'
        Assert ($button.ToolTip -ceq 'Скрыть касательные рёбра' -and (Get-FileHash $json).Hash -eq $hash) 'Reopened flag or parameters changed.'
    } finally {
        [IO.File]::WriteAllText($lua,$old)
        Open-TestStyleTemplate $editor $folder
    }
}
