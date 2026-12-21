#requires -Version 5.1
param(
    [Parameter(Mandatory)][string]$PluginDirectory,
    [ValidateSet('All', 'Regression', 'Formulas', 'Modeling', 'Placement', 'Transforms')]
    [string]$Scenario = 'All'
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, System.Windows.Forms
. "$PSScriptRoot/EditorWindow/NativeWindow.ps1"
$directory = (Resolve-Path -LiteralPath $PluginDirectory).ProviderPath
$runRegression = $Scenario -in @('All', 'Regression')
if ($runRegression) {
    $powershell = Join-Path $PSHOME 'powershell.exe'
    & $powershell -NoProfile -File "$PSScriptRoot/ConstructionTree/Test-LuaDiagnostics.ps1" -PluginDirectory $directory
    if ($LASTEXITCODE -ne 0) { throw 'Lua diagnostics failed in the separate plug-in loading test.' }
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
    Test-SceneViewport $editor $directory
    Assert-PaneResize $editor 'ConstructionSplitter' 'ConstructionPane' 'ActualWidth' 12 0
    Assert-PaneResize $editor 'InspectorSplitter' 'ParametersPane' 'ActualWidth' -12 0
    Assert-PaneResize $editor 'SourcesSplitter' 'SourcesPane' 'ActualHeight' 0 -12
    Assert-PaneTabs $editor
    Test-ParametersTab $editor
    Test-NewStyleTemplate $editor $Scenario
    Test-ConstructionTree $editor
    $open.Invoke($second, @($handle))
    Assert (@(Get-Editors).Count -eq 2) 'Plugin instances shared an editor.'
    $secondEditor = Get-Editors | Where-Object { $_ -ne $editor }
    Test-CloseWithSourceChanges $editor $true
    $open.Invoke($first, @($handle))
    Assert (@(Get-Editors).Count -eq 2) 'The closed editor did not reopen.'
    $editor = Get-Editors | Where-Object { $_ -ne $secondEditor }
    Test-CloseWithSourceChanges $editor $false
    $open.Invoke($first, @($handle))
    Assert (@(Get-Editors).Count -eq 2) 'Closing without saving prevented reopening.'
    $shutdownFolder = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString()))).FullName
    try {
        $editor = Get-Editors | Where-Object { $_ -ne $secondEditor }
        [IO.File]::WriteAllText((Join-Path $shutdownFolder 'parameters.json'), '{"metadata":{"defaultName":"Stop test"}}')
        $script = Join-Path $shutdownFolder 'script.lua'
        [IO.File]::WriteAllText($script, 'local block = CreateBlock(100, 100, 100)')
        Open-TestStyleTemplate $editor $shutdownFolder
        $tree = $editor.FindName('Constructions').FindName('TemplateRoot')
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
    $second.Stop()
    Assert (@(Get-Editors).Count -eq 0) 'An editor remained open after shutdown.'
    # Exercise the production host-to-editor route, including the case where the user
    # closed the LCE window before the native host unloads the plugin.
    $hosted = [Activator]::CreateInstance($pluginType)
    $openHosted = $pluginType.GetMethod('OpenHostedEditor', [Reflection.BindingFlags]'Instance, NonPublic')
    $windowField = $pluginType.GetField('_window', [Reflection.BindingFlags]'Instance, NonPublic')
    try {
        $openHosted.Invoke($hosted, @($handle))
        $hostedEditor = $windowField.GetValue($hosted)
        Assert ($null -ne $hostedEditor) 'The production path did not open an editor.'
        $dispatcher = $hostedEditor.Dispatcher
        $thread = $dispatcher.Thread
        Assert ($dispatcher -ne $hostWindow.Dispatcher -and $thread.GetApartmentState() -eq 'STA' -and
            $thread.IsAlive) 'LCE did not own a dedicated STA dispatcher.'
        $close = [Delegate]::CreateDelegate([Action], $hostedEditor, $hostedEditor.GetType().GetMethod('Close'))
        $dispatcher.Invoke($close)
        Assert ($null -eq $windowField.GetValue($hosted) -and -not $dispatcher.HasShutdownStarted) 'The hosted window did not close normally.'
        $openHosted.Invoke($hosted, @($handle))
        $reopened = $windowField.GetValue($hosted)
        Assert ($null -ne $reopened -and $reopened -ne $hostedEditor -and $reopened.Dispatcher -eq $dispatcher) 'The hosted editor did not reopen.'
        [LceTests.NativeWindow]::StopOnWorker($hosted)
        [LceTests.NativeWindow]::StopOnWorker($hosted)
        Assert ($null -eq $windowField.GetValue($hosted) -and $dispatcher.HasShutdownFinished -and
            -not $thread.IsAlive -and -not $hostWindow.Dispatcher.HasShutdownStarted) 'Stop returned before LCE shut down, or touched the host dispatcher.'

        $alreadyClosed = [Activator]::CreateInstance($pluginType)
        try {
            $openHosted.Invoke($alreadyClosed, @($handle))
            $editorBeforeStop = $windowField.GetValue($alreadyClosed)
            $closedDispatcher = $editorBeforeStop.Dispatcher
            $close = [Delegate]::CreateDelegate([Action], $editorBeforeStop, $editorBeforeStop.GetType().GetMethod('Close'))
            $closedDispatcher.Invoke($close)
            $alreadyClosed.Stop()
            Assert ($closedDispatcher.HasShutdownFinished -and -not $closedDispatcher.Thread.IsAlive) 'Closing LCE before Stop leaked its dispatcher.'
        } finally {
            $alreadyClosed.Stop()
        }
    } finally {
        $hosted.Stop()
    }
    Write-Output 'Editor window checks passed.'
} catch {
    Write-Host ($_.Exception.ToString())
    throw
} finally {
    $first.Stop()
    $second.Stop()
    $hostWindow.Close()
}
