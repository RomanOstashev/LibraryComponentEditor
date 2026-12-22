# Uses the real builder and native chooser contract, substituting only the
# chosen file path because Windows' native dialog layout varies with OS language.
function Test-StdlExport($editor, [string]$root, [string]$json, [string]$lua, [string]$parameters, [string]$script) {
    $export = $editor.FindName('ExportRstButton')
    $sources = $editor.FindName('SourcesPane')
    $view = $sources.FindName('Validation')
    $check = $sources.FindName('CheckStdlButton')
    $targetFolder = [IO.Directory]::CreateDirectory((Join-Path $root 'Папка экспорта')).FullName
    $target = Join-Path $targetFolder 'Новый шаблон.rst'
    $jsonBuffer = $sources.FindName('ParametersSource').FindName('Code')
    $luaBuffer = $sources.FindName('LuaSource').FindName('Code')
    try {
        Write-Output 'STDL export: cancel chooser.'
        Assert $export.IsEnabled 'Export stays disabled with a saved template.'
        Invoke-StdlExportChoice $editor { param($dialog) return $false }
        Assert ($view.FindName('Progress').Visibility -eq 'Collapsed' -and -not (Test-Path -LiteralPath $target)) 'Canceling export started a build.'

        $choice = {
            param($dialog)
            if (-not (-not $dialog.OverwritePrompt -and $dialog.AddExtension -and $dialog.CheckPathExists -and
                $dialog.Filter.Contains('*.rst') -and $dialog.DefaultExt.TrimStart('.') -eq 'rst')) {
                throw "Export chooser lacks RST extension or overwrite protection: ext=$($dialog.DefaultExt), overwrite=$($dialog.OverwritePrompt), add=$($dialog.AddExtension), check=$($dialog.CheckPathExists), filter=$($dialog.Filter)."
            }
            $dialog.FileName = $target
            return $true
        }.GetNewClosure()
        # A file appears after the picker selects an empty path. Explicit confirmation
        # must still appear; cancelling it must preserve that competing file.
        $competingChoice = {
            param($dialog)
            $dialog.FileName = $target
            [IO.File]::WriteAllText($target, 'competing file')
            return $true
        }.GetNewClosure()
        Invoke-StdlExportChoice $editor $competingChoice -cancelReplacement
        Assert ([IO.File]::ReadAllText($target) -ceq 'competing file' -and
            $view.FindName('Progress').Visibility -eq 'Collapsed') 'Export replaced a file that appeared during selection.'
        Remove-Item -LiteralPath $target

        $sources.SelectedIndex = 0
        $jsonBuffer.Text = '{ invalid unsaved JSON '
        $luaBuffer.Text = 'local ='
        Write-Output 'STDL export: valid saved sources, Cyrillic and spaces, unsaved drafts.'
        Invoke-StdlExportChoice $editor $choice
        Assert ($sources.SelectedItem -eq $sources.FindName('ValidationTab') -and
            -not $check.IsEnabled -and -not $export.IsEnabled) 'Export did not select the result tab or disable both commands.'
        Assert ($view.FindName('SourceNotice').Text.Contains('Несохранённые изменения не учитываются')) 'Export did not disclose ignored drafts.'
        Wait-StdlValidation $view
        Assert ($view.FindName('ExitCodeText').Text -eq '0' -and
            $view.FindName('StatusText').Text -ceq 'RST создан' -and $view.FindName('ResultText').Text.Contains($target) -and
            (Test-Path -LiteralPath $target) -and (Get-Item -LiteralPath $target).Length -gt 0) "Export failed: $($view.FindName('ResultText').Text)"
        Assert ($jsonBuffer.Text -ceq '{ invalid unsaved JSON ' -and $luaBuffer.Text -ceq 'local =' -and
            [IO.File]::ReadAllText($json) -ceq $parameters -and [IO.File]::ReadAllText($lua) -ceq $script) 'Export used or saved a draft.'
        Assert ($check.IsEnabled -and $export.IsEnabled) 'Export did not restore commands.'

        $jsonBuffer.Text = $parameters
        $luaBuffer.Text = $script
        $previousHash = (Get-FileHash -LiteralPath $target).Hash
        [IO.File]::WriteAllText($lua, 'local =')
        Write-Output 'STDL export: failed request preserves earlier RST.'
        Invoke-StdlExportChoice $editor $choice -confirmReplacement
        Wait-StdlValidation $view
        Assert ($view.FindName('ExitCodeText').Text -eq '1' -and
            $view.FindName('StatusText').Text -ceq 'Экспорт не выполнен' -and
            -not $view.FindName('ResultText').Text.Contains('Создан файл:') -and
            (Get-FileHash -LiteralPath $target).Hash -eq $previousHash) 'A failed export overwrote or reported an older RST as new.'

        [IO.File]::WriteAllText($lua, $script)
        [IO.File]::WriteAllText($target, 'previous file')
        Write-Output 'STDL export: modification after replacement prompt is not overwritten.'
        $updateTarget = {
            $replacement = $target + '.competing'
            [IO.File]::WriteAllText($replacement, 'new competing version')
            $backup = $target + '.before-competing'
            [IO.File]::Replace($replacement, $target, $backup)
            Remove-Item -LiteralPath $backup
        }.GetNewClosure()
        Invoke-StdlExportChoice $editor $choice -confirmReplacement -beforeConfirm $updateTarget
        Wait-StdlValidation $view
        Assert ($view.FindName('StatusText').Text -ceq 'Экспорт не выполнен' -and
            [IO.File]::ReadAllText($target) -ceq 'new competing version') 'Export overwrote a file changed after the prompt.'
        Write-Output 'STDL export: successful confirmed replacement.'
        Invoke-StdlExportChoice $editor $choice -confirmReplacement
        Wait-StdlValidation $view
        Assert ($view.FindName('ExitCodeText').Text -eq '0' -and
            $view.FindName('StatusText').Text -ceq 'RST создан' -and
            (Get-Item -LiteralPath $target).Length -gt 13 -and
            @(Get-ChildItem -LiteralPath $targetFolder -Force).Count -eq 1) "Fresh replacement or staging cleanup failed: $($view.FindName('ResultText').Text)"
    } finally {
        [IO.File]::WriteAllText($lua, $script)
    }
}
