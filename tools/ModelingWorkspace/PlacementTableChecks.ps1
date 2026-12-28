function Test-PrimitivePlacementTable($editor, [string]$json, [string]$lua) {
    $oldLua = [IO.File]::ReadAllText($lua)
    $oldJson = [IO.File]::ReadAllText($json)
    $folder = [IO.Path]::GetDirectoryName($lua)
    $tree = $editor.FindName('Constructions')
    $card = $editor.FindName('ModelingDraft')
    $palette = $editor.FindName('ModelingTools')
    $scene = $editor.FindName('Scene')
    $draft = $scene.FindName('DraftGeometry')
    $fields = $card.FindName('Fields')
    $undo = $editor.FindName('UndoModelingButton')
    $redo = $editor.FindName('RedoModelingButton')
    $source = @'
local frame = Placement3D(Point3D(0,0,40), Vector3D(0,0,1), Vector3D(1,0,0))
local alternate = Placement3D(Point3D(0,0,80), Vector3D(0,0,1), Vector3D(1,0,0))
-- Preserve neighboring source
'@
    $cases = @(
        @{ Button = 'CreateBlockButton'; Operation = 'CreateBlock'; Name = 'block_1'; Count = 4 }
        @{ Button = 'CreateCylinderButton'; Operation = 'CreateRightCircularCylinder'; Name = 'cylinder_1'; Count = 4 }
        @{ Button = 'CreateCylinderButton'; Operation = 'CreateRightEllipticalCylinder'; Name = 'cylinder_1'; Count = 5; Ellipse = $true }
        @{ Button = 'CreateConeButton'; Operation = 'CreateRightCircularCone'; Name = 'cone_1'; Count = 3 }
        @{ Button = 'CreatePyramidButton'; Operation = 'CreateRectangularPyramid'; Name = 'pyramid_1'; Count = 4 }
        @{ Button = 'CreatePrismButton'; Operation = 'CreateRightPrism'; Name = 'prism_1'; Count = 8 }
    )
    function Assert-PlacementRow($case, [string]$selected) {
        Assert ($card.IsVisible -and $card.SelectedItem.Header -ceq 'Параметры тела' -and
            $card.Items.Count -eq 1 -and -not $card.FindName('PickPointButton').IsVisible -and
            $fields.Items.Count -eq $case.Count -and $fields.Items[$case.Count - 1].IsPlacementSelector) "Placement must be in the body table for $($case.Operation)."
        $choice = Get-ModelingPlacementChoice $editor $card
        Assert ($choice.Style -eq $choice.FindResource('EntryTableComboBox') -and
            $choice.Items.Count -eq 3 -and $choice.Items[0].Name -ceq 'Глобальные координаты' -and
            $choice.Items.Name -contains 'frame' -and $choice.Items.Name -contains 'alternate' -and
            $choice.SelectedItem.Name -ceq $selected) "Placement choice incorrect for $($case.Operation): expected $selected."
    }
    try {
        foreach ($case in $cases) {
            [IO.File]::WriteAllText($lua, $source)
            Open-TestStyleTemplate $editor $folder
            Click-ModelingButton $palette.FindName($case.Button)
            if ($case.Ellipse) { (Get-CylinderBaseChoice $editor $card 'placement table').SelectedIndex = 1 }
            Assert-PlacementRow $case 'Глобальные координаты'
            $globalZ = $draft.Content.Bounds.Z
            Select-ModelingPlacement $editor $card 'frame'
            Assert-PlacementRow $case 'frame'
            Assert ([Math]::Abs($draft.Content.Bounds.Z - $globalZ - 40) -lt 1e-6 -and
                [IO.File]::ReadAllText($lua) -ceq $source) "Named frame did not update only the draft for $($case.Operation)."
            Confirm-ModelingDraftAtEmptyPixel $editor $scene
            $created = [IO.File]::ReadAllText($lua)
            Assert ($created.Contains($case.Operation + '(') -and $created.Contains(', frame)') -and
                $created.Contains('AddSolid(' + $case.Name + ')') -and $created.Contains('-- Preserve neighboring source')) "Named primitive was not saved: $($case.Operation)."
            Open-TestStyleTemplate $editor $folder
            Select-ModelingNode $editor $tree $case.Name
            Assert-PlacementRow $case 'frame'
            Select-ModelingPlacement $editor $card 'alternate'
            Assert ([Math]::Abs($draft.Content.Bounds.Z - $globalZ - 80) -lt 1e-6) "Alternate frame was not previewed for $($case.Operation)."
            Confirm-ModelingDraftAtEmptyPixel $editor $scene
            $changed = [IO.File]::ReadAllText($lua)
            Assert ($changed -ceq $created.Replace(', frame)', ', alternate)')) "Changing placement rewrote other source for $($case.Operation)."
            Click-ModelingButton $undo
            Assert ([IO.File]::ReadAllText($lua) -ceq $created) "Placement undo failed: $($case.Operation)."
            Click-ModelingButton $redo
            Assert ([IO.File]::ReadAllText($lua) -ceq $changed) "Placement redo failed: $($case.Operation)."
            Clear-ConstructionSelection $tree
            Select-ModelingNode $editor $tree $case.Name
            Assert-PlacementRow $case 'alternate'
            Select-ModelingPlacement $editor $card 'Глобальные координаты'
            Assert ([Math]::Abs($draft.Content.Bounds.Z - $globalZ) -lt 1e-6) "Global frame did not restore default origin for $($case.Operation)."
            Confirm-ModelingDraftAtEmptyPixel $editor $scene
            Assert ([IO.File]::ReadAllText($lua).Contains('Placement3D(Point3D(0, 0, 0)') -and
                [IO.File]::ReadAllText($json) -ceq $oldJson) "Placement detach changed JSON or failed for $($case.Operation)."
        }

        # Finishing an expression in a saved body can reload the draft while
        # the placement ComboBox is changing. Its semantic choice must survive.
        $boundSource = $source + [Environment]::NewLine + @'
local body = CreateBlock(100, 100, 100)
local geometry = ModelGeometry()
geometry:AddSolid(body)
Style.SetDetailedGeometry(geometry)
'@
        [IO.File]::WriteAllText($lua, $boundSource)
        Open-TestStyleTemplate $editor $folder
        Select-ModelingNode $editor $tree 'body'
        $width = Get-ModelingField $editor $card 0
        $width.Text = '=50+50'
        Select-ModelingPlacement $editor $card 'alternate'
        Assert ((Get-ModelingPlacementChoice $editor $card).SelectedItem.Name -ceq 'alternate' -and
            [Math]::Abs($draft.Content.Bounds.Z - 80) -lt 1e-6) 'Committing a neighboring expression dropped the selected coordinate system.'
        Confirm-ModelingDraftAtEmptyPixel $editor $scene
        $withFormula = [IO.File]::ReadAllText($lua)
        Assert ($withFormula.Contains('50+50') -and $withFormula.Contains(', alternate)')) 'Formula or placement was lost on commit.'
    } finally {
        [IO.File]::WriteAllText($lua, $oldLua)
        Open-TestStyleTemplate $editor $folder
    }
}
