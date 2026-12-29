#requires -Version 5.1
param(
    [Parameter(Mandatory)][string]$PluginDirectory,
    [ValidateSet('All', 'Regression', 'Formulas', 'Modeling', 'Placement', 'Transforms')]
    [string]$Scenario = 'All'
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, System.Windows.Forms
. "$PSScriptRoot/EditorWindow/NativeWindow.ps1"
. "$PSScriptRoot/WindowsPreview/TestTiming.ps1"
$directory = (Resolve-Path -LiteralPath $PluginDirectory).ProviderPath
$runRegression = $Scenario -in @('All', 'Regression')
if ($runRegression) {
    $powershell = Join-Path $PSHOME 'powershell.exe'
    Measure-LceTestStep 'Lua diagnostics' {
        & $powershell -NoProfile -File "$PSScriptRoot/ConstructionTree/Test-LuaDiagnostics.ps1" -PluginDirectory $directory
        if ($LASTEXITCODE -ne 0) { throw 'Lua diagnostics failed in the separate plug-in loading test.' }
    }
    Measure-LceTestStep 'Host shutdown' {
        & $powershell -NoProfile -STA -File "$PSScriptRoot/EditorWindow/Test-OwnedEditorLifecycle.ps1" -PluginDirectory $directory
        if ($LASTEXITCODE -ne 0) { throw 'The editor STA failed the isolated host shutdown test.' }
    }
    Measure-LceTestStep 'Host shutdown after window close' {
        & $powershell -NoProfile -STA -File "$PSScriptRoot/EditorWindow/Test-OwnedEditorLifecycle.ps1" -PluginDirectory $directory -CloseBeforeStop
        if ($LASTEXITCODE -ne 0) { throw 'The editor STA failed shutdown after the window was already closed.' }
    }
}
[xml]$descriptor = Get-Content -LiteralPath (Join-Path $directory 'LibraryComponentEditor.rndesc') -Raw
if ($descriptor.RengaPlugin.PluginType -ne 'Net' -or $descriptor.RengaPlugin.RequiredAPIVersion -ne '2.51') {
    throw 'The descriptor must identify a .NET Framework plugin for API 2.51.'
}
[Reflection.Assembly]::LoadFrom((Join-Path $directory 'Renga.WPF.Styles.dll')) | Out-Null
$module = [Reflection.Assembly]::LoadFrom((Join-Path $directory $descriptor.RengaPlugin.PluginFilename))
$pluginType = $module.GetType('LibraryComponentEditor.Plugin', $true)
$open = $pluginType.GetMethod('OpenEditor', [Reflection.BindingFlags]'Instance, NonPublic')

. "$PSScriptRoot/EditorWindow/WpfTestHelpers.ps1"
. "$PSScriptRoot/ParametersJson/Test-NewStyleTemplate.ps1"
. "$PSScriptRoot/ParametersJson/Test-RengaObjectContext.ps1"
. "$PSScriptRoot/ParametersJson/Test-StyleParameterEditing.ps1"
. "$PSScriptRoot/ParametersJson/Test-StylePortEditing.ps1"
. "$PSScriptRoot/SourceEditor/Test-SourceEditor.ps1"
. "$PSScriptRoot/SourceEditor/Test-LuaConstructionSync.ps1"
. "$PSScriptRoot/SourceEditor/Test-LuaParameterBindings.ps1"
. "$PSScriptRoot/Scene3D/Test-SceneViewport.ps1"
. "$PSScriptRoot/ConstructionTree/Test-ConstructionTree.ps1"
. "$PSScriptRoot/ModelingWorkspace/Test-ModelingWorkspace.ps1"

. "$PSScriptRoot/EditorWindow/LayoutChecks.ps1"
. "$PSScriptRoot/Stdl/Test-StdlValidation.ps1"
. "$PSScriptRoot/Stdl/Test-RstBuilderCompatibility.ps1"
. "$PSScriptRoot/Stdl/Test-StdlExport.ps1"
. "$PSScriptRoot/Stdl/Test-OutdoorUnit.ps1"

# Exercise the WPF lifecycle from a host window without loading Renga or creating a project.
$hostWindow = New-Object Windows.Window
$first = [Activator]::CreateInstance($pluginType)
$second = [Activator]::CreateInstance($pluginType)
try {
    $hostWindow.Show()
    $handle = [Windows.Interop.WindowInteropHelper]::new($hostWindow).Handle
    $open.Invoke($first, @($handle))
    $editor = Get-Editors

    if (-not $runRegression) {
        Set-NormalEditorSize $editor
        Invoke-IsolatedModelingScenario $editor $Scenario
        return
    }

    Assert ($editor.Title -eq 'Library Component Editor' -and $editor.WindowState -eq 'Maximized') 'Unexpected startup state.'
    Assert-LceLogo $editor
    Assert ($editor.WindowStyle -eq 'SingleBorderWindow' -and $editor.ResizeMode -eq 'CanResize') 'Missing native window controls.'
    $interop = [Windows.Interop.WindowInteropHelper]::new($editor)
    Assert ($interop.Owner -eq [IntPtr]::Zero -and $hostWindow.IsEnabled) 'The editor must be independent of the host.'
    Assert ([Windows.Forms.Screen]::FromHandle($interop.Handle).DeviceName -eq [Windows.Forms.Screen]::FromHandle($handle).DeviceName) 'Wrong startup monitor.'
    Assert ($editor.RestoreBounds.Width -gt 0 -and $editor.RestoreBounds.Height -gt 0) 'Missing restore bounds.'

    foreach ($state in 'Maximized', 'Normal') {
        if ($state -eq 'Normal') {
            Set-NormalEditorSize $editor
        } else {
            $editor.WindowState = $state
        }
        $editor.UpdateLayout()
        foreach ($name in 'ConstructionPane', 'WorkSurface', 'SourcesPane', 'ParametersPane') {
            $pane = $editor.FindName($name)
            Assert ($pane.IsVisible -and $pane.ActualWidth -gt 0 -and $pane.ActualHeight -gt 0) "Missing layout area in the $state window: $name."
            Assert ($pane.Background -and $pane.BorderBrush) "Missing Renga surface or border brush on $name."
        }
        $editor.WindowState = 'Minimized'
        $open.Invoke($first, @($handle))
        Assert ($editor.WindowState -eq $state -and @(Get-Editors).Count -eq 1) 'Repeat activation lost the original window state.'
    }
    Measure-LceTestStep 'Scene viewport' { Test-SceneViewport $editor $directory }
    Assert-PaneResize $editor 'ConstructionSplitter' 'ConstructionPane' 'ActualWidth' 12 0
    Assert-PaneResize $editor 'InspectorSplitter' 'ParametersPane' 'ActualWidth' -12 0
    Assert-PaneResize $editor 'SourcesSplitter' 'SourcesPane' 'ActualHeight' 0 -12
    Assert-PaneTabs $editor
    Measure-LceTestStep 'Parameters tab' { Test-ParametersTab $editor }
    Measure-LceTestStep 'New template and editors' { Test-NewStyleTemplate $editor $Scenario }
    Measure-LceTestStep 'Tree visibility' { Test-TreeVisibility $editor }
    Measure-LceTestStep 'Tree layout' { Test-TreeLayout $editor }
    Measure-LceTestStep 'Construction tree' { Test-ConstructionTree $editor }
    $open.Invoke($second, @($handle))
    Assert (@(Get-Editors).Count -eq 2) 'Plugin instances shared an editor.'
    $secondEditor = Get-Editors | Where-Object { $_ -ne $editor }
    Measure-LceTestStep 'Close with save' { Test-CloseWithSourceChanges $editor $true }
    $open.Invoke($first, @($handle))
    Assert (@(Get-Editors).Count -eq 2) 'The closed editor did not reopen.'
    $editor = Get-Editors | Where-Object { $_ -ne $secondEditor }
    Measure-LceTestStep 'Close without save' { Test-CloseWithSourceChanges $editor $false }
    $open.Invoke($first, @($handle))
    Assert (@(Get-Editors).Count -eq 2) 'Closing without saving prevented reopening.'
    $shutdownFolder = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString()))).FullName
    try {
        $editor = Get-Editors | Where-Object { $_ -ne $secondEditor }
        [IO.File]::WriteAllText((Join-Path $shutdownFolder 'parameters.json'), '{"metadata":{"defaultName":"Stop test"}}')
        $script = Join-Path $shutdownFolder 'script.lua'
        [IO.File]::WriteAllText($script, 'local block = CreateBlock(100, 100, 100)')
        Open-TestStyleTemplate $editor $shutdownFolder
        $tree = $editor.FindName('Constructions')
        Select-ModelingNode $editor $tree 'block'
        $draft = $editor.FindName('ModelingDraft')
        (Get-ModelingField $editor $draft 0).Text = '240'
        Assert ($draft.IsVisible -and $draft.FindName('ApplyButton').IsEnabled) 'The shutdown check has no unapplied draft.'
        $editor.Close()
        $first.Stop()
        Assert (@(Get-Editors).Count -eq 1 -and
            [IO.File]::ReadAllText($script) -ceq 'local block = CreateBlock(100, 100, 100)') 'Closing a draft saved it or left an editor open.'
        $open.Invoke($first, @($handle))
        $editor = Get-Editors | Where-Object { $_ -ne $secondEditor }
        Open-TestStyleTemplate $editor $shutdownFolder
        $editor.FindName('StyleMetadataEditor').FindName('MetadataNameInput').Text = 'Pending refresh'
        $editor.FindName('SourcesPane').FindName('LuaSource').FindName('Code').Text = '-- pending Lua'
        [LceTests.NativeWindow]::StopOnWorker($first)
        [LceTests.NativeWindow]::StopOnWorker($first)
        [void]$hostWindow.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
        Assert (@(Get-Editors).Count -eq 1 -and (-not $editor.IsVisible) -and
            [IO.File]::ReadAllText($script) -ceq 'local block = CreateBlock(100, 100, 100)') 'Stopping with pending editor updates did not preserve the saved source and close only the first editor.'
    } finally {
        [IO.Directory]::Delete($shutdownFolder, $true)
    }
    Measure-LceTestStep 'STDL validation and export' { Test-StdlValidation $secondEditor }
    $second.Stop()
    Assert (@(Get-Editors).Count -eq 0) 'An editor remained open after shutdown.'
    Write-Output 'Editor window checks passed.'
} catch {
    Write-Host ($_.Exception.ToString())
    throw
} finally {
    $first.Stop()
    $second.Stop()
    $hostWindow.Close()
}
