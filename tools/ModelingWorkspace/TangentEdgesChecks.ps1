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
        Assert ($button.IsEnabled -and $button.ToolTip -ceq 'Скрыть касательные рёбра (Shift+E)') 'Default tangent action state is wrong.'
        Assert-ActionIcon $button 'TangentEdgesActionIcon' 22
        Invoke-LceShortcut $editor $editor.FindName('Constructions') E Shift
        $hidden = [IO.File]::ReadAllText($lua)
        Assert ($hidden -ceq $source.Replace('CreateRightCircularCylinder(30,100)', 'CreateRightCircularCylinder(30,100):ShowTangentEdges(false)')) 'Hidden flag did not save exactly one boolean call.'
        Assert-TangentNode 'Скрывать касательные рёбра'
        Assert ($geometry.Content.Bounds -eq $bounds) 'Hidden flag changed cylinder geometry.'
        # The command selects its action row; the scene moves the highlighted
        # cylinder's regular rims into SelectedEdges, not AcceptedEdges.
        Assert ($edges.Points.Count -eq 0 -and $selectedEdges.Points.Count -eq $edgeCount) 'Hidden flag removed or added highlighted cylinder rims.'
        Assert ($button.ToolTip -ceq 'Показать касательные рёбра (Shift+E)') 'Hidden flag did not update the command state.'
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
        Assert ($button.ToolTip -ceq 'Скрыть касательные рёбра (Shift+E)' -and (Get-FileHash $json).Hash -eq $hash) 'Reopened flag or parameters changed.'
        Assert-TangentNode 'Показывать касательные рёбра'
        Clear-ConstructionSelection $tree
        Assert ($edges.Points.Count -eq $edgeCount -and $selectedEdges.Points.Count -eq 0 -and $geometry.Content.Bounds -eq $bounds) 'Reopened cylinder lost its normal unselected rims or changed geometry.'
        Test-StandaloneTangentActions $editor $json $lua $folder
        Test-TangentBooleanPreview $editor $json $lua $folder
        Test-TangentInheritance $editor $json $lua $folder
    } finally {
        [IO.File]::WriteAllText($lua,$old)
        Open-TestStyleTemplate $editor $folder
    }
}

function Test-TangentBooleanPreview($editor, [string]$json, [string]$lua, [string]$folder) {
    $source = @'
local cylinder_1 = CreateRightCircularCylinder(100, 100)
local sphere_1 = CreateSphere(100)
local unite_1 = Unite(cylinder_1, sphere_1)
local detailedGeometry = ModelGeometry()
detailedGeometry:AddSolid(unite_1)
Style.SetDetailedGeometry(detailedGeometry)
'@
    [IO.File]::WriteAllText($lua, $source)
    Open-TestStyleTemplate $editor $folder
    $tree = $editor.FindName('Constructions')
    $scene = $editor.FindName('Scene')
    $geometry = $scene.FindName('AcceptedGeometry')
    $edges = $scene.FindName('AcceptedEdges')
    $selected = $scene.FindName('SelectedEdges')
    $button = $editor.FindName('ModelingTools').FindName('TangentEdgesButton')
    $bounds = $geometry.Content.Bounds
    $count = $edges.Points.Count
    $top = @($edges.Points | Where-Object { [Math]::Abs($_.Z - 100) -lt 1e-6 }).Count
    $join = @($edges.Points | Where-Object { [Math]::Abs($_.Z) -lt 1e-6 }).Count
    $hash = (Get-FileHash $json).Hash
    Assert ($top -gt 0 -and $join -gt 0 -and $count -eq ($top + $join)) 'Cylinder-sphere union lacks the real tangent join or displays tessellation diagonals.'
    Select-ModelingNode $editor $tree 'unite_1'
    Assert ($selected.Points.Count -eq $count) 'Selecting the union lost its tangent join.'
    Click-ModelingButton $button
    Assert ([IO.File]::ReadAllText($lua).Contains('ShowTangentEdges(false)') -and $geometry.Content.Bounds -eq $bounds) 'Hiding the tangent join did not save the flag or changed the volume bounds.'
    Clear-ConstructionSelection $tree
    Assert ($edges.Points.Count -eq $top -and @($edges.Points | Where-Object { [Math]::Abs($_.Z - 100) -ge 1e-6 }).Count -eq 0) 'False flag did not hide only the tangent join.'
    Click-ModelingButton $editor.FindName('UndoModelingButton')
    Clear-ConstructionSelection $tree
    Assert ([IO.File]::ReadAllText($lua) -ceq $source -and $edges.Points.Count -eq $count) 'Undo did not restore tangent join and exact Lua.'
    Click-ModelingButton $editor.FindName('RedoModelingButton')
    Clear-ConstructionSelection $tree
    Assert ($edges.Points.Count -eq $top -and (Get-FileHash $json).Hash -eq $hash) 'Redo did not hide the join without changing parameters.'
    Open-TestStyleTemplate $editor $folder
    Assert ($edges.Points.Count -eq $top) 'Reopen ignored the hidden flag in a Boolean result.'

    # Reuse the Boolean as an operand. Its source-surface labels survive another
    # native remesh and an affine transform; hidden fragments stay hidden
    # until the new body explicitly overrides their visibility.
    $chain = @'
local cylinder_1 = CreateRightCircularCylinder(100, 100)
local sphere_1 = CreateSphere(100)
local unite_1 = Unite(cylinder_1, sphere_1)
local hidden = unite_1:ShowTangentEdges(false):Shift(20, 0, 30)
local block = CreateBlock(100, 100, 100):Shift(500, 0, 0)
local final = Unite(hidden, block)
local detailedGeometry = ModelGeometry()
detailedGeometry:AddSolid(final)
Style.SetDetailedGeometry(detailedGeometry)
'@
    [IO.File]::WriteAllText($lua, $chain)
    Open-TestStyleTemplate $editor $folder
    $joinCount = @($edges.Points | Where-Object { [Math]::Abs($_.Z - 30) -lt 1e-6 -and $_.X -lt 150 }).Count
    Assert ($joinCount -eq 0) 'A hidden tangent join was restored by another Boolean or transformation.'
    Select-ModelingNode $editor $tree 'final'
    Assert ($button.IsEnabled -and $button.ToolTip -ceq 'Показать касательные рёбра (Shift+E)') 'An inherited hidden seam exposes the wrong command.'
    Click-ModelingButton $button
    Clear-ConstructionSelection $tree
    Assert (@($edges.Points | Where-Object { [Math]::Abs($_.Z - 30) -lt 1e-6 -and $_.X -lt 150 }).Count -gt 0 -and
        [IO.File]::ReadAllText($lua).Contains('ShowTangentEdges(true)')) 'Explicit true did not restore the inherited seam.'


    # Different source faces can also become one coplanar plane. Their meeting
    # line is not a displayed edge just because their provenance differs.
    $boxes = @'
local a = CreateBlock(100, 100, 100)
local b = CreateBlock(100, 100, 100):Shift(100, 0, 0)
local result = Unite(a, b)
local detailedGeometry = ModelGeometry()
detailedGeometry:AddSolid(result)
Style.SetDetailedGeometry(detailedGeometry)
'@
    [IO.File]::WriteAllText($lua, $boxes)
    Open-TestStyleTemplate $editor $folder
    $count = $edges.Points.Count
    Assert ($count -gt 0) 'Coplanar joined blocks lost sharp exterior edges.'
    for ($i = 0; $i -lt $count; $i += 2) {
        Assert ([Math]::Abs($edges.Points[$i].X - 50) -ge 1e-6 -or
            [Math]::Abs($edges.Points[$i + 1].X - 50) -ge 1e-6) 'The viewer invented a seam in a coplanar face.'
    }
    [IO.File]::WriteAllText($lua, $boxes.Replace('detailedGeometry:AddSolid(result)',"local hidden = result:ShowTangentEdges(false)`ndetailedGeometry:AddSolid(hidden)"))
    Open-TestStyleTemplate $editor $folder
    Assert ($edges.Points.Count -eq $count) 'Tangent flag changed the sharp edges of joined planar bodies.'
}


