#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ReportDirectory)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../Stdl/Test-StdlValidation.ps1"
$report = (Resolve-Path -LiteralPath $ReportDirectory).Path
$work = Join-Path ([IO.Path]::GetTempPath()) ('LCE-D01-STDL-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($work) | Out-Null
try {
    $builder = Get-TestRstBuilder $work
    foreach ($case in Get-ChildItem -LiteralPath $report -Directory) {
        $json = Join-Path $case.FullName 'parameters.json'
        $lua = Join-Path $case.FullName 'script.lua'
        if (-not (Test-Path -LiteralPath $json) -or -not (Test-Path -LiteralPath $lua)) { continue }
        $rst = Join-Path $case.FullName "$($case.Name).rst"
        if (Test-Path -LiteralPath $rst) { throw "Unexpected existing RST: $rst" }
        $stdout = Join-Path $case.FullName 'rstbuilder.stdout.txt'
        $stderr = Join-Path $case.FullName 'rstbuilder.stderr.txt'
        $arguments = '"{0}" "{1}" -s 4.4 -o "{2}"' -f $json, $lua, $rst
        $process = Start-Process -FilePath $builder -ArgumentList $arguments -RedirectStandardOutput $stdout -RedirectStandardError $stderr -NoNewWindow -PassThru
        try {
            if (-not $process.WaitForExit(30000)) { $process.Kill(); $process.WaitForExit(); throw "RstBuilder timed out: $($case.Name)" }
            $code = $process.ExitCode
        } finally { $process.Dispose() }
        $created = (Test-Path -LiteralPath $rst -PathType Leaf) -and (Get-Item -LiteralPath $rst).Length -gt 0
        # Empty geometry is a separate observation; a rejection is not a valid RST.
        $emptyCase = $case.Name -in @('05-contact','06-separated')
        if ($code -ne 0 -or -not $created) {
            if (Test-Path -LiteralPath $rst) { Remove-Item -LiteralPath $rst -Force }
            if (-not $emptyCase) { throw "RstBuilder did not compile $($case.Name) (exit $code). See diagnostics." }
        }
        "RstBuilder 4.4: case=$($case.Name); exit=$code; RST=$($code -eq 0 -and $created)" | Add-Content -LiteralPath (Join-Path $report 'rstbuilder-results.txt') -Encoding UTF8
        Write-Output "RstBuilder: $($case.Name), exit $code; RST=$($code -eq 0 -and $created)"
    }
} finally { Remove-Item -LiteralPath $work -Recurse -Force }
