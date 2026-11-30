#requires -Version 5.1
param([Parameter(Mandatory)][string]$PluginDirectory)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, System.Windows.Forms
$directory = (Resolve-Path -LiteralPath $PluginDirectory).ProviderPath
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

function Invoke-NewStyleDialog($editor, [scriptblock]$check) {
    $result = @{ Error = $null }
    # The dispatcher runs this callback inside ShowDialog's nested message loop.
    $inspect = [Action]{
        $dialog = [Windows.PresentationSource]::CurrentSources | ForEach-Object { $_.RootVisual } |
            Where-Object { $_ -and $_.GetType().FullName -eq 'LibraryComponentEditor.NewStyleTemplateWindow' }
        try {
            Assert ($dialog -and $dialog.Owner -eq $editor) 'The new style dialog must belong to the editor.'
            & $check $dialog
        } catch {
            $result.Error = $_
        } finally {
            if ($dialog -and $dialog.IsVisible) { $dialog.Close() }
        }
    }
    $pending = $editor.Dispatcher.BeginInvoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, $inspect)
    $editor.FindName('NewStyleButton').RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    if ($result.Error) { throw $result.Error }
    Assert ($pending.Status -eq 'Completed') 'The toolbar button did not open the dialog.'
}

function Test-NewStyleTemplate($editor) {
    $button = $editor.FindName('NewStyleButton')
    Assert ($button.IsVisible -and $button.Content.Source.PixelWidth -gt 0) 'Missing toolbar icon.'
    Assert ($button.ToolTip -eq 'Создать новый шаблон стиля') 'Unexpected command tooltip.'
    $temp = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString()))).FullName
    $json = Join-Path $temp 'parameters.json'
    $lua = Join-Path $temp 'sctipt.lua'
    $name = 'Насос "А\Б"'
    try {
        Invoke-NewStyleDialog $editor {
            param($dialog)
            Assert ($dialog.Title -eq 'Создание нового шаблона стиля') 'Unexpected dialog title.'
            Assert ($dialog.WindowStyle -eq 'SingleBorderWindow' -and $dialog.ResizeMode -eq 'CanResize') 'Missing native dialog controls.'
            $create = $dialog.FindName('CreateButton')
            Assert (-not $create.IsEnabled) 'Create enabled on opening.'
            $dialog.FindName('StyleNameInput').Text = $name
            Assert (-not $create.IsEnabled) 'Create enabled without a folder.'
            $dialog.FindName('FolderInput').Text = $temp
            Assert ($create.IsEnabled) 'Create disabled with valid inputs.'
            $dialog.Close()
        }
        Assert ([IO.Directory]::GetFileSystemEntries($temp).Length -eq 0) 'Closing the dialog created files.'

        Invoke-NewStyleDialog $editor {
            param($dialog)
            $create = $dialog.FindName('CreateButton')
            $dialog.FindName('FolderInput').Text = $temp
            $dialog.FindName('StyleNameInput').Text = '   '
            Assert (-not $create.IsEnabled) 'Create enabled without a name.'
            $dialog.FindName('StyleNameInput').Text = "  $name  "
            foreach ($existing in $lua, $json) {
                [IO.File]::WriteAllText($existing, 'existing contents')
                $create.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
                Assert ($dialog.IsVisible -and $dialog.FindName('ErrorText').Text) 'Conflict did not keep the dialog open with an error.'
                Assert ([IO.File]::ReadAllText($existing) -eq 'existing contents') 'Existing file was overwritten.'
                Assert ([IO.Directory]::GetFileSystemEntries($temp).Length -eq 1) 'A failed attempt left partial files.'
                [IO.File]::Delete($existing)
            }
            $create.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
            Assert ($dialog.DialogResult -eq $true) 'Creation did not complete the dialog.'
        }
        $parameters = [IO.File]::ReadAllText($json) | ConvertFrom-Json
        Assert ($parameters.metadata.defaultName -ceq $name) 'The JSON did not preserve the style name.'
        Assert ([IO.File]::Exists($lua) -and [IO.Directory]::GetFileSystemEntries($temp).Length -eq 2) 'Expected both template files in the chosen folder.'
    } finally {
        [IO.Directory]::Delete($temp, $true)
    }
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
    Assert ($editor.Title -eq 'Library Component Editor' -and $editor.WindowState -eq 'Maximized') 'Unexpected startup state.'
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
    Test-NewStyleTemplate $editor
    $open.Invoke($second, @($handle))
    Assert (@(Get-Editors).Count -eq 2) 'Plugin instances shared an editor.'
    $editor.Close()
    $open.Invoke($first, @($handle))
    Assert (@(Get-Editors).Count -eq 2) 'The closed editor did not reopen.'
    $first.Stop()
    Assert (@(Get-Editors).Count -eq 1) 'Stopping the first instance affected the second.'
    $second.Stop()
    Assert (@(Get-Editors).Count -eq 0) 'An editor remained open after shutdown.'
    Write-Output 'Editor window checks passed.'
} finally {
    $first.Stop()
    $second.Stop()
    $hostWindow.Close()
}
