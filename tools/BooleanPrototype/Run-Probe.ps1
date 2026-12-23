#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][string]$RuntimeDirectory, [Parameter(Mandatory)][string]$ReportDirectory)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -ne 'Desktop' -or -not [Environment]::Is64BitProcess -or [Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') {
    throw 'Use x64 powershell.exe -STA.'
}
if (Test-Path -LiteralPath $ReportDirectory) { throw 'Choose a new report directory.' }
foreach ($name in @('Renga.NET.PluginUtility.dll','Interop.Renga.dll')) {
    [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath (Join-Path $RuntimeDirectory $name)).Path) | Out-Null
}
[Reflection.Assembly]::LoadFrom((Join-Path $PSScriptRoot 'HelixToolkit.Wpf.dll')) | Out-Null
[Reflection.Assembly]::LoadFrom((Join-Path $PSScriptRoot 'LceBooleanPrototype.dll')) | Out-Null
$path = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ReportDirectory)
if (-not [LceBooleanPrototype.ProbeRunner]::Run($path)) { throw "Probe failed. See $path/report.html." }
Write-Output "Probe passed. Report: $path/report.html"
