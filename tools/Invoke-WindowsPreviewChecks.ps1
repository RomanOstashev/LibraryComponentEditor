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
$powershell = Join-Path $PSHOME 'powershell.exe'

function Protect-Diagnostic([string]$Line, [string]$Work) {
    $labels = [ordered]@{
        '<fixture>' = $Work
        '<plugin>' = $plugin
        '<tools>' = $PSScriptRoot
        '<workspace>' = $env:GITHUB_WORKSPACE
        '<runner-temp>' = $env:RUNNER_TEMP
        '<home>' = $env:USERPROFILE
    }
    foreach ($entry in $labels.GetEnumerator()) {
        if ($entry.Value) { $Line = $Line -replace [regex]::Escape($entry.Value), $entry.Key }
    }
    return $Line -replace '(?i)(?:[A-Z]:[\\/]|\\\\)[^''"<>|]+?(?=:\s*line\s+\d+|:\d+|[''"<>|\r\n]|$)', '<path>'
}

function Invoke-IsolatedCheck($Check) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $work = Join-Path ([IO.Path]::GetTempPath()) ("LCE-preview-" + [guid]::NewGuid().ToString('N'))
    $result = [pscustomobject]@{ Name = $Check.Name; Status = 'Failed'; Seconds = 0.0; Diagnostic = '' }
    $lines = @()
    try {
        $temp = Join-Path $work 'fixture'
        [IO.Directory]::CreateDirectory($temp) | Out-Null
        $command = '-NoProfile -STA -OutputFormat Text -File "{0}" -PluginDirectory "{1}"' -f $Check.Script, $plugin
        if ($Check.Scenario) { $command += ' -Scenario ' + $Check.Scenario }
        $start = New-Object Diagnostics.ProcessStartInfo
        $start.FileName = $powershell
        $start.Arguments = $command
        $start.UseShellExecute = $false
        $start.RedirectStandardOutput = $true
        $start.RedirectStandardError = $true
        $start.EnvironmentVariables['TEMP'] = $temp
        $start.EnvironmentVariables['TMP'] = $temp
        $process = [Diagnostics.Process]::Start($start)
        try {
            # Drain both pipes while the process runs, and read its actual exit code.
            $stdout = $process.StandardOutput.ReadToEndAsync()
            $stderr = $process.StandardError.ReadToEndAsync()
            if (-not $process.WaitForExit($Check.Seconds * 1000)) {
                $result.Diagnostic = "Timed out after $($Check.Seconds)s."
                $taskkill = Join-Path $env:SystemRoot 'System32\taskkill.exe'
                & $taskkill /PID $process.Id /T /F | Out-Null
                [void]$process.WaitForExit(5000)
            } elseif ($process.ExitCode -eq 0) {
                $result.Status = 'Passed'
            } else {
                $result.Diagnostic = "PowerShell exited with code $($process.ExitCode)."
            }

            if ($result.Status -eq 'Failed') {
                # Only synthetic fixtures and executable output are collected, never template files.
                $errors = @(if ($stderr.Wait(1000)) {
                    $stderr.Result -split '\r?\n' | ForEach-Object {
                        Protect-Diagnostic ($_ -replace '\x1b\[[0-9;]*m', '') $work
                    }
                })
                $lines = @($errors; if ($stdout.Wait(1000)) {
                    $stdout.Result -split '\r?\n' | ForEach-Object {
                        Protect-Diagnostic ($_ -replace '\x1b\[[0-9;]*m', '') $work
                    }
                })
                if ($result.Diagnostic -notlike 'Timed out*') {
                    $firstError = $errors | Where-Object {
                        $_ -and $_ -notmatch '^\s*(At |[+]|FullyQualifiedErrorId|#< CLIXML|---|at )'
                    } | Select-Object -First 1
                    if ($firstError) { $result.Diagnostic = $firstError.Trim() }
                }
            }
        } finally {
            $process.Dispose()
        }
    } catch {
        $result.Status = 'Failed'
        if (-not $result.Diagnostic) { $result.Diagnostic = Protect-Diagnostic $_.Exception.Message $work }
    } finally {
        try {
            if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
        } catch {
            if ($result.Status -eq 'Passed') { $result.Diagnostic = 'Could not clean the isolated fixture.' }
            $result.Status = 'Failed'
            $lines += 'Could not clean the isolated fixture.'
        }
    }
    $result.Seconds = $timer.Elapsed.TotalSeconds
    if ($result.Status -eq 'Failed') {
        @(
            ('Group: {0}' -f $result.Name)
            ('Duration: {0:N1}s' -f $result.Seconds)
            ('Diagnostic: {0}' -f $result.Diagnostic)
            ''
            $lines
        ) | Set-Content -LiteralPath (Join-Path $ReportDirectory ($result.Name + '.txt')) -Encoding UTF8
    }
    return $result
}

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

$results = @(foreach ($check in $checks) { Invoke-IsolatedCheck $check })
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
)
$table | Write-Output
$table | Set-Content -LiteralPath (Join-Path $ReportDirectory 'summary.md') -Encoding UTF8
if ($env:GITHUB_STEP_SUMMARY) { $table | Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Encoding UTF8 }
$failed = @($results | Where-Object Status -eq 'Failed')
if ($failed.Count -gt 0) { throw ('Required Windows checks failed: ' + ($failed.Name -join ', ')) }
