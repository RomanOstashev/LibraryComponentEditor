#requires -Version 5.1
param(
    [Parameter(Mandatory)][string]$PluginDirectory,
    [ValidateSet('All', 'Regression', 'Formulas', 'Modeling', 'Placement', 'Transforms')]
    [string]$Scenario = 'All'
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, System.Windows.Forms
Add-Type -Namespace LceTests -Name NativeWindow -MemberDefinition @'
[DllImport("user32.dll")]
public static extern IntPtr GetWindow(IntPtr window, uint command);
[DllImport("user32.dll", CharSet = CharSet.Unicode)]
public static extern int GetWindowText(IntPtr window, System.Text.StringBuilder text, int capacity);
[DllImport("user32.dll")]
public static extern IntPtr GetDlgItem(IntPtr dialog, int controlId);
[DllImport("user32.dll")]
public static extern bool PostMessage(IntPtr window, uint message, IntPtr first, IntPtr second);
[DllImport("user32.dll", CharSet = CharSet.Unicode)]
public static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr first, IntPtr second);
[DllImport("user32.dll", CharSet = CharSet.Unicode)]
public static extern int GetWindowLong(IntPtr window, int index);
public static void StopOnWorker(object plugin)
{
    Exception failure = null;
    var worker = new System.Threading.Thread(() =>
    {
        try { plugin.GetType().GetMethod("Stop").Invoke(plugin, null); }
        catch (Exception error) { failure = error.GetBaseException(); }
    });
    worker.Start();
    worker.Join();
    if (failure != null)
        throw new InvalidOperationException("The plug-in could not stop from a worker thread.", failure);
}
'@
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

function Get-Editors {
    [Windows.PresentationSource]::CurrentSources | ForEach-Object { $_.RootVisual } |
        Where-Object { $_ -and $_.GetType().FullName -eq 'LibraryComponentEditor.EditorWindow' }
}
function Assert($condition, [string]$message) {
    if (-not $condition) { throw $message }
}

function Assert-ActionIcon($button, [string]$key, [double]$size = 24) {
    $image = $button.Content
    Assert ($image.Source -is [Windows.Media.DrawingImage] -and
        [object]::ReferenceEquals($image.Source, $image.TryFindResource($key)) -and
        $image.Width -eq $size -and $image.Height -eq $size) "Missing or incorrectly sized icon: $key."
}

function Test-TransparentCorner($bitmap) {
    $converted = [Windows.Media.Imaging.FormatConvertedBitmap]::new(
        $bitmap, [Windows.Media.PixelFormats]::Bgra32, $null, 0)
    $pixel = [byte[]]::new(4)
    $converted.CopyPixels([Windows.Int32Rect]::new(0, 0, 1, 1), $pixel, 4, 0)
    return $pixel[3] -eq 0
}

function Assert-LceLogo($window) {
    $logo = $window.Icon
    Assert ($logo -and $logo.ToString() -like '*/LceLogo.png' -and
        $logo.PixelWidth -eq 24 -and $logo.PixelHeight -eq 24) "Missing LCE logo on $($window.Title)."
    Assert (Test-TransparentCorner $logo) "Opaque logo background on $($window.Title)."
}

function Invoke-EditorDialog($editor, $button, [string]$type, [scriptblock]$check) {
    Invoke-ModalEditorAction $editor { $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent)) } $type $check
}

function Invoke-ModalEditorAction($editor, [scriptblock]$action, [string]$type, [scriptblock]$check) {
    $result = @{ Error = $null }
    # The dispatcher runs this callback inside ShowDialog's nested message loop.
    $inspect = [Action]{
        $dialog = [Windows.PresentationSource]::CurrentSources | ForEach-Object { $_.RootVisual } |
            Where-Object { $_ -and $_.GetType().FullName -eq $type }
        try {
            Assert ($dialog -and $dialog.Owner -eq $editor) "The $type dialog must belong to the editor."
            & $check $dialog
        } catch {
            $result.Error = $_
        } finally {
            if ($dialog -and $dialog.IsVisible) { $dialog.Close() }
        }
    }
    $pending = $editor.Dispatcher.BeginInvoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, $inspect)
    & $action
    if ($result.Error) { throw $result.Error }
    Assert ($pending.Status -eq 'Completed') "The editor did not open $type."
}

