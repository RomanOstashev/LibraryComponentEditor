# Official old SDK is pinned to ensure the actual negative scenario cannot silently become compatible.
function Wait-RstBuilderSettings($dialog) {
    $deadline = [DateTime]::UtcNow.AddSeconds(25)
    while ($dialog.IsVisible -and -not $dialog.FindName('SaveButton').IsEnabled -and [DateTime]::UtcNow -lt $deadline) {
        Start-Sleep -Milliseconds 50
        [void]$dialog.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
    }
    Assert (-not $dialog.IsVisible -or $dialog.FindName('SaveButton').IsEnabled) 'RstBuilder settings check timed out.'
}

function New-CompatTestBuilder([string]$root) {
    # Deliberately much newer version number; checks that compatibility is established by the actual probe
    # rather than equality with the STDL version. The real SDK tests independently verify its CLI.
    $folder = [IO.Directory]::CreateDirectory((Join-Path $root 'Compatible fake SDK')).FullName
    $path = Join-Path $folder 'RstBuilder.exe'
    Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Threading;
public static class LceNewerBuilderProbe {
    public static int Main(string[] args) {
        Console.OutputEncoding = new UTF8Encoding(false);
        if (args.Length == 1 && args[0] == "--version") {
            string folder = AppDomain.CurrentDomain.BaseDirectory;
            if (File.Exists(Path.Combine(folder, "gate"))) {
                string started = Path.Combine(folder, "started");
                using (var process = Process.GetCurrentProcess())
                    File.WriteAllText(started + ".tmp", process.Id.ToString());
                File.Move(started + ".tmp", started);
                var clock = Stopwatch.StartNew();
                while (!File.Exists(Path.Combine(folder, "release"))) {
                    if (clock.ElapsedMilliseconds >= 20000) {
                        Console.Error.WriteLine("Test compatibility probe was not released.");
                        return 2;
                    }
                    Thread.Sleep(10);
                }
            }
            Console.WriteLine("RstBuilder version 99.1.0");
            return 0;
        }
        if (args.Length != 4 || args[2] != "-s" || args[3] != "4.4")
            return 1;
        string script = File.ReadAllText(args[1]);
        if (File.ReadAllText(args[0]).Contains("Compatibility probe"))
            return script.Contains("Style.SetDetailedGeometry") ? 0 : 1;
        Console.Error.WriteLine(script.Contains("launch snapshot marker")
            ? "Ошибка совместимого сборщика: исходный снимок" : "Ошибка совместимого сборщика: изменённый снимок");
        return 1;
    }
}
'@ -OutputAssembly $path -OutputType ConsoleApplication -ErrorAction Stop
    return $path
}

# Hold the synthetic version probe until the test has performed the relevant UI action.
# Separate directories prevent a previous probe's markers from releasing a later one.
function New-GatedCompatBuilder([string]$root, [string]$source, [string]$name) {
    $folder = [IO.Directory]::CreateDirectory((Join-Path $root $name)).FullName
    $path = Join-Path $folder 'RstBuilder.exe'
    Copy-Item -LiteralPath $source -Destination $path
    [IO.File]::WriteAllText((Join-Path $folder 'gate'), 'hold')
    return $path
}

