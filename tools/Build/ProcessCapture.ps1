# Keep the real process handle and capture both streams without decoding.
# Setup and comparison RST tests have different exit-code and timeout contracts.
function Invoke-CapturedProcess(
    [Diagnostics.ProcessStartInfo]$StartInfo,
    [string]$StdoutPath,
    [string]$StderrPath,
    [int]$TimeoutMilliseconds,
    [int]$DrainMilliseconds,
    [string]$Description
) {
    $outFile = $null
    $errFile = $null
    $process = $null
    try {
        $outFile = [IO.File]::Create($StdoutPath)
        $errFile = [IO.File]::Create($StderrPath)
        $process = [Diagnostics.Process]::Start($StartInfo)
        if (-not $process) { throw "$Description did not start." }
        $stdout = $process.StandardOutput.BaseStream.CopyToAsync($outFile)
        $stderr = $process.StandardError.BaseStream.CopyToAsync($errFile)
        $timedOut = -not $process.WaitForExit($TimeoutMilliseconds)
        if ($timedOut) {
            if (-not $process.HasExited) { $process.Kill() }
            if (-not $process.WaitForExit($DrainMilliseconds)) { throw "$Description timed out and did not stop." }
        }
        if (-not [Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]@($stdout, $stderr), $DrainMilliseconds)) {
            throw "$Description did not finish writing its output."
        }
        if ($timedOut) { throw "$Description timed out." }
        $code = $process.ExitCode
        if ($null -eq $code) { throw "$Description exit code unavailable." }
        return $code
    } finally {
        try {
            if ($process) {
                try {
                    if (-not $process.HasExited) {
                        $process.Kill()
                        if (-not $process.WaitForExit($DrainMilliseconds)) { throw "$Description did not stop." }
                    }
                } finally { $process.Dispose() }
            }
        } finally {
            try { if ($outFile) { $outFile.Dispose() } }
            finally { if ($errFile) { $errFile.Dispose() } }
        }
    }
}