function Invoke-ConfirmationDialog(
    $editor, [scriptblock]$action, [string]$title, [string]$buttonName,
    [string]$label, [string]$message, [string]$alternateLabel
) {
    Invoke-ModalEditorAction $editor $action 'LibraryComponentEditor.ConfirmationWindow' {
        param($dialog)
        Assert-LceLogo $dialog
        $cancel = $dialog.FindName('CancelButton')
        $accept = $dialog.FindName('ConfirmButton')
        $alternate = $dialog.FindName('AlternateButton')
        $prompt = $dialog.FindName('MessageText').Text
        Assert ($dialog.Title -ceq $title -and $dialog.Background.Color -eq $editor.Background.Color -and
            $cancel.Content -ceq 'Отмена' -and $cancel.IsDefault -and $cancel.IsCancel -and
            $accept.Content -ceq $label) "Incorrect LCE confirmation for $title."
        Assert ($prompt -and (-not $message -or $prompt -ceq $message)) "Incorrect prompt for $title."
        Assert ($alternate.IsVisible -eq [bool]$alternateLabel) "The alternate action has the wrong visibility for $title."
        if ($alternateLabel) {
            Assert ($alternate.Content -ceq $alternateLabel) "Incorrect alternate action for $title."
        }

        # OnClick executes the IsCancel command as well as the button's Click handler.
        $button = $dialog.FindName($buttonName)
        $click = $button.GetType().GetMethod('OnClick', [Reflection.BindingFlags]'Instance, NonPublic')
        [void]$click.Invoke($button, $null)
        Assert ($dialog.DialogResult -eq ($buttonName -ne 'CancelButton')) "Unexpected confirmation result for $title."
    }
}

. "$PSScriptRoot/ParametersJson/Test-NewStyleTemplate.ps1"
. "$PSScriptRoot/ParametersJson/Test-StyleParameterEditing.ps1"
. "$PSScriptRoot/ParametersJson/Test-StylePortEditing.ps1"
. "$PSScriptRoot/SourceEditor/Test-SourceEditor.ps1"
. "$PSScriptRoot/SourceEditor/Test-LuaConstructionSync.ps1"
. "$PSScriptRoot/SourceEditor/Test-LuaParameterBindings.ps1"
. "$PSScriptRoot/Scene3D/Test-SceneViewport.ps1"
. "$PSScriptRoot/ConstructionTree/Test-ConstructionTree.ps1"
. "$PSScriptRoot/ModelingWorkspace/Test-ModelingWorkspace.ps1"
. "$PSScriptRoot/ModelingWorkspace/ParameterChoiceChecks.ps1"
. "$PSScriptRoot/ModelingWorkspace/FormulaTrialChecks.ps1"
. "$PSScriptRoot/ModelingWorkspace/CylinderAndPointChecks.ps1"
. "$PSScriptRoot/ModelingWorkspace/SolidActionChecks.ps1"

function Move-PaneSplitter($editor, $splitterName, [double]$dx, [double]$dy) {
    $splitter = $editor.FindName($splitterName)
    $splitter.RaiseEvent([Windows.Controls.Primitives.DragStartedEventArgs]::new(0, 0))
    $splitter.RaiseEvent([Windows.Controls.Primitives.DragDeltaEventArgs]::new($dx, $dy))
    $splitter.RaiseEvent([Windows.Controls.Primitives.DragCompletedEventArgs]::new($dx, $dy, $false))
    $editor.UpdateLayout()
}

function Assert-PaneResize($editor, $splitterName, $paneName, $dimension, [double]$dx, [double]$dy) {
    $pane = $editor.FindName($paneName)
    $before = $pane.$dimension
    Move-PaneSplitter $editor $splitterName $dx $dy
    Assert ($pane.$dimension -gt $before) "$splitterName did not increase the size of $paneName."
}