function Wait-CompatProbeStarted($editor, [string]$builder) {
    $marker = Join-Path (Split-Path -Parent $builder) 'started'
    $deadline = [Diagnostics.Stopwatch]::StartNew()
    while (-not [IO.File]::Exists($marker) -and $deadline.Elapsed.TotalSeconds -lt 5) {
        [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
        Start-Sleep -Milliseconds 10
    }
    Assert ([IO.File]::Exists($marker)) 'The gated compatibility probe did not start.'
    return [Diagnostics.Process]::GetProcessById([int][IO.File]::ReadAllText($marker))
}

function Test-RstBuilderCompatibility($editor, [string]$root, [string]$settingsPath, [string]$updatedBuilder, [string]$lua) {
    $settings = $editor.FindName('SettingsButton')
    $sources = $editor.FindName('SourcesPane')
    $check = $sources.FindName('CheckStdlButton')
    $view = $sources.FindName('Validation')
    $oldBuilder = Measure-LceTestStep 'STDL SDK 4.3 preparation' { Get-TestRstBuilder $root '4.3' }
    $newBuilder = New-CompatTestBuilder $root
    Write-Output 'STDL compatibility: reject actual older SDK and preserve settings.'
    Invoke-EditorDialog $editor $settings 'LibraryComponentEditor.Stdl.RstBuilderSettingsWindow' {
        param($dialog)
        Assert ($dialog.FindName('ErrorText').Text.Contains('подтверждена')) 'Accepted version not displayed.'
        $dialog.FindName('PathInput').Text = $oldBuilder
        Click-ModelingButton ($dialog.FindName('SaveButton'))
        Wait-RstBuilderSettings $dialog
        $message = $dialog.FindName('ErrorText').Text
        Assert ($dialog.IsVisible -and $message.Contains('RstBuilder') -and $message.Contains('STDL 4.4') -and
            [IO.File]::ReadAllText($settingsPath) -ceq $updatedBuilder) "Older SDK was accepted or error was not explained: $message"
        $dialog.FindName('PathInput').Text = $newBuilder
        Click-ModelingButton ($dialog.FindName('CheckButton'))
        Wait-RstBuilderSettings $dialog
        $message = $dialog.FindName('ErrorText').Text
        Assert ($dialog.IsVisible -and $message.Contains('99.1.0') -and $message.Contains('подтверждена') -and
            [IO.File]::ReadAllText($settingsPath) -ceq $updatedBuilder) "Compatible newer version was not accepted or probe changed settings: $message"
        # Closing without Save must preserve the previous accepted path.
    }
    Assert ([IO.File]::ReadAllText($settingsPath) -ceq $updatedBuilder) 'Canceled settings replaced the old path.'

    Write-Output 'STDL compatibility: cancel an in-progress probe without saving.'
    $slowBuilder = New-GatedCompatBuilder $root $newBuilder 'Cancellation SDK'
    $probe = @{ Process = $null; Clock = $null }
    try {
        Invoke-EditorDialog $editor $settings 'LibraryComponentEditor.Stdl.RstBuilderSettingsWindow' {
            param($dialog)
            $dialog.FindName('PathInput').Text = $slowBuilder
            $probe.Clock = [Diagnostics.Stopwatch]::StartNew()
            Click-ModelingButton ($dialog.FindName('SaveButton'))
            $probe.Process = Wait-CompatProbeStarted $editor $slowBuilder
            Assert (-not $probe.Process.HasExited -and -not $dialog.FindName('SaveButton').IsEnabled -and
                $dialog.IsVisible) 'The real probe did not enter the cancellable state.'
            # Invoke-EditorDialog closes the window, which cancels the worker before a settings commit.
        }
        # The production compatibility timeout is 10s. Require the running process
        # to exit sooner, so an ordinary timeout cannot pass the cancellation test.
        Assert ($probe.Process.WaitForExit(5000) -and $probe.Clock.Elapsed.TotalSeconds -lt 8) 'Canceling the probe did not terminate its running process.'
    } finally {
        if ($probe.Process) { $probe.Process.Dispose() }
    }
    $deadline = [DateTime]::UtcNow.AddSeconds(15)
    $released = $false
    while (-not $released -and [DateTime]::UtcNow -lt $deadline) {
        Start-Sleep -Milliseconds 100
        [void]$editor.Dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle, [Action]{})
        try {
            $handle = [IO.File]::Open($slowBuilder, 'Open', 'ReadWrite', 'None')
            $handle.Dispose()
            $released = $true
        } catch { }
    }
    Assert ($released -and [IO.File]::ReadAllText($settingsPath) -ceq $updatedBuilder) 'Canceling the in-progress probe saved settings or kept its executable locked.'

    # Trigger a fresh delayed compatibility probe for a persisted path. A subsequent
    # save must not alter the copied input; the UTF-8 diagnostic must remain readable.
    Write-Output 'STDL compatibility: snapshot at launch and UTF-8 diagnostics.'
    $snapshotBuilder = New-GatedCompatBuilder $root $newBuilder 'Snapshot SDK'
    $release = Join-Path (Split-Path -Parent $snapshotBuilder) 'release'
    $originalLua = [IO.File]::ReadAllText($lua)
    try {
        [IO.File]::WriteAllText($settingsPath, $snapshotBuilder)
        [IO.File]::WriteAllText($lua, $originalLua + "`n-- launch snapshot marker")
        $sources.SelectedItem = $sources.FindName('ValidationTab')
        Click-ModelingButton $check
        # Change the file immediately after launch, not after the worker starts.
        # This still detects a snapshot captured too late on the background thread.
        [IO.File]::WriteAllText($lua, $originalLua + "`n-- saved after launch")
        $running = Wait-CompatProbeStarted $editor $snapshotBuilder
        try {
            Assert (-not $running.HasExited) 'The snapshot compatibility probe did not wait for release.'
            [IO.File]::WriteAllText($release, 'continue')
        } finally { $running.Dispose() }
        Wait-StdlValidation $view
        Assert ($view.FindName('ExitCodeText').Text -eq '1' -and
            $view.FindName('ResultText').Text.Contains('Ошибка совместимого сборщика: исходный снимок') -and
            -not $view.FindName('ResultText').Text.Contains('изменённый снимок')) "Snapshot or UTF-8 regression: $($view.FindName('ResultText').Text)"
    } finally {
        if (-not [IO.File]::Exists($release)) { [IO.File]::WriteAllText($release, 'continue') }
        [IO.File]::WriteAllText($lua, $originalLua)
        [IO.File]::WriteAllText($settingsPath, $updatedBuilder)
    }

    Write-Output 'STDL compatibility: replaced executable must be checked before passing template files.'
    $backup = $updatedBuilder + '.backup'
    Copy-Item -LiteralPath $updatedBuilder -Destination $backup
    $export = $editor.FindName('ExportRstButton')
    $target = Join-Path $root 'incompatible.rst'
    try {
        # Old proof is in memory; overwrite the same existing path with an executable that cannot run.
        [IO.File]::WriteAllText($updatedBuilder, 'not an executable')
        $sources.SelectedItem = $sources.FindName('ValidationTab')
        Click-ModelingButton $check
        Wait-StdlValidation $view
        Assert ($view.FindName('StatusText').Text -ceq 'Проверку выполнить не удалось' -and
            $view.FindName('ExitCodeText').Text -eq '—') 'Replaced RstBuilder was not rejected by validation.'

        $choice = { param($dialog) $dialog.FileName = $target; return $true }.GetNewClosure()
        Invoke-StdlExportChoice $editor $choice
        Wait-StdlValidation $view
        Assert ($view.FindName('StatusText').Text -ceq 'Экспорт не выполнен' -and
            -not (Test-Path -LiteralPath $target)) 'Replaced RstBuilder was not rejected by export.'
        Assert ([IO.File]::ReadAllText($settingsPath) -ceq $updatedBuilder) 'Failed recheck lost the stored path.'
    } finally {
        Copy-Item -LiteralPath $backup -Destination $updatedBuilder -Force
        Remove-Item -LiteralPath $backup
    }
}
