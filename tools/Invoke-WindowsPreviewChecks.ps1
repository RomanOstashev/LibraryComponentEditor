#requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PluginDirectory,
    [Parameter(Mandatory)][string]$ReportDirectory
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -ne 'Desktop' -or -not [Environment]::Is64BitProcess) {
    throw 'Run this script with 64-bit Windows PowerShell 5.1 (powershell.exe).'
}

$plugin = (Resolve-Path -LiteralPath $PluginDirectory).ProviderPath
[IO.Directory]::CreateDirectory($ReportDirectory) | Out-Null

. "$PSScriptRoot/WindowsPreview/IsolatedCheck.ps1"

function ConvertTo-SummaryCell([string]$Text) {
    return $Text.Replace('&', '&amp;').Replace('<', '&lt;').Replace('>', '&gt;').Replace('|', '&#124;')
}

$windowChecks = Join-Path $PSScriptRoot 'Test-EditorWindow.ps1'
$checks = @(
    @{ Name = 'IconResources'; Script = (Join-Path $PSScriptRoot 'Test-IconResources.ps1'); Seconds = 45 }
    foreach ($scenario in 'Formulas', 'Modeling', 'Placement', 'Transforms') {
        @{ Name = $scenario; Script = $windowChecks; Scenario = $scenario; Seconds = 90 }
    }
    # Lifecycle, metadata, source/port editor, construction tree and Lua diagnostics.
    @{ Name = 'Regression'; Script = $windowChecks; Scenario = 'Regression'; Seconds = 165 }
)

$results = @(foreach ($check in $checks) { Invoke-IsolatedCheck $check $plugin $PSScriptRoot $ReportDirectory })
$table = @(
    '### Windows Preview'
    ''
    'Shared preparation: build and test installation passed.'
    ''
    '| Group | Status | Duration | First diagnostic |'
    '| --- | --- | ---: | --- |'
    foreach ($result in $results) {
        $diagnostic = $result.Diagnostic
        if ($diagnostic.Length -gt 300) { $diagnostic = $diagnostic.Substring(0, 297) + '...' }
        '| {0} | {1} | {2:N1} s | {3} |' -f $result.Name, $result.Status, $result.Seconds, (ConvertTo-SummaryCell $diagnostic)
    }
    $regression = $results | Where-Object Name -eq 'Regression'
    if ($regression.Timings.Count -gt 0) {
        ''
        '### Regression details'
        ''
        'Nested timings are included in their parent scenario; do not sum them.'
        ''
        '| Scenario | Status | Duration |'
        '| --- | --- | ---: |'
        foreach ($timing in $regression.Timings) {
            '| {0} | {1} | {2:N2} s |' -f (ConvertTo-SummaryCell $timing.Name), $timing.Status, $timing.Seconds
        }
    }
)
$table | Write-Output
$table | Set-Content -LiteralPath (Join-Path $ReportDirectory 'summary.md') -Encoding UTF8
if ($env:GITHUB_STEP_SUMMARY) { $table | Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Encoding UTF8 }
$failed = @($results | Where-Object Status -eq 'Failed')
if ($failed.Count -gt 0) { throw ('Required Windows checks failed: ' + ($failed.Name -join ', ')) }
