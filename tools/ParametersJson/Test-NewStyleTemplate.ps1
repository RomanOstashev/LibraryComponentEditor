# Loaded by Test-EditorWindow.ps1 in the installed plugin's WPF host.
function Invoke-NewStyleDialog($editor, [scriptblock]$check) {
    Invoke-EditorDialog $editor $editor.FindName('NewStyleButton') 'LibraryComponentEditor.NewStyleTemplateWindow' $check
}

function Open-TestStyleTemplate($editor, [string]$folder) {
    Assert (Invoke-TestStyleTemplateOpen $editor $folder) "The template did not open: $folder"
}

function Test-ReopenStyleTemplate($editor, [string]$json, [string]$lua) {
    $folder = [IO.Path]::GetDirectoryName($json)
    $luaView = $editor.FindName('SourcesPane').FindName('LuaSource')
    $code = $luaView.FindName('Code')
    $tree = $editor.FindName('Constructions')
    $root = $tree
    $geometry = $editor.FindName('Scene').FindName('AcceptedGeometry')
    $written = [IO.File]::ReadAllText($lua)
    $pending = $written + "`r`n-- остался в редакторе"
    $code.Text = $pending
    $open = $editor.FindName('OpenStyleButton')
    Invoke-ConfirmationDialog $editor { Invoke-LceShortcut $editor $tree O Control } 'Несохранённые изменения' 'CancelButton' 'Отбросить'
    Assert ($code.Text -ceq $pending -and $root.Items.Count -eq 5 -and
        [IO.File]::ReadAllText($lua) -ceq $written) 'Canceling template change lost unsaved Lua.'
    $code.Text = $written

    $missing = [IO.Directory]::CreateDirectory((Join-Path $folder 'missing-script')).FullName
    try {
        Copy-Item -LiteralPath $json -Destination (Join-Path $missing 'parameters.json')
        $method = $editor.GetType().GetMethod('TryOpenTemplate', [Reflection.BindingFlags]'Instance, NonPublic')
        $arguments = [object[]]@($missing, '')
        Assert (-not $method.Invoke($editor, $arguments) -and $arguments[1].Contains((Join-Path $missing 'script.lua'))) 'A missing Lua file did not report its path.'
    } finally {
        [IO.Directory]::Delete($missing, $true)
    }
    Assert ($code.Text -ceq $written -and $root.Items.Count -eq 5 -and $geometry.Content.Children.Count -eq 3) 'Opening an incomplete template replaced the current model.'

    Invoke-FolderPicker $editor 1 { Click-ModelingButton $open }
    $first = @($geometry.Content.Children | Where-Object { $_.Bounds.Z -eq 35.25 })
    $second = @($geometry.Content.Children | Where-Object { $_.Bounds.X -eq 2412.5 })
    Assert ($code.Text -ceq $written -and ($root.Items.Node.Name -join '|') -ceq 'placement_1|placement_2|block_1|block_2|block_3' -and
        $geometry.Content.Children.Count -eq 3 -and $first.Count -eq 1 -and $first[0].Bounds.SizeX -eq 640 -and
        $second.Count -eq 1 -and $second[0].Bounds.SizeX -eq 175 -and $null -eq $root.SelectedItem) 'Reopening did not restore saved sizes, positions, tree and Lua.'
}

function Test-OpenEmptyStyleTemplate($editor, [string]$json, [string]$lua) {
    $folder = [IO.Path]::GetDirectoryName($json)
    $empty = [IO.Directory]::CreateDirectory((Join-Path $folder 'empty-template')).FullName
    try {
        [IO.File]::WriteAllText((Join-Path $empty 'parameters.json'), '{"metadata":{"defaultName":"Пустой шаблон"}}')
        [IO.File]::WriteAllText((Join-Path $empty 'script.lua'), '')
        Open-TestStyleTemplate $editor $empty
        $metadata = $editor.FindName('StyleMetadataEditor').FindName('MetadataNameInput')
        $root = $editor.FindName('Constructions')
        $code = $editor.FindName('SourcesPane').FindName('LuaSource').FindName('Code')
        Assert ($metadata.Text -ceq 'Пустой шаблон' -and $null -eq $root.SelectedItem -and $root.Items.Count -eq 0 -and
            $code.Text -ceq '' -and -not $code.IsReadOnly) 'A template with empty Lua did not open as an editable document.'
        Open-TestStyleTemplate $editor $folder
        Assert ($code.Text -ceq [IO.File]::ReadAllText($lua)) 'The original template did not reopen.'
    } finally {
        [IO.Directory]::Delete($empty, $true)
    }
}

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

