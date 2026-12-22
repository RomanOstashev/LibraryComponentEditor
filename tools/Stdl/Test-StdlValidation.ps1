# The official SDK is a test dependency, never installed or included in the plugin artifacts.
function Get-TestRstBuilder([string]$folder) {
    $archive = Join-Path $folder 'RengaSTDLSDK-4.4.zip'
    $sdk = Join-Path $folder 'STDL SDK 4.4'
    Invoke-WebRequest 'https://dl.rengabim.com/previous_versions/sdk/RengaSTDLSDK-4.4.zip' -UseBasicParsing -OutFile $archive
    if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne '8841a312e713a006f17a09a379f9768bd20a88d9d44740ed3ed971aa5ca7faef') {
        throw 'Unexpected Renga STDL SDK 4.4 archive.'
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
    Click-ModelingButton ($view.FindName('CheckStdlButton'))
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
        $sources = $editor.FindName('SourcesPane')
        $validationTab = $sources.FindName('ValidationTab')
        $view = $sources.FindName('Validation')
        $check = $view.FindName('CheckStdlButton')
        $settings = $editor.FindName('SettingsButton')
        Assert ($null -eq $editor.FindName('CheckStdlButton') -and
            ($sources.Items.Header -join '|') -ceq 'Параметры|Скрипт|Проверка') 'Validation is not a dedicated source tab.'
        $sources.SelectedItem = $validationTab
        $editor.UpdateLayout()
        Assert ($check.IsVisible -and -not $check.IsEnabled -and $settings.IsEnabled -and
            -not $sources.FindName('SourceSaveButton').IsVisible -and -not $sources.FindName('SourceDiscardButton').IsVisible) 'The empty validation tab exposes an unavailable command or source save buttons.'
        $sources.SelectedIndex = 0
        $editor.UpdateLayout()
        Assert $sources.FindName('SourceSaveButton').IsVisible 'The source save button disappeared from the parameter tab.'
        Assert-ActionIcon $settings 'SettingsIcon' 24

        $folder = [IO.Directory]::CreateDirectory((Join-Path $root 'Template with spaces')).FullName
        $json = Join-Path $folder 'parameters.json'
        $lua = Join-Path $folder 'script.lua'
        $parameters = '{"metadata":{"defaultName":"Validation test","description":"STDL source validation","version":"1.0.0","author":"LCE"},"styleParameters":[],"ports":[]}'
        $script = 'local block = CreateBlock(100, 100, 100)'
        [IO.File]::WriteAllText($json, $parameters)
        [IO.File]::WriteAllText($lua, $script)
        Open-TestStyleTemplate $editor $folder
        $sources.SelectedItem = $validationTab
        $editor.UpdateLayout()
        Assert ($check.IsVisible -and $check.IsEnabled) 'Validation stays disabled after opening a template.'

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
            $path.Text = Join-Path $root 'missing/RstBuilder.exe'
            Click-ModelingButton $save
            Assert ($dialog.IsVisible -and -not (Test-Path -LiteralPath $settingsPath)) 'An invalid executable path was accepted.'
            $path.Text = $builder
            Click-ModelingButton $save
            Assert $dialog.DialogResult 'Valid SDK path was not saved.'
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
            Assert $dialog.DialogResult 'SDK path could not be changed.'
        }
        Assert ([IO.File]::ReadAllText($settingsPath) -ceq $updatedBuilder) 'Updated SDK path was not persisted.'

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
        Assert ($sources.FindName('SourceSaveButton').IsVisible -and $luaBuffer.Text -ceq 'local =') 'Switching to script loses the draft or its commands.'
        $sources.SelectedItem = $validationTab
        $editor.UpdateLayout()
        Assert ($view.FindName('ExitCodeText').Text -eq '0' -and -not $sources.FindName('SourceSaveButton').IsVisible) 'The result was lost or source save buttons appeared.'


        $jsonBuffer.Text = $parameters
        $luaBuffer.Text = $script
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
        Write-Output 'RstBuilder 4.4: validation tab, settings, valid and invalid saved files, drafts, cancellation and reset verified.'
    } finally {
        $field.SetValue($editor, $original)
        [IO.Directory]::Delete($root, $true)
    }
}