function Assert-PaneTabs($editor) {
    $construction = $editor.FindName('ConstructionTabs')
    $work = $editor.FindName('WorkTabs')
    $inspector = $editor.FindName('InspectorTabs')
    $sources = $editor.FindName('SourcesPane')
    foreach ($paneTabs in $construction, $work, $inspector, $sources) {
        $strip = $paneTabs.Template.FindName('TabStripBackground', $paneTabs)
        Assert ($strip -and $strip.Background.Color -eq $editor.Background.Color) 'The unused tab strip does not match the window background.'
        $outerSurface = [Windows.Media.VisualTreeHelper]::GetChild($paneTabs, 0)
        Assert ($outerSurface -isnot [Windows.Controls.Border] -and
            $strip.BorderThickness.Top -eq 0 -and $strip.BorderThickness.Right -eq 0) 'The unused tab strip is outlined.'
        $contentBorder = $paneTabs.Template.FindName('PaneContentBorder', $paneTabs)
        Assert ($contentBorder.BorderThickness.Left -eq 1 -and $contentBorder.BorderThickness.Right -eq 1 -and
            $contentBorder.BorderThickness.Bottom -eq 1) 'The pane content lost its border.'
    }

    $treeSplitter = $editor.FindName('ConstructionSplitter')
    $inspectorSplitter = $editor.FindName('InspectorSplitter')
    $sourcesSplitter = $editor.FindName('SourcesSplitter')
    foreach ($splitter in $treeSplitter, $inspectorSplitter, $sourcesSplitter) {
        Assert ($splitter.Background.Color.A -eq 0 -and -not $splitter.ShowsPreview) 'A splitter paints a highlight or drag preview.'
    }
    Assert ($treeSplitter.Cursor -eq [Windows.Input.Cursors]::SizeWE -and
        $inspectorSplitter.Cursor -eq [Windows.Input.Cursors]::SizeWE -and
        $sourcesSplitter.Cursor -eq [Windows.Input.Cursors]::SizeNS) 'The splitters do not use the standard resize cursors.'
    Assert ($construction.Items.Count -eq 1 -and $construction.Items[0].Header -eq 'Дерево построений' -and
        $work.Items.Count -eq 1 -and $work.Items[0].Header -eq '3D-вид') 'The top panes do not use single tabs.'
    $origin = [Windows.Point]::new(0, 0)
    $top = $inspector.Items[0].TranslatePoint($origin, $editor).Y
    foreach ($tab in $construction.Items[0], $work.Items[0]) {
        Assert ($tab.TranslatePoint($origin, $editor).Y -eq $top -and
            $tab.ActualHeight -eq $inspector.Items[0].ActualHeight) 'The upper tab headers do not line up.'
    }
    $paneTop = $construction.Template.FindName('PaneContentBorder', $construction).TranslatePoint($origin, $editor).Y
    Assert ($top -gt $construction.TranslatePoint($origin, $editor).Y -and
        $construction.Items[0].ActualHeight -eq $sources.Items[0].ActualHeight) 'The top spacing increased tab height instead of leaving space above the tabs.'
    foreach ($pane in $work, $inspector) {
        $paneBorder = $pane.Template.FindName('PaneContentBorder', $pane)
        Assert ($paneBorder.TranslatePoint($origin, $editor).Y -eq $paneTop) 'The upper pane content borders do not line up.'
    }

    foreach ($index in 0..2) {
        $inspector.SelectedIndex = $index
        $editor.UpdateLayout()
        foreach ($tab in ($inspector.Items | Where-Object IsVisible)) {
            $edge = $tab.Template.FindName('TabEdge', $tab)
            Assert ($edge.BorderThickness.Bottom -eq [int](-not $tab.IsSelected)) 'The active tab retained its bottom line.'
        }
    }
    $inspector.SelectedIndex = 0
    Move-PaneSplitter $editor 'InspectorSplitter' 1000 0
    $headers = $inspector.Template.FindName('TabHeaders', $inspector)
    $parametersView = $editor.FindName('ParameterLists')
    $minimumContentWidth = [Math]::Max([Math]::Ceiling($headers.ActualWidth), $parametersView.MinWidth)
    $minimum = $minimumContentWidth + $inspector.BorderThickness.Left + $inspector.BorderThickness.Right
    Assert ([Math]::Abs($inspector.ActualWidth - $minimum) -le 1) 'The inspector minimum does not fit its tabs and action rows.'
    foreach ($tab in ($inspector.Items | Where-Object IsVisible)) {
        Assert ($tab.TranslatePoint($origin, $editor).Y -eq $top) 'The tabs wrapped at the minimum inspector width.'
    }
}

