# The official SDK is a test dependency, never installed or included in the plugin artifacts.
function Get-TestRstBuilder([string]$folder, [ValidateSet('4.3','4.4')][string]$version = '4.4') {
    $pins = @{
        '4.3' = '139c1bc1dd15923c0052ed1adf6777e7dfdf4051befc22d8ef7d682a29737726'
        '4.4' = '8841a312e713a006f17a09a379f9768bd20a88d9d44740ed3ed971aa5ca7faef'
    }
    $archive = Join-Path $folder "RengaSTDLSDK-$version.zip"
    $sdk = Join-Path $folder "STDL SDK $version"
    Invoke-WebRequest "https://dl.rengabim.com/previous_versions/sdk/RengaSTDLSDK-$version.zip" -UseBasicParsing -OutFile $archive
    if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $pins[$version]) {
        throw "Unexpected Renga STDL SDK $version archive."
    }
    Expand-Archive -LiteralPath $archive -DestinationPath $sdk
    return [IO.Path]::GetFullPath((Join-Path $sdk 'RstBuilder/RstBuilder.exe'))
}

function New-TestRstBuilderSettings($editor, [string]$path) {
    $type = $editor.GetType().Assembly.GetType('LibraryComponentEditor.Stdl.RstBuilderSettings', $true)
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $constructor = $type.GetConstructor($flags, $null, [type[]]@([string]), $null)
    return $constructor.Invoke(@($path))
}

function Invoke-StdlExportChoice($editor, [scriptblock]$choose, [switch]$confirmReplacement, [switch]$cancelReplacement, [scriptblock]$beforeConfirm) {
    $field = $editor.GetType().GetField('_chooseRstFile', [Reflection.BindingFlags]'Instance, NonPublic')
    $original = $field.GetValue($editor)
    try {
        $field.SetValue($editor, [Func[Microsoft.Win32.SaveFileDialog,bool]]$choose)
        $button = $editor.FindName('ExportRstButton')
        if ($confirmReplacement -or $cancelReplacement) {
            Invoke-EditorDialog $editor $button 'LibraryComponentEditor.ConfirmationWindow' {
                param($dialog)
                Assert ($dialog.Title -ceq 'Заменить RST?') 'Expected explicit RST replacement confirmation.'
                if ($beforeConfirm) { & $beforeConfirm }
                $name = if ($cancelReplacement) { 'CancelButton' } else { 'ConfirmButton' }
                $confirm = $dialog.FindName($name)
                [void]$confirm.GetType().GetMethod('OnClick', [Reflection.BindingFlags]'Instance, NonPublic').Invoke($confirm, $null)
            }
        } else {
            Invoke-LceShortcut $editor $editor.FindName('Constructions') E Control
        }
    } finally {
        $field.SetValue($editor, $original)
    }
}

function Wait-StdlValidation($view) {
    $deadline = [DateTime]::UtcNow.AddSeconds(30)
    while ($view.FindName('Progress').Visibility -eq 'Visible' -and [DateTime]::UtcNow -lt $deadline) {
        Start-Sleep -Milliseconds 50
        [void]$view.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
    }
    Assert ($view.FindName('Progress').Visibility -eq 'Collapsed') 'RstBuilder did not complete.'
}

function Assert-StdlValidationResult($editor, [int]$exitCode, [switch]$draft) {
    $sources = $editor.FindName('SourcesPane')
    $sources.SelectedItem = $sources.FindName('ValidationTab')
    $editor.UpdateLayout()
    $view = $sources.FindName('Validation')
    Click-ModelingButton ($sources.FindName('CheckStdlButton'))
    $notice = $view.FindName('SourceNotice').Text
    Assert ($notice.Contains('4.4') -and $notice.Contains('с диска') -and
        $notice.Contains('RST не создаётся')) 'The validation scope is not stated.'
    if ($draft) { Assert ($notice.Contains('Несохранённые изменения не учитываются')) 'Unsaved source warning is missing.' }

    Wait-StdlValidation $view
    $code = $view.FindName('ExitCodeText').Text
    $output = $view.FindName('ResultText')
    Assert ($code -eq [string]$exitCode -and $output.IsReadOnly -and $output.Text.Length -gt 0 -and
        -not $output.Text.Contains([char]0)) "Expected RstBuilder exit code $exitCode; actual: $code. $($output.Text)"
}

