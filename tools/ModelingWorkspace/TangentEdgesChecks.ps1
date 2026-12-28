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
    Assert ($button.IsEnabled -and $button.ToolTip -ceq 'Показать касательные рёбра') 'An inherited hidden seam exposes the wrong command.'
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


# The editor owns the accepted preview. Inspect its actual seam groups as well
# as the rendered lines, so disappearing metadata cannot pass a hidden test.
function Get-RenderedTangentState($scene) {
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $bodies = @($scene.GetType().GetField('_bodyIds', $flags).GetValue($scene).Values)
    Assert ($bodies.Count -eq 1) 'Expected one published result in tangent inheritance fixture.'
    $preview = $bodies[0].Item2
    $visible = @()
    $hidden = @()
    $seams = $preview.GetType().GetProperty('TangentSeams', $flags).GetValue($preview)
    foreach ($seam in $seams) {
        $points = $seam.GetType().GetProperty('Points', $flags).GetValue($seam)
        if ($seam.GetType().GetProperty('Visible', $flags).GetValue($seam)) {
            $visible += @($points)
        } else {
            $hidden += @($points)
        }
    }
    $sharp = $preview.GetType().GetProperty('SharpEdges', $flags).GetValue($preview).Count
    return [PSCustomObject]@{ Visible = $visible; Hidden = $hidden; Sharp = $sharp }
}

