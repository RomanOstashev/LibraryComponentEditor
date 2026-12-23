#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ReportDirectory)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../Stdl/Test-StdlValidation.ps1"

function Invoke-ComparisonBuilder([string]$Builder, [string]$CaseDirectory, [string]$RstPath) {
    $json = Join-Path $CaseDirectory 'parameters.json'
    $lua = Join-Path $CaseDirectory 'script.lua'
    # Keep a process handle and read raw output concurrently, like RstBuilderProcess.
    # Start-Process -PassThru without -Wait loses the exit code for fast exits on PS 5.1.
    $start = New-Object Diagnostics.ProcessStartInfo
    $start.FileName = $Builder
    $start.Arguments = '"{0}" "{1}" -s 4.4 -o "{2}"' -f $json, $lua, $RstPath
    $start.WorkingDirectory = $CaseDirectory
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $process = [Diagnostics.Process]::Start($start)
    $outFile = $null
    $errFile = $null
    try {
        $outFile = [IO.File]::Create((Join-Path $CaseDirectory 'rstbuilder.stdout.txt'))
        $errFile = [IO.File]::Create((Join-Path $CaseDirectory 'rstbuilder.stderr.txt'))
        $outTask = $process.StandardOutput.BaseStream.CopyToAsync($outFile)
        $errTask = $process.StandardError.BaseStream.CopyToAsync($errFile)
        if (-not $process.WaitForExit(30000)) { throw "RstBuilder timed out: $CaseDirectory" }
        if (-not [Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]@($outTask, $errTask), 2000)) {
            throw "RstBuilder output did not complete: $CaseDirectory"
        }
        $code = $process.ExitCode
        if ($null -eq $code) { throw 'RstBuilder exit code unavailable.' }
        return $code
    } finally {
        try {
            if (-not $process.HasExited) { $process.Kill(); [void]$process.WaitForExit(2000) }
        } finally {
            if ($outFile) { $outFile.Dispose() }
            if ($errFile) { $errFile.Dispose() }
            $process.Dispose()
        }
    }
}

$report = (Resolve-Path -LiteralPath $ReportDirectory).Path
# Independent fixture inventory: omitting a pair must fail CI, not silently reduce coverage.
$cases = @('02-overlap','03-union','04-subtract','05-contact','06-separated',
    '08-cylinder-100','09-rotated-prism-100','08-cylinder-120','09-rotated-prism-120')
$resultsPath = Join-Path $report 'rstbuilder-results.txt'
if (Test-Path -LiteralPath $resultsPath) { throw "Choose a fresh report: $resultsPath" }
foreach ($name in $cases) {
    $path = Join-Path $report $name
    foreach ($source in @('parameters.json','script.lua')) {
        if (-not (Test-Path -LiteralPath (Join-Path $path $source) -PathType Leaf)) {
            throw "Missing comparison fixture: $name/$source"
        }
    }
    if (Test-Path -LiteralPath (Join-Path $path "$name.rst")) { throw "Unexpected existing RST: $name" }
}

$work = Join-Path ([IO.Path]::GetTempPath()) ('LCE-D01-STDL-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($work) | Out-Null
try {
    $builder = Get-TestRstBuilder $work
    foreach ($name in $cases) {
        $path = Join-Path $report $name
        $rst = Join-Path $path "$name.rst"
        $code = Invoke-ComparisonBuilder $builder $path $rst
        $created = (Test-Path -LiteralPath $rst -PathType Leaf) -and (Get-Item -LiteralPath $rst).Length -gt 0
        $success = $code -eq 0 -and $created
        "RstBuilder 4.4: case=$name; exit=$code; RST=$success" | Add-Content -LiteralPath $resultsPath -Encoding UTF8
        Write-Output "RstBuilder: $name, exit $code; RST=$success"
        # Empty geometry must compile too; a rejected RST is not an empty solid.
        if (-not $success) {
            if (Test-Path -LiteralPath $rst) { Remove-Item -LiteralPath $rst -Force }
            throw "RstBuilder did not compile $name (exit $code). See diagnostics."
        }
    }
} finally { Remove-Item -LiteralPath $work -Recurse -Force }