function Test-StdlToolbar($editor) {
    $sources = $editor.FindName('SourcesPane')
    $validationTab = $sources.FindName('ValidationTab')
    $check = $sources.FindName('CheckStdlButton')
    $settings = $editor.FindName('SettingsButton')
    $export = $editor.FindName('ExportRstButton')
    Assert ($export.IsVisible -and -not $export.IsEnabled) 'Export is not disabled without a template.'
    Assert-ActionIcon $export 'ExportActionIcon'
    Assert ($null -eq $editor.FindName('CheckStdlButton') -and
        ($sources.Items.Header -join '|') -ceq 'Параметры|Скрипт|Проверка') 'Validation is not a dedicated source tab.'
    $sources.SelectedItem = $validationTab
    $editor.UpdateLayout()
    Assert ($check.IsVisible -and -not $check.IsEnabled -and $settings.IsEnabled -and
        -not $sources.FindName('SourceSaveButton').IsVisible -and -not $sources.FindName('SourceDiscardButton').IsVisible) 'The empty validation tab exposes an unavailable command or source save buttons.'
    $sources.SelectedIndex = 0
    $editor.UpdateLayout()
    Assert ($sources.FindName('SourceSaveButton').IsVisible -and -not $check.IsVisible) 'The parameter tab shows the wrong toolbar command.'
    $save = $sources.FindName('SourceSaveButton')
    $savePosition = $save.TranslatePoint([Windows.Point]::new(0, 0), $sources)
    $sources.SelectedItem = $validationTab
    $editor.UpdateLayout()
    $checkPosition = $check.TranslatePoint([Windows.Point]::new(0, 0), $sources)
    Assert ([Math]::Abs($savePosition.X - $checkPosition.X) -le 1 -and
        [Math]::Abs($savePosition.Y - $checkPosition.Y) -le 1) 'The validation icon is not in the source save position.'
    Assert-ActionIcon $check 'ApplyActionIcon'
    Assert-ActionIcon $settings 'SettingsIcon' 24
}

function Test-StdlSettings($editor, [string]$root, [string]$settingsPath, [string]$builder, $field, [string]$lua) {
    $settings = $editor.FindName('SettingsButton')
    $check = $editor.FindName('SourcesPane').FindName('CheckStdlButton')
    Write-Output 'STDL validation: checking settings.'
    Invoke-EditorDialog $editor $check 'LibraryComponentEditor.Stdl.RstBuilderSettingsWindow' {
        param($dialog)
        Assert ($dialog.FindName('PathInput').Text -eq '') 'First validation must request a path.'
    }
    Assert (-not (Test-Path -LiteralPath $settingsPath)) 'Canceling the path selection saved settings.'

    Invoke-EditorDialog $editor $settings 'LibraryComponentEditor.Stdl.RstBuilderSettingsWindow' {
        param($dialog)
        Assert-LceLogo $dialog
        $path = $dialog.FindName('PathInput')
        $save = $dialog.FindName('SaveButton')
        $browse = $dialog.FindName('BrowseButton')
        $dialog.UpdateLayout()
        Assert ($path.Style -eq $dialog.FindResource('PathPickerInput') -and
            $browse.Style -eq $dialog.FindResource('PathBrowseButton') -and
            $browse.ActualWidth -eq 28 -and $browse.ActualHeight -eq 24 -and
            $browse.Content -eq '…' -and $browse.Template.FindName('ButtonBorder', $browse).ActualWidth -eq 28) 'The path chooser does not reuse the full-size compact template.'
        $path.Text = Join-Path $root 'missing/RstBuilder.exe'
        Click-ModelingButton $save
        Assert ($dialog.IsVisible -and -not (Test-Path -LiteralPath $settingsPath)) 'An invalid executable path was accepted.'
        $path.Text = $builder
        Click-ModelingButton $save
        Wait-RstBuilderSettings $dialog
        Assert $dialog.DialogResult ('Valid SDK path was not saved: ' + $dialog.FindName('ErrorText').Text)
    }
    Assert ([IO.File]::ReadAllText($settingsPath) -ceq $builder) 'SDK path was not persisted.'
    $field.SetValue($editor, (New-TestRstBuilderSettings $editor $settingsPath))
    $updated = [IO.Directory]::CreateDirectory((Join-Path $root 'Moved SDK')).FullName
    Copy-Item -Path (Join-Path (Split-Path $builder) '*') -Destination $updated
    $updatedBuilder = Join-Path $updated 'RstBuilder.exe'
    Invoke-EditorDialog $editor $settings 'LibraryComponentEditor.Stdl.RstBuilderSettingsWindow' {
        param($dialog)
        Assert ($dialog.FindName('PathInput').Text -ceq $builder) 'New settings instance did not reload the path.'
        $dialog.FindName('PathInput').Text = $updatedBuilder
        Click-ModelingButton ($dialog.FindName('SaveButton'))
        Wait-RstBuilderSettings $dialog
        Assert $dialog.DialogResult ('SDK path could not be changed: ' + $dialog.FindName('ErrorText').Text)
    }
    Assert ([IO.File]::ReadAllText($settingsPath) -ceq $updatedBuilder) 'Updated SDK path was not persisted.'

    Test-RstBuilderCompatibility $editor $root $settingsPath $updatedBuilder $lua
}

