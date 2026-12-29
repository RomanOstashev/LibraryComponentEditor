function Test-NamedTransform($editor, [string]$json, [string]$lua) {
    $original = [IO.File]::ReadAllText($lua)
    $source = @'
local frame = Placement3D(Point3D(100,200,30), Vector3D(0,0,1), Vector3D(0,1,0))
local alternate = Placement3D(Point3D(0,0,0), Vector3D(0,0,1), Vector3D(1,0,0))
local body = CreateSphere(2, Point3D(10,20,3)):Shift(20,0,0):Rotate(Axis3D(Point3D(0,0,0), Vector3D(0,0,1)), math.rad(90))
local geometry = ModelGeometry()
geometry:AddSolid(body)
Style.SetDetailedGeometry(geometry)
'@
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $open = $editor.GetType().GetMethod('TryOpenTemplate', $flags)
    $folder = [object[]]@([IO.Path]::GetDirectoryName($json), '')
    $palette = $editor.FindName('ModelingTools')
    $card = $editor.FindName('ModelingDraft')
    $tree = $editor.FindName('Constructions')
    $scene = $editor.FindName('Scene')
    function Assert-NamedTransformCenter([double]$x, [double]$y, [double]$z) {
        $bounds = $scene.FindName('AcceptedGeometry').Content.Bounds
        Assert ([Math]::Abs($bounds.X + $bounds.SizeX / 2 - $x) -lt 0.00001 -and
            [Math]::Abs($bounds.Y + $bounds.SizeY / 2 - $y) -lt 0.00001 -and
            [Math]::Abs($bounds.Z + $bounds.SizeZ / 2 - $z) -lt 0.00001) 'Named transform geometry center or action order incorrect.'
    }
    try {
        [IO.File]::WriteAllText($lua, $source)
        Assert ($open.Invoke($editor, $folder)) 'Could not open transform fixture.'
        Select-ModelingNode $editor $tree 'frame'
        Assert (-not $palette.FindName('TransformButton').IsVisible) 'Solid transform shown for auxiliary basis.'
        Select-ModelingNode $editor $tree 'body'
        Invoke-LceShortcut $editor $editor.FindName('Constructions') T Shift
        $combo = Get-ModelingPlacementChoice $editor $card
        Assert ($combo.SelectedIndex -eq -1 -and $combo.Items.Count -eq 2) 'Named transform offered implicit global coordinates or preselected basis.'
        Assert (-not $card.FindName('ApplyButton').IsVisible -and -not $card.FindName('CancelButton').IsVisible) 'Named transform exposes Apply or Cancel buttons.'
        Confirm-ModelingDraftAtEmptyPixel $editor $scene
        Assert ($card.IsVisible -and [IO.File]::ReadAllText($lua) -ceq $source) 'Click with no frame discarded or saved the draft.'
        Select-ModelingPlacement $editor $card 'alternate'
        Invoke-ModelingKey $scene Escape
        Assert ([IO.File]::ReadAllText($lua) -ceq $source) 'Esc saved a canceled named transform.'
        Click-ModelingButton $palette.FindName('TransformButton')
        Select-ModelingPlacement $editor $card 'frame'
        Confirm-ModelingDraftAtEmptyPixel $editor $scene
        $transformed = [IO.File]::ReadAllText($lua)
        Assert ($transformed.Contains(':Transform(frame:GetMatrix())')) 'Transform not saved.'
        Clear-ConstructionSelection $tree
        Assert-NamedTransformCenter 70 180 33
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $source) 'Transform undo not atomic.'
        Click-ModelingButton $editor.FindName('RedoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $transformed) 'Transform redo lost source.'
        Clear-ConstructionSelection $tree
        Assert-NamedTransformCenter 70 180 33
        Select-ModelingNode $editor $tree 'frame'
        (Get-ModelingField $editor $card 0).Text = '150'
        Confirm-ModelingDraftAtEmptyPixel $editor $scene
        Clear-ConstructionSelection $tree
        Assert-NamedTransformCenter 120 180 33
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Clear-ConstructionSelection $tree
        Assert-NamedTransformCenter 70 180 33
        Assert ($open.Invoke($editor, $folder)) 'Could not reopen transformed fixture.'
        Clear-ConstructionSelection $tree
        Assert-NamedTransformCenter 70 180 33

        # A Boolean may be declared before its frame; the named transform must
        # stay a separate call at publication rather than move the Boolean.
        $late = @'
local a = CreateBlock(100,100,100)
local b = CreateSphere(60)
local result = Unite(a,b)
local late = Placement3D(Point3D(30,40,0), Vector3D(0,0,1), Vector3D(1,0,0))
local geometry = ModelGeometry()
geometry:AddSolid(result)
Style.SetDetailedGeometry(geometry)
'@
        [IO.File]::WriteAllText($lua, $late)
        Assert ($open.Invoke($editor, $folder)) 'Could not open later Boolean placement fixture.'
        Select-ModelingNode $editor $tree 'result'
        $transform = $palette.FindName('TransformButton')
        Assert $transform.IsEnabled 'Boolean transform is disabled for a later published frame.'
        Click-ModelingButton $transform
        Select-ModelingPlacement $editor $card 'late'
        Confirm-ModelingDraftAtEmptyPixel $editor $scene
        $newline = if ($late.Contains("`r`n")) { "`r`n" } else { "`n" }
        $expected = $late.Replace('geometry:AddSolid(result)', "local transform_1 = result:Transform(late:GetMatrix())${newline}geometry:AddSolid(transform_1)")
        Assert ([IO.File]::ReadAllText($lua) -ceq $expected) 'Later Boolean placement was not saved as a separate call.'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($lua) -ceq $late) 'Undo of later Boolean frame did not restore exact source.'
    } finally {
        [IO.File]::WriteAllText($lua, $original)
        Assert ($open.Invoke($editor, $folder)) 'Could not restore template after named transform.'
    }
}
