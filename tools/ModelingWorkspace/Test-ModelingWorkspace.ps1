# Loaded by Test-EditorWindow.ps1 against the installed plugin and its WPF window.
. (Join-Path $PSScriptRoot 'ModelingWpfHelpers.ps1')
. (Join-Path $PSScriptRoot 'ShortcutChecks.ps1')
. (Join-Path $PSScriptRoot 'DraftCardChecks.ps1')
. (Join-Path $PSScriptRoot 'ConstructionWorkflowChecks.ps1')
. (Join-Path $PSScriptRoot 'ConstructionCommandChecks.ps1')
. (Join-Path $PSScriptRoot 'TreeSelectionChecks.ps1')
. (Join-Path $PSScriptRoot 'BooleanUnionWorkspaceChecks.ps1')
. (Join-Path $PSScriptRoot 'BooleanIntersectionWorkspaceChecks.ps1')
. (Join-Path $PSScriptRoot 'TreeVisibilityChecks.ps1')
. (Join-Path $PSScriptRoot 'TreeLayoutChecks.ps1')
. (Join-Path $PSScriptRoot 'TemplateHistoryChecks.ps1')
. (Join-Path $PSScriptRoot 'ParameterChoiceChecks.ps1')
. (Join-Path $PSScriptRoot 'FormulaTrialChecks.ps1')
. (Join-Path $PSScriptRoot 'CylinderAndPointChecks.ps1')
. (Join-Path $PSScriptRoot 'PlacementBasisChecks.ps1')
. (Join-Path $PSScriptRoot 'PlacementTableChecks.ps1')
. (Join-Path $PSScriptRoot 'PlacementBasisPrecisionChecks.ps1')
. (Join-Path $PSScriptRoot 'PlacementBasisVisibilityChecks.ps1')
. (Join-Path $PSScriptRoot 'PlacementBasisSelectionChecks.ps1')
. (Join-Path $PSScriptRoot 'PlacementBasisActionChecks.ps1')
. (Join-Path $PSScriptRoot 'PlacementBasisExpressionChecks.ps1')
. (Join-Path $PSScriptRoot 'PlacementBasisPointChecks.ps1')
. (Join-Path $PSScriptRoot 'SphereChecks.ps1')
. (Join-Path $PSScriptRoot 'ConeChecks.ps1')
. (Join-Path $PSScriptRoot 'PyramidChecks.ps1')
. (Join-Path $PSScriptRoot 'PrismChecks.ps1')
. (Join-Path $PSScriptRoot 'EllipticalCylinderChecks.ps1')
. (Join-Path $PSScriptRoot 'SolidActionChecks.ps1')
. (Join-Path $PSScriptRoot 'ScaleActionChecks.ps1')
. (Join-Path $PSScriptRoot 'TangentEdgesChecks.ps1')
. (Join-Path $PSScriptRoot 'TangentInheritanceChecks.ps1')
. (Join-Path $PSScriptRoot 'NamedTransformChecks.ps1')
. (Join-Path $PSScriptRoot 'CompoundTransformChecks.ps1')
. (Join-Path $PSScriptRoot 'BooleanActionChecks.ps1')
. (Join-Path $PSScriptRoot 'BooleanTreeChecks.ps1')
. (Join-Path $PSScriptRoot 'BooleanVisualChecks.ps1')
. (Join-Path $PSScriptRoot 'BodyBoundsChecks.ps1')
. (Join-Path $PSScriptRoot 'BooleanOperandSelectionChecks.ps1')
. (Join-Path $PSScriptRoot 'PortPlacementChecks.ps1')
. (Join-Path $PSScriptRoot 'PortAxisChecks.ps1')
. (Join-Path $PSScriptRoot 'OrthographicGuideChecks.ps1')