function Test-StdlSavedInputs($editor, [string]$root, [string]$folder, [string]$json, [string]$lua, [string]$parameters, [string]$script) {
    $sources = $editor.FindName('SourcesPane')
    $validationTab = $sources.FindName('ValidationTab')
    $view = $sources.FindName('Validation')
    $check = $sources.FindName('CheckStdlButton')
    $jsonBuffer = $sources.FindName('ParametersSource').FindName('Code')
    $luaBuffer = $sources.FindName('LuaSource').FindName('Code')
    $jsonBuffer.Text = '{ invalid unsaved JSON '
    $luaBuffer.Text = 'local ='
    Write-Output 'STDL validation: checking saved inputs with drafts.'
    Assert-StdlValidationResult $editor 0 -draft
    Assert ($jsonBuffer.Text -ceq '{ invalid unsaved JSON ' -and $luaBuffer.Text -ceq 'local =' -and
        [IO.File]::ReadAllText($json) -ceq $parameters -and [IO.File]::ReadAllText($lua) -ceq $script) 'Validation used or saved the draft.'
    $sources.SelectedIndex = 1
    $editor.UpdateLayout()
    Assert ($sources.FindName('SourceSaveButton').IsVisible -and -not $check.IsVisible -and $luaBuffer.Text -ceq 'local =') 'Switching to script loses the draft or its commands.'
    $sources.SelectedItem = $validationTab
    $editor.UpdateLayout()
    Assert ($view.FindName('ExitCodeText').Text -eq '0' -and -not $sources.FindName('SourceSaveButton').IsVisible) 'The result was lost or source save buttons appeared.'


    Write-Output 'STDL validation: external file conflict while draft remains open.'
    [IO.File]::WriteAllText($lua, 'local = -- external edit')
    $refresh = $sources.GetType().GetMethod('Refresh', [Reflection.BindingFlags]'Instance, NonPublic')
    [void]$refresh.Invoke($sources, @())
    Assert ($view.FindName('SourceNotice').Text.Contains('Сохранённые исходники изменились') -and
        $luaBuffer.Text -ceq 'local =') 'An external conflict did not mark validation stale or lost the draft.'
    # Validate the external version B while draft C and baseline A are still in the editor.
    Assert-StdlValidationResult $editor 1 -draft
    [void]$refresh.Invoke($sources, @())
    Assert (-not $view.FindName('SourceNotice').Text.Contains('Сохранённые исходники изменились')) 'Fresh result was marked stale by an unchanged external conflict.'
    [IO.File]::WriteAllText($lua, $script)
    [void]$refresh.Invoke($sources, @())
    Assert ($view.FindName('SourceNotice').Text.Contains('Сохранённые исходники изменились') -and
        $luaBuffer.Text -ceq 'local =') 'Returning to the editor baseline did not invalidate the result for B.'

    $jsonBuffer.Text = $parameters
    $luaBuffer.Text = $script
    Write-Output 'STDL validation: detecting unpublished geometry from the saved snapshot.'
    $missingPublication = $script.Replace('Style.SetDetailedGeometry(geometry)', '-- Style.SetDetailedGeometry(geometry)')
    [IO.File]::WriteAllText($lua, $missingPublication)
    Assert-StdlValidationResult $editor 0
    Assert ($view.FindName('StatusText').Text -ceq 'Есть предупреждение LCE' -and
        $view.FindName('ResultText').Text.Contains('Предупреждение LCE:') -and
        $view.FindName('ResultText').Text.Contains('Style.SetDetailedGeometry') -and
        [IO.File]::ReadAllText($lua) -ceq $missingPublication) 'A valid Lua file missing publication was not warned about, or was rewritten.'
    [IO.File]::WriteAllText($lua, $script)
    Assert-StdlValidationResult $editor 0
    Assert (-not $view.FindName('ResultText').Text.Contains('Предупреждение LCE:')) 'A repaired publication kept the warning.'

    Write-Output 'STDL validation: checking invalid saved inputs.'
    [IO.File]::WriteAllText($lua, 'local =')
    Assert-StdlValidationResult $editor 1
    Assert ([IO.File]::ReadAllText($lua) -ceq 'local =') 'Validation changed the invalid saved Lua.'
    [IO.File]::WriteAllText($lua, $script)
    [IO.File]::WriteAllText($json, '{ invalid JSON')
    Assert-StdlValidationResult $editor 1
    Assert ([IO.File]::ReadAllText($json) -ceq '{ invalid JSON') 'Validation changed the invalid saved JSON.'
    Assert (@(Get-ChildItem -LiteralPath $root -Recurse -Filter '*.rst').Count -eq 0 -and
        @(Get-ChildItem -LiteralPath $folder -File).Count -eq 2) 'Validation created an RST or changed the template directory.'
}