# Existing standalone/alias flags are terminal actions, not a request to
# derive another inline transform. The ordinary toolbar and Delete must work.
function Test-StandaloneTangentActions($editor, [string]$json, [string]$lua, [string]$folder) {
    $base = "local a = CreateRightCircularCylinder(30, 50)`n"
    $publication = "local g = ModelGeometry()`ng:AddSolid(a)`nStyle.SetDetailedGeometry(g)"
    $source = $base + "a:ShowTangentEdges(false)`n" + $publication
    [IO.File]::WriteAllText($lua, $source)
    Open-TestStyleTemplate $editor $folder
    $tree = $editor.FindName('Constructions')
    $button = $editor.FindName('ModelingTools').FindName('TangentEdgesButton')
    $hash = (Get-FileHash $json).Hash
    Select-ModelingNode $editor $tree 'a:ShowTangentEdges:statement:1'
    Invoke-ModelingKey $tree Delete
    Assert ([IO.File]::ReadAllText($lua) -ceq ($base + $publication)) 'Delete of standalone flag lost the original AddSolid binding.'
    Click-ModelingButton $editor.FindName('UndoModelingButton')
    Assert ([IO.File]::ReadAllText($lua) -ceq $source) 'Undo of standalone flag did not restore original Lua.'
    foreach ($alias in @($false, $true)) {
        $binding = if ($alias) { 'shown' } else { 'a' }
        $declaration = if ($alias) { 'local shown = a:ShowTangentEdges(false)' } else { 'a:ShowTangentEdges(false)' }
        $nodeName = if ($alias) { 'shown' } else { 'a:ShowTangentEdges:statement:1' }
        $source = $base + $declaration + "`nlocal b = CreateSphere(30)`nlocal result = Unite($binding,b)`n" +
            $publication.Replace('AddSolid(a)', 'AddSolid(result)')
        [IO.File]::WriteAllText($lua, $source)
        Open-TestStyleTemplate $editor $folder
        Select-ModelingNode $editor $tree $nodeName
        Assert ($button.IsEnabled -and $button.ToolTip -ceq 'Показать касательные рёбра (Shift+E)') 'An existing consumed flag is not editable.'
        Click-ModelingButton $button
        Assert ([IO.File]::ReadAllText($lua) -ceq $source.Replace('ShowTangentEdges(false)', 'ShowTangentEdges(true)') -and
            (Get-FileHash $json).Hash -eq $hash) 'Toggling consumed flag rewrote neighboring source or parameters.'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $source) 'Undo of consumed flag failed.'
    }
}
