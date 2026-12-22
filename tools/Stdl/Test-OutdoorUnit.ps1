# Original C09 fixture: the real plugin opens, previews, saves and exports the same
# two source files. Renga import and connections are deliberately manual.
function Assert-OutdoorUnitPreview($editor, [double]$width, [double]$diameter) {
    $bounds = $editor.FindName('Scene').FindName('AcceptedGeometry').Content.Children
    Assert ($bounds.Count -eq 2) 'C09: the housing or nozzle is missing from the preview.'
    $housing = $bounds[0].Bounds
    $nozzle = $bounds[1].Bounds
    Assert ([Math]::Abs($housing.SizeX - $width) -lt 0.001 -and
        [Math]::Abs($housing.SizeY - 300) -lt 0.001 -and [Math]::Abs($housing.SizeZ - 500) -lt 0.001) 'C09: incorrect housing dimensions.'
    Assert ([Math]::Abs($nozzle.SizeX - $diameter) -lt 0.001 -and
        [Math]::Abs($nozzle.SizeY - $diameter) -lt 0.001 -and [Math]::Abs($nozzle.SizeZ - 100) -lt 0.001 -and
        [Math]::Abs($nozzle.X + $diameter / 2 + $width / 4) -lt 0.001 -and [Math]::Abs($nozzle.Z - 500) -lt 0.001) 'C09: incorrect nozzle dimensions or origin.'
    $sources = $editor.FindName('SourcesPane')
    $preview = $sources.GetType().GetMethod('GetPortPreview', [Reflection.BindingFlags]'Instance, NonPublic')
    $control = $preview.Invoke($sources, @('Control'))
    $pipe = $preview.Invoke($sources, @('Pipe'))
    Assert ($control.Length -eq 9 -and $pipe.Length -eq 9 -and
        $control[0] -eq $width / 2 -and $control[1] -eq 0 -and $control[2] -eq 250 -and
        $control[3] -eq 1 -and $control[4] -eq 0 -and $control[5] -eq 0 -and
        $pipe[0] -eq -$width / 4 -and $pipe[1] -eq 0 -and $pipe[2] -eq 600 -and
        $pipe[3] -eq 0 -and $pipe[4] -eq 0 -and $pipe[5] -eq 1) 'C09: port origins or outward directions do not follow the dimensions.'
}

function Test-OutdoorUnit($editor, [string]$root) {
    $folder = [IO.Directory]::CreateDirectory((Join-Path $root 'Outdoor unit C09')).FullName
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot '../LogicChecks/Fixtures/OutdoorUnit/parameters.json') -Destination $folder
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot '../LogicChecks/Fixtures/OutdoorUnit/script.lua') -Destination $folder
    $json = Join-Path $folder 'parameters.json'
    $lua = Join-Path $folder 'script.lua'
    $source = [IO.File]::ReadAllText($lua)
    $hash = (Get-FileHash -LiteralPath $json).Hash
    Open-TestStyleTemplate $editor $folder
    Assert-OutdoorUnitPreview $editor 800 40

    $trials = $editor.FindName('SizeTrials')
    $enabled = $trials.FindName('TrialEnabled')
    $editor.FindName('InspectorTabs').SelectedItem = $editor.FindName('SizeTrialTab')
    $editor.UpdateLayout()
    $enabled.IsChecked = $true
    Set-ModelingInput (Get-TrialInput $editor $trials 'Габариты / Ширина') '1000'
    Set-ModelingInput (Get-TrialInput $editor $trials 'Габариты / Диаметр патрубка') '50'
    Assert-OutdoorUnitPreview $editor 1000 50
    Assert ([IO.File]::ReadAllText($lua) -ceq $source -and (Get-FileHash -LiteralPath $json).Hash -eq $hash) 'C09: the trial saved a value to the sources.'
    $enabled.IsChecked = $false
    Assert-OutdoorUnitPreview $editor 800 40

    $updated = $source.Replace('diameter / 2, 100', 'diameter * 0.5, 100')
    Assert ($updated -cne $source) 'C09: the manual edit must change the Lua expression.'
    $sources = $editor.FindName('SourcesPane')
    $sources.SelectedIndex = 1
    $luaSource = $sources.FindName('LuaSource')
    $luaSource.FindName('Code').Text = $updated
    Save-Source $luaSource
    Assert ([IO.File]::ReadAllText($lua) -ceq $updated -and (Get-FileHash -LiteralPath $json).Hash -eq $hash) 'C09: manual Lua save changed other files.'
    Open-TestStyleTemplate $editor $folder
    Assert-OutdoorUnitPreview $editor 800 40

    # Exercise the actual toolbar/export command and official builder already selected
    # by Test-StdlValidation, substituting only the native save dialog choice.
    $target = Join-Path $folder 'Наружный блок.rst'
    $field = $editor.GetType().GetField('_chooseRstFile', [Reflection.BindingFlags]'Instance, NonPublic')
    $original = $field.GetValue($editor)
    try {
        $choice = {
            param($dialog)
            $dialog.FileName = $target
            return $true
        }.GetNewClosure()
        $field.SetValue($editor, [Func[Microsoft.Win32.SaveFileDialog,bool]]$choice)
        Click-ModelingButton ($editor.FindName('ExportRstButton'))
        $view = $sources.FindName('Validation')
        Wait-StdlValidation $view
        Assert ($view.FindName('ExitCodeText').Text -eq '0' -and
            $view.FindName('StatusText').Text -ceq 'RST создан' -and $view.FindName('ResultText').Text.Contains($target) -and
            (Test-Path -LiteralPath $target) -and (Get-Item -LiteralPath $target).Length -gt 0) "C09: RST export failed: $($view.FindName('ResultText').Text)"
        Assert ([IO.File]::ReadAllText($lua) -ceq $updated -and (Get-FileHash -LiteralPath $json).Hash -eq $hash) 'C09: export rewrote source files.'
        Write-Output 'C09 outdoor unit: two sizes, both ports, source save/reopen and real RST export passed. Renga import is manual.'
    } finally {
        $field.SetValue($editor, $original)
    }
}