function Invoke-ModelingScenarios($editor, [string]$json, [string]$lua, [string]$scenario = 'All') {
    $all = $scenario -eq 'All'
    if ($all -or $scenario -eq 'Modeling') {
        Measure-LceTestStep 'Test-LceShortcutContracts' { Test-LceShortcutContracts $editor $json $lua }
        Measure-LceTestStep 'Test-ModelingWorkspace' { Test-ModelingWorkspace $editor $json $lua }
        Measure-LceTestStep 'Test-ConstructionCommit' { Test-ConstructionCommit $editor $json $lua }
        Measure-LceTestStep 'Test-Sphere' { Test-Sphere $editor $json $lua }
        Measure-LceTestStep 'Test-Cone' { Test-Cone $editor $json $lua }
        Measure-LceTestStep 'Test-Pyramid' { Test-Pyramid $editor $json $lua }
        Measure-LceTestStep 'Test-Prism' { Test-Prism $editor $json $lua }
        Measure-LceTestStep 'Test-EllipticalCylinder' { Test-EllipticalCylinder $editor $json $lua }
        Measure-LceTestStep 'Test-TreeSelectionControls' { Test-TreeSelectionControls $editor $json $lua }
        Measure-LceTestStep 'Test-BooleanUnionWorkspace' { Test-BooleanUnionWorkspace $editor $json $lua }
        Measure-LceTestStep 'Test-BooleanIntersectionWorkspace' { Test-BooleanIntersectionWorkspace $editor $json $lua }
        Measure-LceTestStep 'Test-ModelingActions' { Test-ModelingActions $editor $json $lua }
        Measure-LceTestStep 'Test-OpenEmptyStyleTemplate' { Test-OpenEmptyStyleTemplate $editor $json $lua }
        Measure-LceTestStep 'Test-TemplateUndo' { Test-TemplateUndo $editor $json $lua }
        Measure-LceTestStep 'Test-BooleanSubtraction' { Test-BooleanSubtraction $editor $json $lua }
        Measure-LceTestStep 'Test-BooleanTree' { Test-BooleanTree $editor $json $lua }
        Measure-LceTestStep 'Test-BooleanVisualRegression' { Test-BooleanVisualRegression $editor $json $lua }
        Measure-LceTestStep 'Test-BodyBounds' { Test-BodyBounds $editor $json $lua }
        Measure-LceTestStep 'Test-BooleanOperandSelection' { Test-BooleanOperandSelection $editor $json $lua }
        Measure-LceTestStep 'Test-TransformedBooleanOperand' { Test-TransformedBooleanOperand $editor $json $lua }
    }
    if ($all -or $scenario -eq 'Formulas') {
        Measure-LceTestStep 'Test-LuaParameterBindings' { Test-LuaParameterBindings $editor $json $lua }
        Measure-LceTestStep 'Test-DraftParameterChoice' { Test-DraftParameterChoice $editor $json $lua }
        Measure-LceTestStep 'Test-FormulaAndSizeTrial' { Test-FormulaAndSizeTrial $editor $json $lua }
        Measure-LceTestStep 'Test-TrialSourceRevalidation' { Test-TrialSourceRevalidation $editor $json $lua }
    }
    if ($all -or $scenario -eq 'Placement') {
        Measure-LceTestStep 'Test-CylinderAndWorkPlane' { Test-CylinderAndWorkPlane $editor $json $lua }
        Measure-LceTestStep 'Test-PlacementBasis' { Test-PlacementBasis $editor $json $lua }
        Measure-LceTestStep 'Test-PrimitivePlacementTable' { Test-PrimitivePlacementTable $editor $json $lua }
        Measure-LceTestStep 'Test-PlacementBasisPrecision' { Test-PlacementBasisPrecision $editor $json $lua }
        Measure-LceTestStep 'Test-PlacementBasisVisibility' { Test-PlacementBasisVisibility $editor $json $lua }
        Measure-LceTestStep 'Test-PlacementBasisSelection' { Test-PlacementBasisSelection $editor $json $lua }
        Measure-LceTestStep 'Test-OrthographicGuides' { Test-OrthographicGuides $editor $json $lua }
        Measure-LceTestStep 'Test-PlacementBasisActions' { Test-PlacementBasisActions $editor $json $lua }
        Measure-LceTestStep 'Test-PlacementBasisExpressions' { Test-PlacementBasisExpressions $editor $json $lua }
        Measure-LceTestStep 'Test-PlacementBasisPointPicking' { Test-PlacementBasisPointPicking $editor $json $lua }
        if (-not $all) { Measure-LceTestStep 'Test-WorkPlaneSnap' { Test-WorkPlaneSnap $editor $lua } }
    }
    if ($all -or $scenario -eq 'Transforms') {
        Measure-LceTestStep 'Test-SolidActionsAndSnap' { Test-SolidActionsAndSnap $editor $json $lua -SkipSnap:(-not $all) }
        Measure-LceTestStep 'Test-NamedTransform' { Test-NamedTransform $editor $json $lua }
        Measure-LceTestStep 'Test-CompoundTransforms' { Test-CompoundTransforms $editor $json $lua }
        Measure-LceTestStep 'Test-TangentEdges' { Test-TangentEdges $editor $json $lua }
    }
}

function Invoke-IsolatedModelingScenario($editor, [string]$scenario) {
    $editor.UpdateLayout()
    [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
    $scenarioFolder = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString()))).FullName
    try {
        Invoke-NewStyleDialog $editor {
            param($dialog)
            $dialog.FindName('StyleNameInput').Text = 'Preview template'
            $dialog.FindName('FolderInput').Text = $scenarioFolder
            $dialog.FindName('CreateButton').RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
            Assert ($dialog.DialogResult -eq $true) 'Could not create the isolated modeling template.'
        }
        $editor.UpdateLayout()
        [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
        Invoke-ModelingScenarios $editor (Join-Path $scenarioFolder 'parameters.json') (Join-Path $scenarioFolder 'script.lua') $Scenario
        if ($Scenario -eq 'Placement') { Measure-LceTestStep 'Test-PortPlacement' { Test-PortPlacement $editor } }
        if ($Scenario -eq 'Transforms') { Measure-LceTestStep 'Test-PortAxisReversal' { Test-PortAxisReversal $editor } }
        Write-Output "Editor window scenario passed: $Scenario."
    } finally {
        [IO.Directory]::Delete($scenarioFolder, $true)
    }
}
