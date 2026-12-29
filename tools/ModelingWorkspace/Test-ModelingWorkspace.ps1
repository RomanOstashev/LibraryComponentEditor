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

function Invoke-ModelingScenarios($editor, [string]$json, [string]$lua, [string]$scenario = 'All') {
    $all = $scenario -eq 'All'
    if ($all -or $scenario -eq 'Modeling') {
        Test-LceShortcutContracts $editor $json $lua
        Test-ModelingWorkspace $editor $json $lua
        Test-ConstructionCommit $editor $json $lua
        Test-Sphere $editor $json $lua
        Test-Cone $editor $json $lua
        Test-Pyramid $editor $json $lua
        Test-Prism $editor $json $lua
        Test-EllipticalCylinder $editor $json $lua
        Test-TreeSelectionControls $editor $json $lua
        Test-BooleanUnionWorkspace $editor $json $lua
        Test-BooleanIntersectionWorkspace $editor $json $lua
        Test-ModelingActions $editor $json $lua
        Test-OpenEmptyStyleTemplate $editor $json $lua
        Test-TemplateUndo $editor $json $lua
        Test-BooleanSubtraction $editor $json $lua
        Test-BooleanTree $editor $json $lua
        Test-BooleanVisualRegression $editor $json $lua
        Test-BodyBounds $editor $json $lua
        Test-BooleanOperandSelection $editor $json $lua
        Test-TransformedBooleanOperand $editor $json $lua
    }
    if ($all -or $scenario -eq 'Formulas') {
        Test-LuaParameterBindings $editor $json $lua
        Test-DraftParameterChoice $editor $json $lua
        Test-FormulaAndSizeTrial $editor $json $lua
    }
    if ($all -or $scenario -eq 'Placement') {
        Test-CylinderAndWorkPlane $editor $json $lua
        Test-PlacementBasis $editor $json $lua
        Test-PrimitivePlacementTable $editor $json $lua
        Test-PlacementBasisPrecision $editor $json $lua
        Test-PlacementBasisVisibility $editor $json $lua
        Test-PlacementBasisSelection $editor $json $lua
        Test-PlacementBasisActions $editor $json $lua
        Test-PlacementBasisExpressions $editor $json $lua
        Test-PlacementBasisPointPicking $editor $json $lua
        if (-not $all) { Test-WorkPlaneSnap $editor $lua }
    }
    if ($all -or $scenario -eq 'Transforms') {
        Test-SolidActionsAndSnap $editor $json $lua -SkipSnap:(-not $all)
        Test-NamedTransform $editor $json $lua
        Test-CompoundTransforms $editor $json $lua
        Test-TangentEdges $editor $json $lua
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
        if ($Scenario -eq 'Placement') { Test-PortPlacement $editor }
        if ($Scenario -eq 'Transforms') { Test-PortAxisReversal $editor }
        Write-Output "Editor window scenario passed: $Scenario."
    } finally {
        [IO.Directory]::Delete($scenarioFolder, $true)
    }
}