function Test-ParametersTab($editor) {
    $inspector = $editor.FindName('InspectorTabs')
    $metadataBackground = $editor.FindName('MetadataTab').Content.Background
    $inspector.SelectedIndex = 1
    $editor.UpdateLayout()
    $view = $editor.FindName('ParameterLists')
    Assert ($metadataBackground -and $metadataBackground.Color -eq $view.Background.Color -and
        $metadataBackground.Color -eq $editor.Background.Color) 'The inspector tabs do not share the window background.'
    $groupList = $view.FindName('GroupList')
    $parameterList = $view.FindName('ParameterList')
    $groupActions = $view.FindName('GroupActions')
    $parameterActions = $view.FindName('ParameterActionsBar')
    foreach ($toolbar in $groupActions, $parameterActions) {
        $row = $toolbar.Template.FindName('ActionRow', $toolbar)
        $icons = @('AddActionIcon', 'CopyActionIcon', 'EditActionIcon', 'DeleteActionIcon')
        Assert ($row.IsVisible -and $row.Orientation -eq 'Horizontal' -and $row.Children.Count -eq $icons.Length) 'The action row is incomplete.'
        for ($index = 0; $index -lt $icons.Length; $index++) {
            $button = $row.Children[$index]
            Assert ($button.IsVisible -eq ($index -eq 0) -and -not $button.IsEnabled) 'Unexpected state for a parameter action.'
            Assert-ActionIcon $button $icons[$index]
        }
    }

    foreach ($list in $groupList, $parameterList) {
        Assert ($list.IsVisible -and $list.Items.Count -eq 0) 'The parameter lists must start empty.'
    }
    Assert ($groupList.ActualWidth -ge $groupActions.ActualWidth -and
        $parameterList.ActualWidth -ge $parameterActions.ActualWidth) 'The narrow inspector clips its action buttons.'

    $origin = [Windows.Point]::new(0, 0)
    $groupsTop = $groupActions.TranslatePoint($origin, $view)
    $parametersTop = $parameterActions.TranslatePoint($origin, $view)
    Assert ($groupsTop.X -eq $parametersTop.X -and $groupsTop.Y -lt $parametersTop.Y -and
        $groupList.ActualWidth -eq $parameterList.ActualWidth -and $groupList.ActualHeight -lt $parameterList.ActualHeight) 'The parameter lists are not stacked with space for more parameters.'

    $splitter = $view.FindName('ParameterListsSplitter')
    Assert ($splitter.Cursor -eq [Windows.Input.Cursors]::SizeNS) 'The parameter splitter does not indicate vertical resizing.'
    $groupsHeight = $groupList.ActualHeight
    $parametersHeight = $parameterList.ActualHeight
    Move-PaneSplitter $view 'ParameterListsSplitter' 0 1000
    Assert ($groupList.ActualHeight -gt $groupsHeight -and $parameterList.ActualHeight -lt $parametersHeight -and
        $parameterList.ActualHeight -gt 0) 'Dragging down did not expand the groups and keep the parameter list visible.'
    Move-PaneSplitter $view 'ParameterListsSplitter' 0 -1000
    Assert ($parameterList.ActualHeight -gt $parametersHeight -and $groupList.ActualHeight -lt $groupsHeight -and
        $groupList.ActualHeight -gt 0) 'Dragging up did not expand the parameters and keep the group list visible.'
    $inspector.SelectedIndex = 0
}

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
        # Match the normal window size used by the full check, but skip unrelated assertions.
        $editor.WindowState = 'Normal'
        $editor.Width = $editor.MinWidth
        $editor.Height = $editor.MinHeight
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
            Write-Output "Editor window scenario passed: $Scenario."
        } finally {
            [IO.Directory]::Delete($scenarioFolder, $true)
        }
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
        $editor.WindowState = $state
        if ($state -eq 'Normal') {
            $editor.Width = $editor.MinWidth
            $editor.Height = $editor.MinHeight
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
    Write-Output 'Editor window checks passed.'
} catch {
    Write-Host ($_.Exception.ToString())
    throw
} finally {
    $first.Stop()
    $second.Stop()
    $hostWindow.Close()
}
