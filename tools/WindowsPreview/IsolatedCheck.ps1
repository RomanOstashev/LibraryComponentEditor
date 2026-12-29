# Runs each Windows preview group in its own process and sanitizes failed-check diagnostics.
. "$PSScriptRoot/TestTiming.ps1"
function Protect-Diagnostic([string]$Line, [string]$Work, [string]$Plugin, [string]$Tools) {
    $labels = [ordered]@{
        '<fixture>' = $Work
        '<plugin>' = $Plugin
        '<tools>' = $Tools
        '<workspace>' = $env:GITHUB_WORKSPACE
        '<runner-temp>' = $env:RUNNER_TEMP
        '<home>' = $env:USERPROFILE
    }
    foreach ($entry in $labels.GetEnumerator()) {
        if ($entry.Value) { $Line = $Line -replace [regex]::Escape($entry.Value), $entry.Key }
    }
    return $Line -replace '(?i)(?:[A-Z]:[\\/]|\\\\)[^''"<>|]+?(?=:\s*line\s+\d+|:\d+|[''"<>|\r\n]|$)', '<path>'
}

function Read-DiagnosticLines($Stream, [string]$Work, [string]$Plugin, [string]$Tools) {
    if ($Stream.Wait(1000)) {
        $Stream.Result -split '\r?\n' | ForEach-Object {
            Protect-Diagnostic ($_ -replace '\x1b\[[0-9;]*m', '') $Work $Plugin $Tools
        }
    }
}

function Invoke-IsolatedCheck($Check, [string]$Plugin, [string]$Tools, [string]$ReportDirectory) {
    $powershell = Join-Path $PSHOME 'powershell.exe'
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $work = Join-Path ([IO.Path]::GetTempPath()) ("LCE-preview-" + [guid]::NewGuid().ToString('N'))
    $result = [pscustomobject]@{ Name = $Check.Name; Status = 'Failed'; Seconds = 0.0; Diagnostic = ''; Timings = @() }
    $lines = @()
    try {
        $temp = Join-Path $work 'fixture'
        [IO.Directory]::CreateDirectory($temp) | Out-Null
        $command = '-NoProfile -STA -OutputFormat Text -File "{0}" -PluginDirectory "{1}"' -f $Check.Script, $Plugin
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

            if ($stdout.Wait(1000)) {
                $result.Timings = @(Read-LceTestTimings $stdout.Result | Select-Object -First 100)
            }

            if ($result.Status -eq 'Failed') {
                # Only synthetic fixtures and executable output are collected, never template files.
                $errors = @(Read-DiagnosticLines $stderr $work $Plugin $Tools)
                $lines = @($errors; Read-DiagnosticLines $stdout $work $Plugin $Tools)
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
        if (-not $result.Diagnostic) { $result.Diagnostic = Protect-Diagnostic $_.Exception.Message $work $Plugin $Tools }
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