function Test-StdlLateCancellation($view) {
    # Inject a completed fault with the displaced file's recovery location, then
    # request Cancel before the owning dispatcher receives that completed task.
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $type = $view.GetType()
    $runField = $type.GetField('_run', $flags)
    $exportingField = $type.GetField('_exporting', $flags)
    $run = [Activator]::CreateInstance($runField.FieldType, $true)
    # Construct the exact generic Task in CLR reflection, avoiding the PowerShell
    # type adapter's inability to instantiate TaskCompletionSource<T> for an internal T.
    Add-Type -TypeDefinition @'
using System;
using System.Threading.Tasks;
namespace LceTests {
    public static class FaultedStdlTask {
        public static object Create(Type runType, Exception error) {
            Type completionType = typeof(TaskCompletionSource<>).MakeGenericType(runType.GetGenericArguments());
            object completion = Activator.CreateInstance(completionType);
            completionType.GetMethod("SetException", new[] { typeof(Exception) }).Invoke(completion, new object[] { error });
            return completionType.GetProperty("Task").GetValue(completion, null);
        }
    }
}
'@
    $recovery = 'C:\Temp\.lce-recovery-test.rst'
    $fault = [IO.IOException]::new("Previous RST saved at $recovery")
    $faultedTask = [LceTests.FaultedStdlTask]::Create($runField.FieldType, $fault)
    $runField.SetValue($view, $run)
    $exportingField.SetValue($view, $true)
    try {
        [void]$type.GetMethod('CancelRun', $flags).Invoke($view, @())
        [void]$type.GetMethod('CompleteValidation', $flags).Invoke($view, [object[]]@($run, $faultedTask))
        Assert ($view.FindName('StatusText').Text -ceq 'Экспорт не выполнен' -and
            $view.FindName('ResultText').Text.Contains($recovery)) 'Late cancellation hid a fault with the RST recovery path.'
    } finally {
        $runField.SetValue($view, $null)
        $run.GetType().GetField('_source', $flags).GetValue($run).Dispose()
    }
}