function Test-TangentInheritance($editor, [string]$json, [string]$lua, [string]$folder) {
    $oldJson = [IO.File]::ReadAllText($json)
    $parameters = $oldJson | ConvertFrom-Json
    $parameters | Add-Member NoteProperty styleParameters @(@{ name = 'dm'; text = 'Размеры'; params = @(
        @{ name = 'length'; text = 'Длина'; type = 'Length'; default = 150; min = 100; max = 500 }
    ) }) -Force
    $source = @'
local dm_length = Style.GetParameterValues()["dm"]["length"]
local cylinder_1 = CreateRightCircularCylinder(100, dm_length)
local sphere_1 = CreateSphere(100):Shift(0, 0, dm_length)
local unite_1 = Unite(cylinder_1, sphere_1)
local showtangentedges_1 = unite_1:ShowTangentEdges(false)
local block_1 = CreateBlock(100, 100, 100):Shift(100, 0, 0)
local unite_2 = Unite(block_1, showtangentedges_1)
local detailedGeometry = ModelGeometry()
detailedGeometry:AddSolid(unite_2)
Style.SetDetailedGeometry(detailedGeometry)
'@
    try {
        [IO.File]::WriteAllText($json, ($parameters | ConvertTo-Json -Depth 8))
        [IO.File]::WriteAllText($lua, $source)
        Open-TestStyleTemplate $editor $folder
        $expectedJson = [IO.File]::ReadAllText($json)
        $tree = $editor.FindName('Constructions')
        $scene = $editor.FindName('Scene')
        $geometry = $scene.FindName('AcceptedGeometry')
        $edges = $scene.FindName('AcceptedEdges')
        $selected = $scene.FindName('SelectedEdges')
        $button = $editor.FindName('ModelingTools').FindName('TangentEdgesButton')
        $bounds = $geometry.Content.Bounds
        $state = Get-RenderedTangentState $scene
        Assert ($state.Hidden.Count -gt 0 -and $state.Visible.Count -eq 0 -and $edges.Points.Count -eq $state.Sharp) 'The parameterized cylinder/sphere/box scenario restored the hidden tangent join.'
        Select-ModelingNode $editor $tree 'unite_2'
        Assert ($button.IsEnabled -and $button.ToolTip -ceq 'Показать касательные рёбра' -and
            $selected.Points.Count -eq $state.Sharp) 'Inherited hidden seam is incorrectly shown/labelled for selected result.'
        Click-ModelingButton $button
        Clear-ConstructionSelection $tree
        Assert ($edges.Points.Count -eq ($state.Sharp + $state.Hidden.Count) -and $geometry.Content.Bounds -eq $bounds -and
            [IO.File]::ReadAllText($lua).Contains('ShowTangentEdges(true)')) 'Explicit true failed to restore the inherited seam without changing shape.'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Clear-ConstructionSelection $tree
        Assert ([IO.File]::ReadAllText($lua) -ceq $source -and $edges.Points.Count -eq $state.Sharp) 'Undo did not return to the exact inherited flags.'

        # Clip and move the hidden seam; preserve a visible seam from another
        # operand; then create a new seam with a third sphere. Each seam is an
        # independent state rather than a blanket Boolean flag.
        $extension = @'
local cutter = CreateBlock(100, 100, 100):Shift(100, 0, dm_length - 50)
local clipped = Subtract(unite_2, cutter)
local moved = clipped:Shift(0, 0, 30)
local cylinder_2 = CreateRightCircularCylinder(100, dm_length):Shift(500, 0, 0)
local sphere_2 = CreateSphere(100):Shift(500, 0, dm_length)
local unite_3 = Unite(cylinder_2, sphere_2)
local cylinder_3 = CreateRightCircularCylinder(100, dm_length):Shift(1000, 0, 0)
local combined = Unite({moved, unite_3, cylinder_3})
local sphere_3 = CreateSphere(100):Shift(1000, 0, dm_length)
local mixed = Unite(combined, sphere_3)
'@
        $mixed = $source.Replace('local detailedGeometry = ModelGeometry()', $extension + "`nlocal detailedGeometry = ModelGeometry()").Replace('detailedGeometry:AddSolid(unite_2)', 'detailedGeometry:AddSolid(mixed)')
        [IO.File]::WriteAllText($lua, $mixed)
        Open-TestStyleTemplate $editor $folder
        $state = Get-RenderedTangentState $scene
        $bounds = $geometry.Content.Bounds
        Assert ($state.Hidden.Count -gt 0 -and @($state.Hidden | Where-Object { $_.X -ge 200 -or [Math]::Abs($_.Z - 180) -gt 1e-6 }).Count -eq 0 -and
            @($state.Hidden | Where-Object { $_.X -gt 50.000001 -and [Math]::Abs($_.Y) -lt 49.999999 }).Count -eq 0 -and
            @($state.Visible | Where-Object { $_.X -gt 350 -and $_.X -lt 650 }).Count -gt 0 -and
            @($state.Visible | Where-Object { $_.X -gt 850 -and $_.X -lt 1150 }).Count -gt 0 -and
            @($state.Visible | Where-Object { $_.X -lt 200 }).Count -eq 0 -and
            $edges.Points.Count -eq ($state.Sharp + $state.Visible.Count)) 'Mixed result lost clipped hidden provenance, inherited visible seam, or newly created visible seam.'

        Select-ModelingNode $editor $tree 'mixed'
        Assert ($button.IsEnabled -and $button.ToolTip -ceq 'Скрыть касательные рёбра') 'A mixed result must offer to hide all remaining visible tangent seams.'
        Click-ModelingButton $button
        Clear-ConstructionSelection $tree
        $hiddenState = Get-RenderedTangentState $scene
        Assert ($hiddenState.Visible.Count -eq 0 -and $hiddenState.Hidden.Count -eq ($state.Visible.Count + $state.Hidden.Count) -and
            $edges.Points.Count -eq $state.Sharp -and $geometry.Content.Bounds -eq $bounds) 'Explicit false did not hide all seams while preserving sharp edges and bounds.'
        Select-ModelingNode $editor $tree 'mixed'
        Assert ($button.ToolTip -ceq 'Показать касательные рёбра') 'Completely hidden mixed result has the wrong command label.'
        Click-ModelingButton $button
        Clear-ConstructionSelection $tree
        $shownState = Get-RenderedTangentState $scene
        Assert ($shownState.Hidden.Count -eq 0 -and $shownState.Visible.Count -eq $hiddenState.Hidden.Count -and
            $edges.Points.Count -eq ($state.Sharp + $shownState.Visible.Count) -and $geometry.Content.Bounds -eq $bounds -and
            [IO.File]::ReadAllText($json) -ceq $expectedJson) 'Explicit true failed to reveal all inherited/new seams without changing geometry or parameters.'
    } finally {
        [IO.File]::WriteAllText($json, $oldJson)
    }
}
