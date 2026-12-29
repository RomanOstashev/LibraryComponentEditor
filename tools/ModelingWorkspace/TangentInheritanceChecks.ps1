# The editor owns the accepted preview. Inspect its actual seam groups as well
# as the rendered lines, so disappearing metadata cannot pass a hidden test.
function Get-RenderedTangentState($scene) {
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $bodies = @($scene.GetType().GetField('_acceptedBodyPreviews', $flags).GetValue($scene).Values)
    Assert ($bodies.Count -eq 1) 'Expected one published result in tangent inheritance fixture.'
    $preview = $bodies[0]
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
        Assert ($button.IsEnabled -and $button.ToolTip -ceq 'Показать касательные рёбра (Shift+E)' -and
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
        Assert ($button.IsEnabled -and $button.ToolTip -ceq 'Скрыть касательные рёбра (Shift+E)') 'A mixed result must offer to hide all remaining visible tangent seams.'
        Click-ModelingButton $button
        Clear-ConstructionSelection $tree
        $hiddenState = Get-RenderedTangentState $scene
        Assert ($hiddenState.Visible.Count -eq 0 -and $hiddenState.Hidden.Count -eq ($state.Visible.Count + $state.Hidden.Count) -and
            $edges.Points.Count -eq $state.Sharp -and $geometry.Content.Bounds -eq $bounds) 'Explicit false did not hide all seams while preserving sharp edges and bounds.'
        Select-ModelingNode $editor $tree 'mixed'
        Assert ($button.ToolTip -ceq 'Показать касательные рёбра (Shift+E)') 'Completely hidden mixed result has the wrong command label.'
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
