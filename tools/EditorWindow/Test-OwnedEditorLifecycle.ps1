#requires -Version 5.1
param([Parameter(Mandatory)][string]$PluginDirectory, [switch]$CloseBeforeStop)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, System.Windows.Forms
. "$PSScriptRoot/NativeWindow.ps1"
. "$PSScriptRoot/WpfTestHelpers.ps1"
# Run in a fresh process with a WinForms HWND, not after the layout tests have already
# constructed Helix/WPF 3D resources on the caller's dispatcher.
$directory = (Resolve-Path -LiteralPath $PluginDirectory).ProviderPath
[Reflection.Assembly]::LoadFrom((Join-Path $directory 'Renga.WPF.Styles.dll')) | Out-Null
$module = [Reflection.Assembly]::LoadFrom((Join-Path $directory 'LibraryComponentEditor.dll'))
$pluginType = $module.GetType('LibraryComponentEditor.Plugin', $true)
$nativeHost = [Windows.Forms.Form]::new()
$caller = [Windows.Threading.Dispatcher]::FromThread([Threading.Thread]::CurrentThread)
try {
    $handle = $nativeHost.Handle
    # Exercise the production host-to-editor route, including the case where the user
    # closed the LCE window before the native host unloads the plugin.
    $hosted = [Activator]::CreateInstance($pluginType)
    $openHosted = $pluginType.GetMethod('OpenHostedEditor', [Reflection.BindingFlags]'Instance, NonPublic')
    $flags = [Reflection.BindingFlags]'Instance, NonPublic'
    $session = $pluginType.GetField('_editorWindow', $flags).GetValue($hosted)
    $windowField = $session.GetType().GetField('_window', $flags)
    try {
        $openHosted.Invoke($hosted, @($handle))
        $hostedEditor = $windowField.GetValue($session)
        Assert ($null -ne $hostedEditor) 'The production path did not open an editor.'
        $dispatcher = $hostedEditor.Dispatcher
        $thread = $dispatcher.Thread
        Assert ($dispatcher -ne $caller -and $thread.GetApartmentState() -eq 'STA' -and
            $thread.IsAlive) 'LCE did not own a dedicated STA dispatcher.'
        $close = [Delegate]::CreateDelegate([Action], $hostedEditor, $hostedEditor.GetType().GetMethod('Close'))
        $dispatcher.Invoke($close)
        Assert ($null -eq $windowField.GetValue($session) -and -not $dispatcher.HasShutdownStarted) 'The hosted window did not close normally.'
        $openHosted.Invoke($hosted, @($handle))
        $reopened = $windowField.GetValue($session)
        Assert ($null -ne $reopened -and $reopened -ne $hostedEditor -and $reopened.Dispatcher -eq $dispatcher) 'The hosted editor did not reopen.'
        if ($CloseBeforeStop) {
            $close = [Delegate]::CreateDelegate([Action], $reopened, $reopened.GetType().GetMethod('Close'))
            $dispatcher.Invoke($close)
            Assert ($null -eq $windowField.GetValue($session)) 'LCE did not close before host shutdown.'
        }
        [LceTests.NativeWindow]::StopOnWorker($hosted)
        [LceTests.NativeWindow]::StopOnWorker($hosted)
        Assert ($null -eq $windowField.GetValue($session) -and $dispatcher.HasShutdownFinished -and
            -not $thread.IsAlive -and ($null -eq $caller -or -not $caller.HasShutdownStarted)) 'Stop returned before LCE shut down, or touched the host dispatcher.'

    } finally {
        $hosted.Stop()
    }
    Assert ([Windows.Threading.Dispatcher]::FromThread([Threading.Thread]::CurrentThread) -eq $caller) 'LCE installed a dispatcher on the host thread.'
    Write-Output 'The editor dispatcher ended before host shutdown.'
} finally {
    $nativeHost.Dispose()
}