function Test-StdlLifecycle($editor, [string]$folder, [string]$json, [string]$parameters) {
    $sources = $editor.FindName('SourcesPane')
    $validationTab = $sources.FindName('ValidationTab')
    $view = $sources.FindName('Validation')
    $check = $sources.FindName('CheckStdlButton')
    [IO.File]::WriteAllText($json, $parameters)
    Open-TestStyleTemplate $editor $folder
    $sources.SelectedItem = $validationTab
    $editor.UpdateLayout()
    Assert ($view.FindName('ExitCodeText').Text -eq '—' -and $view.FindName('ResultText').Text -eq '') 'Opening a template retained the previous result.'
    Write-Output 'STDL validation: testing cancellation and reopening.'
    Click-ModelingButton $check
    Assert (-not $check.IsEnabled -and $view.FindName('CancelButton').IsVisible) 'While checking, duplicate launch is possible or cancellation is missing.'
    Click-ModelingButton ($view.FindName('CancelButton'))
    Wait-StdlValidation $view
    Assert ($view.FindName('StatusText').Text -ceq 'Проверка отменена' -and $check.IsEnabled) 'Cancellation did not reset the tab.'

    # Switching templates while a background check is pending must discard the result.
    Click-ModelingButton $check
    Open-TestStyleTemplate $editor $folder
    [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
    Assert ($view.FindName('ExitCodeText').Text -eq '—' -and $check.IsEnabled) 'Pending validation leaked into a reopened template.'
    Assert-StdlValidationResult $editor 0
    Test-StdlLateCancellation $view
}

function Test-StdlValidation($editor) {
    $root = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ('LCE STDL ' + [guid]::NewGuid().ToString('N')))).FullName
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $field = $editor.GetType().GetField('_rstBuilderSettings', $flags)
    $original = $field.GetValue($editor)
    try {
        Write-Output 'STDL validation: preparing official SDK.'
        $builder = Get-TestRstBuilder $root
        $settingsPath = Join-Path $root 'preferences/rstbuilder.path'
        $field.SetValue($editor, (New-TestRstBuilderSettings $editor $settingsPath))
        Test-StdlToolbar $editor
        $sources = $editor.FindName('SourcesPane')
        $validationTab = $sources.FindName('ValidationTab')
        $check = $sources.FindName('CheckStdlButton')
        $folder = [IO.Directory]::CreateDirectory((Join-Path $root 'Template with spaces')).FullName
        $json = Join-Path $folder 'parameters.json'
        $lua = Join-Path $folder 'script.lua'
        $parameters = '{"metadata":{"defaultName":"Validation test","description":"STDL source validation","version":"1.0.0","author":"LCE"},"styleParameters":[],"ports":[]}'
        $script = "local block = CreateBlock(100, 100, 100)`nlocal geometry = ModelGeometry()`ngeometry:AddSolid(block)`nStyle.SetDetailedGeometry(geometry)"
        [IO.File]::WriteAllText($json, $parameters)
        [IO.File]::WriteAllText($lua, $script)
        Open-TestStyleTemplate $editor $folder
        $sources.SelectedItem = $validationTab
        $editor.UpdateLayout()
        Assert ($check.IsVisible -and $check.IsEnabled) 'Validation stays disabled after opening a template.'

        Test-StdlSettings $editor $root $settingsPath $builder $field $lua
        Test-StdlSavedInputs $editor $root $folder $json $lua $parameters $script
        Test-StdlLifecycle $editor $folder $json $parameters
        Test-StdlExport $editor $root $json $lua $parameters $script
        Test-OutdoorUnit $editor $root
        Write-Output 'RstBuilder 4.4: validation tab, settings, valid and invalid saved files, drafts, cancellation and reset verified.'
    } finally {
        $field.SetValue($editor, $original)
        [IO.Directory]::Delete($root, $true)
    }
}
