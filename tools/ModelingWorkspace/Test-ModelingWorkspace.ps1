# Loaded by Test-EditorWindow.ps1 against the installed plugin and its WPF window.
. (Join-Path $PSScriptRoot 'ModelingWpfHelpers.ps1')
. (Join-Path $PSScriptRoot 'DraftCardChecks.ps1')
. (Join-Path $PSScriptRoot 'ConstructionWorkflowChecks.ps1')
. (Join-Path $PSScriptRoot 'ConstructionCommandChecks.ps1')
. (Join-Path $PSScriptRoot 'TemplateHistoryChecks.ps1')

function Invoke-ModelingScenarios($editor, [string]$json, [string]$lua, [string]$scenario = 'All') {
    $all = $scenario -eq 'All'
    if ($all -or $scenario -eq 'Modeling') {
        Test-ModelingWorkspace $editor $json $lua
        Test-ConstructionCommit $editor $json $lua
        Test-ModelingActions $editor $json $lua
        Test-OpenEmptyStyleTemplate $editor $json $lua
        Test-TemplateUndo $editor $json $lua
    }
    if ($all -or $scenario -eq 'Formulas') {
        Test-LuaParameterBindings $editor $json $lua
        Test-DraftParameterChoice $editor $json $lua
        Test-FormulaAndSizeTrial $editor $json $lua
    }
    if ($all -or $scenario -eq 'Placement') {
        Test-CylinderAndWorkPlane $editor $json $lua
        if (-not $all) { Test-WorkPlaneSnap $editor $lua }
    }
    if ($all -or $scenario -eq 'Transforms') {
        Test-SolidActionsAndSnap $editor $json $lua -SkipSnap:(-not $all)
    }
}
