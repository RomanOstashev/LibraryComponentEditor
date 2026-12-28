function Test-PlacementBasisPrecision($editor, [string]$json, [string]$lua) {
    $original = [IO.File]::ReadAllText($lua)
    $source = @'
local basis = Placement3D(Point3D(0,0,0), Vector3D(0,0,1), Vector3D(1,0,0))
local body = CreateBlock(10,10,10,basis)
local result = ModelGeometry()
result:AddSolid(body)
Style.SetDetailedGeometry(result)
'@
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $folder = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $card = $editor.FindName('ModelingDraft')
    $tree = $editor.FindName('Constructions')
    $scene = $editor.FindName('Scene')
    $accepted = $scene.FindName('AcceptedGeometry')
    try {
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not open placement precision fixture.'
        Select-ModelingNode $editor $tree 'basis'
        Set-ModelingInput (Get-ModelingField $editor $card 0) '1000000000000000000'
        Confirm-ModelingDraftAtEmptyPixel $editor $scene
        Assert ([IO.File]::ReadAllText($lua) -ceq $source -and $accepted.Content.Children.Count -eq 1 -and
            $accepted.Content.Bounds.SizeX -eq 10 -and $card.IsVisible -and $card.FindName('DraftError').IsVisible) 'Moving a basis collapsed and saved a valid dependent body.'

        $invalid = $source.Replace('Point3D(0,0,0)', 'Point3D(1e18,0,0)')
        [IO.File]::WriteAllText($lua, $invalid)
        Assert ($open.Invoke($editor, $folder)) 'Could not open collapsed body fixture.'
        Assert ($accepted.Content.Children.Count -eq 0 -and $scene.FindName('LocalBasisZ').Points.Count -eq 2) 'Collapsed placed body appeared in the scene despite a valid visible basis.'
        $valid = $invalid.Replace('CreateBlock(10,10,10,basis)', 'CreateBlock(512,10,10,basis)')
        [IO.File]::WriteAllText($lua, $valid)
        Assert ($open.Invoke($editor, $folder)) 'Could not open representable body fixture.'
        Assert ($accepted.Content.Children.Count -eq 1 -and $accepted.Content.Bounds.SizeX -eq 512) 'Representable large-origin body was hidden.'

        $unbound = $invalid.Replace('CreateBlock(10,10,10,basis)', 'CreateBlock(10,10,10)')
        [IO.File]::WriteAllText($lua, $unbound)
        Assert ($open.Invoke($editor, $folder)) 'Could not open unbound body fixture.'
        Select-ModelingNode $editor $tree 'body'
        Select-ModelingPlacement $editor $card 'basis'
        Confirm-ModelingDraftAtEmptyPixel $editor $scene
        Assert ([IO.File]::ReadAllText($lua) -ceq $unbound -and $card.IsVisible -and
            $card.FindName('DraftError').IsVisible) 'Binding a body to a collapsing basis was accepted.'
    } finally {
        [IO.File]::WriteAllText($lua, $original)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore template after placement precision checks.'
    }
}
