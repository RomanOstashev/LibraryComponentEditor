#requires -Version 5.1
param([Parameter(Mandatory)][string]$PluginDirectory)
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
'@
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
        $logo.PixelWidth -eq 22 -and $logo.PixelHeight -eq 24) "Missing LCE logo on $($window.Title)."
    Assert (Test-TransparentCorner $logo) "Opaque logo background on $($window.Title)."
}

function Invoke-EditorDialog($editor, $button, [string]$type, [scriptblock]$check) {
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
    $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    if ($result.Error) { throw $result.Error }
    Assert ($pending.Status -eq 'Completed') 'The toolbar button did not open the dialog.'
}

function Invoke-NewStyleDialog($editor, [scriptblock]$check) {
    Invoke-EditorDialog $editor $editor.FindName('NewStyleButton') 'LibraryComponentEditor.NewStyleTemplateWindow' $check
}

. "$PSScriptRoot/Test-StyleParameterEditing.ps1"
. "$PSScriptRoot/Test-StylePortEditing.ps1"

function Invoke-FolderPicker($dialog, [int]$command, [scriptblock]$openPicker) {
    $owner = [Windows.Interop.WindowInteropHelper]::new($dialog).Handle
    $result = @{ Deadline = $null; Caption = ''; TimedOut = $false; HasIcon = $false; TransparentCorner = $false }
    $timer = [Windows.Threading.DispatcherTimer]::new()
    $timer.Interval = [TimeSpan]::FromMilliseconds(100)
    $timer.add_Tick({
        $popup = [LceTests.NativeWindow]::GetWindow($owner, 6) # GW_ENABLEDPOPUP
        if ($popup -eq [IntPtr]::Zero -or $popup -eq $owner) { return }
        if ($result.Deadline) {
            if ([DateTime]::UtcNow -ge $result.Deadline) {
                $result.TimedOut = $true
                [void][LceTests.NativeWindow]::PostMessage($popup, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) # WM_CLOSE
            }
            return
        }
        $caption = [Text.StringBuilder]::new(100)
        if ([LceTests.NativeWindow]::GetWindowText($popup, $caption, $caption.Capacity) -eq 0) { return }
        $result.Caption = $caption.ToString()
        $icon = [LceTests.NativeWindow]::SendMessage($popup, 0x007F, [IntPtr]::Zero, [IntPtr]::Zero) # WM_GETICON, ICON_SMALL
        $result.HasIcon = $icon -ne [IntPtr]::Zero -and ([LceTests.NativeWindow]::GetWindowLong($popup, -20) -band 1) -eq 0
        $button = [LceTests.NativeWindow]::GetDlgItem($popup, $command)
        if ([LceTests.NativeWindow]::PostMessage($popup, 0x0111, [IntPtr]$command, $button)) { # WM_COMMAND
            $result.Deadline = [DateTime]::UtcNow.AddSeconds(5)
        }
        if ($result.HasIcon) {
            $bitmap = [Windows.Interop.Imaging]::CreateBitmapSourceFromHIcon(
                $icon, [Windows.Int32Rect]::Empty, [Windows.Media.Imaging.BitmapSizeOptions]::FromEmptyOptions())
            $result.TransparentCorner = Test-TransparentCorner $bitmap
        }
    })
    try {
        $timer.Start()
        $selectedFolder = & $openPicker $owner
    } finally {
        $timer.Stop()
    }
    Assert ($result.Caption -eq 'Выбор папки' -and -not $result.TimedOut) 'The owned Windows folder picker did not complete.'
    Assert $result.HasIcon 'The Windows folder picker did not display a custom title bar icon.'
    Assert $result.TransparentCorner 'The Windows folder picker icon has an opaque background.'
    return $selectedFolder
}

