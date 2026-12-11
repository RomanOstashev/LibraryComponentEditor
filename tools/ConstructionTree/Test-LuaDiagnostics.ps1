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
try {
    $message = $check.Invoke($diagnostics, @("-- comment`r`nlocal x = )"))
    if ($message -notmatch ' 2:') {
        throw "Expected a Lua diagnostic on line 2. Got: $message"
    }

    $message = $check.Invoke($diagnostics, @('local x <const> = 1'))
    if ($null -ne $message) {
        throw "Valid Lua inherited a diagnostic or could not be parsed: $message"
    }
}
finally {
    ([IDisposable]$diagnostics).Dispose()
}
Write-Output 'Lua diagnostics work when the host loads the plug-in without an assembly context.'
