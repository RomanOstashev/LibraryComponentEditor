#requires -Version 5.1
param([Parameter(Mandatory)][string]$PluginDirectory)
$ErrorActionPreference = 'Stop'

# The host can load the plug-in assembly without a load context, outside its application base.
$directory = (Resolve-Path -LiteralPath $PluginDirectory).ProviderPath
$plugin = Join-Path $directory 'LibraryComponentEditor.dll'
$assembly = [Reflection.Assembly]::LoadFile($plugin)
$type = $assembly.GetType('LibraryComponentEditor.ConstructionTree.Lua.LuaDiagnostics', $true)
$diagnostics = [Activator]::CreateInstance($type, $true)
$check = $type.GetMethod('Check', [Reflection.BindingFlags]'Instance, NonPublic')
$workerField = $type.GetField('_worker', [Reflection.BindingFlags]'Instance, NonPublic')
$workerId = $null
try {
    $message = $check.Invoke($diagnostics, @("-- comment`r`nlocal x = )"))
    if ($message -notmatch ' 2:') {
        throw "Expected a Lua diagnostic on line 2. Got: $message"
    }

    $message = $check.Invoke($diagnostics, @('local x <const> = 1'))
    if ($null -ne $message) {
        throw "Valid Lua inherited a diagnostic or could not be parsed: $message"
    }

    $worker = $workerField.GetValue($diagnostics)
    if ($worker.Id -eq $PID -or @([AppDomain]::CurrentDomain.GetAssemblies() |
            Where-Object { $_.GetName().Name -like 'Loretta*' }).Count -ne 0) {
        throw 'Lua parsing ran inside the host process.'
    }
    $worker.Kill()
    if (-not $worker.WaitForExit(5000)) { throw 'The parser did not exit.' }
    $message = $check.Invoke($diagnostics, @('local width = 200'))
    $workerId = $workerField.GetValue($diagnostics).Id
    if ($null -ne $message) { throw "Restarting the parser failed: $message" }
}
finally {
    ([IDisposable]$diagnostics).Dispose()
}
if (Get-Process -Id $workerId -ErrorAction SilentlyContinue) { throw 'The parser survived closing Lua diagnostics.' }
Write-Output 'Lua diagnostics run outside the host and stop when the editor closes.'