function Test-NewStyleTemplate($editor, [string]$scenario = 'All') {
    $metadataView = $editor.FindName('StyleMetadataEditor')
    $button = $editor.FindName('NewStyleButton')
    $root = $editor.FindName('Constructions')
    Assert ($editor.FindName('ModelingTools').Visibility -eq 'Collapsed') 'Modeling tools were shown without a template.'
    $openTemplate = $editor.FindName('OpenStyleButton')
    Assert ($openTemplate.IsVisible -and $openTemplate.IsEnabled) 'The open template command is unavailable at startup.'
    Assert-ActionIcon $openTemplate 'OpenActionIcon'
    Invoke-FolderPicker $editor 2 { Click-ModelingButton $openTemplate }
    Assert ($root.Items.Count -eq 0 -and $null -eq $root.SelectedItem -and $null -eq $root.FindName('TemplateRoot')) 'The construction tree must be empty without a template root.'
    Assert $button.IsVisible 'Missing new template action.'
    Assert-ActionIcon $button 'AddActionIcon'
    Assert ($button.ToolTip -eq 'Создать новый шаблон стиля (Ctrl+N)') 'Unexpected command tooltip.'
    $tabs = $editor.FindName('InspectorTabs')
    Assert ((($tabs.Items | ForEach-Object Header) -join '|') -ceq 'Метаданные|Параметры|Порты|Проверка типоразмера' -and
        $editor.FindName('SizeTrialTab').Visibility -eq 'Collapsed') 'Unexpected inspector tabs.'
    Assert (-not $metadataView.FindName('MetadataFields').IsEnabled) 'Metadata editing enabled without a template.'
    Assert ($metadataView.FindName('MetadataStatus').Visibility -eq 'Collapsed') 'The blank form still renders a status message.'
    foreach ($index in 1, 2) {
        $tabs.SelectedIndex = $index
        $editor.UpdateLayout()
        foreach ($pane in 'ConstructionPane', 'WorkSurface', 'SourcesPane') {
            Assert $editor.FindName($pane).IsVisible "Switching tabs hid $pane."
        }
    }
    $temp = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString()))).FullName
    $json = Join-Path $temp 'parameters.json'
    $lua = Join-Path $temp 'script.lua'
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
            Assert ($folder.Style -eq $dialog.FindResource('PathPickerInput') -and
                $browse.Style -eq $dialog.FindResource('PathBrowseButton')) 'The new-template dialog does not use the shared path picker styles.'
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
            $objectType = $dialog.FindName('ObjectTypeInput')
            Assert ($objectType.SelectedItem.Id -ceq 'Equipment') 'A new style should default to Equipment.'
            $objectType.SelectedItem = $objectType.Items | Where-Object Id -CEQ 'LightingFixture'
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
        $editor.UpdateLayout()
        Assert ($root.IsVisible -and $root.Items.Count -eq 0 -and $null -eq $root.SelectedItem -and $null -eq $root.FindName('TemplateRoot')) 'A new style must show an empty construction tree.'
        $parameters = [IO.File]::ReadAllText($json) | ConvertFrom-Json
        Assert ($parameters.metadata.defaultName -ceq $name) 'The JSON did not preserve the style name.'
        Assert ([IO.File]::Exists($lua) -and [IO.Directory]::GetFileSystemEntries($temp).Length -eq 2) 'Expected both template files in the chosen folder.'
        Assert ([IO.File]::ReadAllText($lua).TrimEnd() -ceq '-- LCE: RengaObjectType=LightingFixture' -and
            $metadataView.FindName('ObjectTypeInput').SelectedItem.Id -ceq 'LightingFixture') 'The selected type did not reach script.lua and Metadata.'
        Assert ($tabs.SelectedIndex -eq 0 -and $metadataView.FindName('MetadataFields').IsEnabled) 'The new template did not activate metadata editing.'
        Assert ($metadataView.FindName('MetadataNameInput').Text -ceq $name) 'The metadata form did not show the created name.'
        Assert ($metadataView.FindName('MetadataDescriptionInput').Text -eq '') 'The initial description is not empty.'
        Assert ($metadataView.FindName('MetadataVersionInput').Text -eq '1.0.0' -and $parameters.metadata.version -eq '1.0.0') 'Unexpected default version.'
        Assert ($metadataView.FindName('MetadataAuthorInput').Text -eq [Environment]::UserName -and
            $parameters.metadata.author -eq [Environment]::UserName) 'Unexpected default author.'

        Measure-LceTestStep 'Lua construction sync' { Test-LuaConstructionSync $editor $lua }

        $description = $metadataView.FindName('MetadataDescriptionInput')
        $description.Text = 'Первая строка'
        $editor.UpdateLayout()
        $firstLine = $description.GetRectFromCharacterIndex(0)
        Assert (-not $firstLine.IsEmpty -and $firstLine.Top -ge 0 -and $firstLine.Top -lt 12) 'The description starts below its top edge.'
        foreach ($field in 'MetadataNameInput', 'MetadataVersionInput', 'MetadataAuthorInput') {
            $firstCharacter = $metadataView.FindName($field).GetRectFromCharacterIndex(0)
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

        if ($scenario -eq 'All') { Invoke-ModelingScenarios $editor $json $lua }
        if ($scenario -eq 'Regression') {
            Measure-LceTestStep 'Boolean subtraction' { Test-BooleanSubtraction $editor $json $lua }
            Measure-LceTestStep 'Boolean union' { Test-BooleanUnionWorkspace $editor $json $lua }
            Measure-LceTestStep 'Boolean intersection' { Test-BooleanIntersectionWorkspace $editor $json $lua }
            Measure-LceTestStep 'Tangent edges' { Test-TangentEdges $editor $json $lua }
            Measure-LceTestStep 'Body bounds' { Test-BodyBounds $editor $json $lua }
        }
        Measure-LceTestStep 'Source editor' { Test-SourceEditor $editor $json $lua }
        Measure-LceTestStep 'Parameter editing' { Test-StyleParameterEditing $editor $json }
        Measure-LceTestStep 'Port editing' { Test-StylePortEditing $editor $json }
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
            $fieldControl = $metadataView.FindName($field)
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
            $metadataView.FindName('MetadataNameInput').Text = 'Сохранить после снятия блокировки'
            Assert ($metadataView.FindName('MetadataStatus').Text -and [IO.File]::ReadAllText($json) -ceq $before) 'The failed save did not preserve the original file or report an error.'
        } finally {
            $locked.Dispose()
        }
        $metadataView.FindName('MetadataVersionInput').Text = '2.2.0'
        $updated = [IO.File]::ReadAllText($json) | ConvertFrom-Json
        Assert ($updated.metadata.defaultName -eq $metadataView.FindName('MetadataNameInput').Text -and
            $updated.metadata.version -eq '2.2.0' -and -not $metadataView.FindName('MetadataStatus').Text) 'A subsequent edit did not retry the pending metadata.'
        # A concurrent editor can update another metadata field without
        # touching the current TextBox. Never restore that stale UI value.
        $external = [IO.File]::ReadAllText($json) | ConvertFrom-Json
        $previousDescription = $external.metadata.description
        $external.metadata.author = 'Внешний автор'
        [IO.File]::WriteAllText($json, ($external | ConvertTo-Json -Depth 8))
        $beforeExternal = [IO.File]::ReadAllText($json)
        $metadataView.FindName('MetadataDescriptionInput').Text = 'Локальное описание'
        $merged = [IO.File]::ReadAllText($json) | ConvertFrom-Json
        Assert ($merged.metadata.author -ceq 'Внешний автор' -and $merged.metadata.description -ceq 'Локальное описание' -and
            $metadataView.FindName('MetadataAuthorInput').Text -ceq 'Внешний автор') 'An unrelated metadata edit overwrote an external author or left the inspector inconsistent.'
        Click-ModelingButton $editor.FindName('UndoModelingButton')
        Assert ([IO.File]::ReadAllText($json) -ceq $beforeExternal -and
            $metadataView.FindName('MetadataDescriptionInput').Text -ceq $previousDescription) 'Undo lost the external metadata value.'
        Click-ModelingButton $editor.FindName('RedoModelingButton')
        $external = [IO.File]::ReadAllText($json) | ConvertFrom-Json
        $external.metadata.version = '3.0.0'
        [IO.File]::WriteAllText($json, ($external | ConvertTo-Json -Depth 8))
        $beforeConflict = [IO.File]::ReadAllText($json)
        $metadataView.FindName('MetadataVersionInput').Text = '4.0.0'
        Assert ([IO.File]::ReadAllText($json) -ceq $beforeConflict -and $metadataView.FindName('MetadataStatus').Text) 'A conflicting metadata edit overwrote the newer disk value.'
        Open-TestStyleTemplate $editor $temp
        Assert ($metadataView.FindName('MetadataVersionInput').Text -ceq '3.0.0') 'Reopening did not retrieve the external metadata version.'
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
        $metadataView.FindName('MetadataAuthorInput').Text = 'Автор второго шаблона'
        $lists = $editor.FindName('ParameterLists')
        Assert ($lists.FindName('GroupList').Items.Count -eq 0 -and $lists.FindName('ParameterList').Items.Count -eq 0 -and
            -not $lists.FindName('ParameterActionsBar').IsEnabled) 'The next template retained the previous groups or parameters.'
        Assert ($editor.FindName('Ports').FindName('PortList').Items.Count -eq 0) 'The next template retained the previous ports.'
        $nextJson = [IO.File]::ReadAllText((Join-Path $next 'parameters.json')) | ConvertFrom-Json
        Assert ($nextJson.metadata.defaultName -eq 'Другой шаблон' -and $nextJson.metadata.author -eq 'Автор второго шаблона' -and
            [IO.File]::ReadAllText($json) -ceq $before) 'Changing the active template did not isolate metadata edits.'

        Test-RengaObjectContext $editor $temp
        Open-TestStyleTemplate $editor $next
        Assert ($metadataView.FindName('ObjectTypeInput').SelectedItem.Id -ceq 'Equipment') 'A different template inherited the previous object type.'
    } finally {
        [IO.Directory]::Delete($temp, $true)
    }
}