function Test-NewStyleTemplate($editor) {
    $button = $editor.FindName('NewStyleButton')
    Assert ($button.IsVisible -and $button.Content.Source.PixelWidth -gt 0) 'Missing toolbar icon.'
    Assert ($button.ToolTip -eq 'Создать новый шаблон стиля') 'Unexpected command tooltip.'
    $tabs = $editor.FindName('InspectorTabs')
    Assert ((($tabs.Items | ForEach-Object Header) -join '|') -ceq 'Метаданные|Параметры|Порты') 'Unexpected inspector tabs.'
    Assert (-not $editor.FindName('MetadataFields').IsEnabled) 'Metadata editing enabled without a template.'
    Assert ($editor.FindName('MetadataStatus').Visibility -eq 'Collapsed') 'The blank form still renders a status message.'
    foreach ($index in 1, 2) {
        $tabs.SelectedIndex = $index
        $editor.UpdateLayout()
        foreach ($pane in 'ConstructionPane', 'WorkSurface', 'SourcesPane') {
            Assert $editor.FindName($pane).IsVisible "Switching tabs hid $pane."
        }
    }
    $temp = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString()))).FullName
    $json = Join-Path $temp 'parameters.json'
    $lua = Join-Path $temp 'sctipt.lua'
    $name = 'Насос "А\Б"'
    try {
        Invoke-NewStyleDialog $editor {
            param($dialog)
            Assert ($dialog.Title -eq 'Создание нового шаблона стиля') 'Unexpected dialog title.'
            Assert-LceLogo $dialog
            Assert ($dialog.WindowStyle -eq 'SingleBorderWindow' -and $dialog.ResizeMode -eq 'CanResize') 'Missing native dialog controls.'
            $dialog.UpdateLayout()
            $browse = $dialog.FindName('BrowseButton')
            $create = $dialog.FindName('CreateButton')
            Assert ($browse.Content -eq '…' -and $browse.ActualWidth -lt $create.ActualWidth) 'Expected a compact ellipsis button.'
            Assert ([Windows.Automation.AutomationProperties]::GetName($browse) -eq 'Выбрать папку') 'Missing accessible name for the folder button.'
            Assert (-not $create.IsEnabled) 'Create enabled on opening.'
            $dialog.FindName('StyleNameInput').Text = $name
            Assert (-not $create.IsEnabled) 'Create enabled without a folder.'
            $folder = $dialog.FindName('FolderInput')
            $clickBrowse = { $browse.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent)) }
            Invoke-FolderPicker $dialog 2 $clickBrowse # IDCANCEL
            Assert (-not $folder.Text -and -not $create.IsEnabled) 'Cancel selected a folder.'
            $choose = $module.GetType('LibraryComponentEditor.FolderPicker', $true).GetMethod('Show')
            $selected = Invoke-FolderPicker $dialog 1 { # IDOK
                param($owner)
                $choose.Invoke($null, @($owner, $temp))
            }
            Assert ($selected -eq $temp) "The native selection returned '$selected' instead of '$temp'."
            $folder.Text = $selected
            Invoke-FolderPicker $dialog 2 $clickBrowse # IDCANCEL
            Assert ($folder.Text -eq $temp) 'Cancel removed the existing folder selection.'
            Assert (-not $dialog.FindName('ErrorText').Text) 'The folder picker reported an error.'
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
        Assert ($tabs.SelectedIndex -eq 0 -and $editor.FindName('MetadataFields').IsEnabled) 'The new template did not activate metadata editing.'
        Assert ($editor.FindName('MetadataNameInput').Text -ceq $name) 'The metadata form did not show the created name.'
        Assert ($editor.FindName('MetadataDescriptionInput').Text -eq '') 'The initial description is not empty.'
        Assert ($editor.FindName('MetadataVersionInput').Text -eq '1.0.0' -and $parameters.metadata.version -eq '1.0.0') 'Unexpected default version.'
        Assert ($editor.FindName('MetadataAuthorInput').Text -eq [Environment]::UserName -and
            $parameters.metadata.author -eq [Environment]::UserName) 'Unexpected default author.'

        $description = $editor.FindName('MetadataDescriptionInput')
        $description.Text = 'Первая строка'
        $editor.UpdateLayout()
        $firstLine = $description.GetRectFromCharacterIndex(0)
        Assert (-not $firstLine.IsEmpty -and $firstLine.Top -ge 0 -and $firstLine.Top -lt 12) 'The description starts below its top edge.'
        foreach ($field in 'MetadataNameInput', 'MetadataVersionInput', 'MetadataAuthorInput') {
            $firstCharacter = $editor.FindName($field).GetRectFromCharacterIndex(0)
            Assert (-not $firstCharacter.IsEmpty -and [Math]::Abs($firstLine.Left - $firstCharacter.Left) -lt 0.1) "The description caret does not align with $field."
        }
        $description.Text = ((1..20 | ForEach-Object { "Строка $_" }) -join "`r`n")
        $editor.UpdateLayout()
        $scrollHost = $description.Template.FindName('PART_ContentHost', $description)
        $bar = $scrollHost.Template.FindName('PART_VerticalScrollBar', $scrollHost)
        Assert ($bar.IsVisible -and $bar.Template.FindName('ScrollRail', $bar)) 'The description does not use the shared scrollbar style.'
        $scrollHost.ScrollToBottom()
        $editor.UpdateLayout()
        Assert ($scrollHost.VerticalOffset -gt 0) 'The description cannot scroll to its last line.'

        Test-StyleParameterEditing $editor $json
        Test-StylePortEditing $editor $json
        $parameters.styleParameters = @([pscustomobject]@{ name = 'Length'; default = 1.25 })
        $parameters.ports = @([pscustomobject]@{ name = 'In'; required = $true })
        $parameters.metadata | Add-Member -NotePropertyName 'custom field' -NotePropertyValue 'keep me'
        [IO.File]::WriteAllText($json, ($parameters | ConvertTo-Json -Depth 8))
        [IO.File]::WriteAllText($lua, '-- retained')

        $edits = [ordered]@{
            MetadataNameInput = @('defaultName', 'Новый насос')
            MetadataDescriptionInput = @('description', "Строка 1`r`nСтрока 2")
            MetadataVersionInput = @('version', '2.1.0')
            MetadataAuthorInput = @('author', 'Иванов')
        }
        foreach ($field in $edits.Keys) {
            $key, $value = $edits[$field]
            $fieldControl = $editor.FindName($field)
            $fieldControl.Text = $value
            $updated = [IO.File]::ReadAllText($json) | ConvertFrom-Json
            Assert ($updated.metadata.$key -ceq $fieldControl.Text) "The $key change was not saved immediately."
        }
        Assert ($updated.styleParameters[0].default -eq 1.25 -and $updated.ports[0].required -eq $true -and
            $updated.metadata.'custom field' -eq 'keep me') 'Updating metadata changed unrelated JSON.'
        Assert ([IO.File]::ReadAllText($lua) -eq '-- retained') 'Updating metadata changed the Lua file.'

        $before = [IO.File]::ReadAllText($json)
        $locked = [IO.File]::Open($json, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
        try {
            $editor.FindName('MetadataNameInput').Text = 'Сохранить после снятия блокировки'
            Assert ($editor.FindName('MetadataStatus').Text -and [IO.File]::ReadAllText($json) -ceq $before) 'The failed save did not preserve the original file or report an error.'
        } finally {
            $locked.Dispose()
        }
        $editor.FindName('MetadataVersionInput').Text = '2.2.0'
        $updated = [IO.File]::ReadAllText($json) | ConvertFrom-Json
        Assert ($updated.metadata.defaultName -eq $editor.FindName('MetadataNameInput').Text -and
            $updated.metadata.version -eq '2.2.0' -and -not $editor.FindName('MetadataStatus').Text) 'A subsequent edit did not retry the pending metadata.'
        Assert ([IO.Directory]::GetFileSystemEntries($temp).Length -eq 2) 'A metadata save left a temporary file.'

        $next = [IO.Directory]::CreateDirectory((Join-Path $temp 'next')).FullName
        $before = [IO.File]::ReadAllText($json)
        Invoke-NewStyleDialog $editor {
            param($dialog)
            $dialog.FindName('StyleNameInput').Text = 'Другой шаблон'
            $dialog.FindName('FolderInput').Text = $next
            $dialog.FindName('CreateButton').RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
            Assert ($dialog.DialogResult -eq $true) 'The next template did not complete creation.'
        }
        $editor.FindName('MetadataAuthorInput').Text = 'Автор второго шаблона'
        $lists = $editor.FindName('ParameterLists')
        Assert ($lists.FindName('GroupList').Items.Count -eq 0 -and $lists.FindName('ParameterList').Items.Count -eq 0 -and
            -not $lists.FindName('ParameterActionsBar').IsEnabled) 'The next template retained the previous groups or parameters.'
        Assert ($editor.FindName('Ports').FindName('PortList').Items.Count -eq 0) 'The next template retained the previous ports.'
        $nextJson = [IO.File]::ReadAllText((Join-Path $next 'parameters.json')) | ConvertFrom-Json
        Assert ($nextJson.metadata.defaultName -eq 'Другой шаблон' -and $nextJson.metadata.author -eq 'Автор второго шаблона' -and
            [IO.File]::ReadAllText($json) -ceq $before) 'Changing the active template did not isolate metadata edits.'
    } finally {
        [IO.Directory]::Delete($temp, $true)
    }
}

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
    foreach ($paneTabs in $construction, $work, $inspector) {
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

    foreach ($index in 0..2) {
        $inspector.SelectedIndex = $index
        $editor.UpdateLayout()
        foreach ($tab in $inspector.Items) {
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
    foreach ($tab in $inspector.Items) {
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
        $icons = @('Add.png', 'Copy.png', 'Edit.png', 'Delete.png')
        Assert ($row.IsVisible -and $row.Orientation -eq 'Horizontal' -and $row.Children.Count -eq $icons.Length) 'The action row is incomplete.'
        for ($index = 0; $index -lt $icons.Length; $index++) {
            $button = $row.Children[$index]
            Assert ($button.IsVisible -eq ($index -eq 0) -and -not $button.IsEnabled -and
                $button.Content.Source.ToString().EndsWith('/ModelFilter/' + $icons[$index])) 'Unexpected icon or state for a parameter action.'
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
    Assert-PaneResize $editor 'ConstructionSplitter' 'ConstructionPane' 'ActualWidth' 12 0
    Assert-PaneResize $editor 'InspectorSplitter' 'ParametersPane' 'ActualWidth' -12 0
    Assert-PaneResize $editor 'SourcesSplitter' 'SourcesPane' 'ActualHeight' 0 -12
    Assert-PaneTabs $editor
    Test-ParametersTab $editor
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
