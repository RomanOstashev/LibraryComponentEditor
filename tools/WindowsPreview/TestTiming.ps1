# Stable, machine-readable timings without copying test stdout into the summary.
function Measure-LceTestStep([string]$Name, [scriptblock]$Action) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $status = 'Failed'
    try {
        & $Action
        $status = 'Passed'
    } finally {
        $duration = $clock.Elapsed.TotalSeconds.ToString('F3', [Globalization.CultureInfo]::InvariantCulture)
        # Direct console output preserves the return value of measured functions.
        [Console]::WriteLine("LCE_TIMING|$Name|$status|$duration")
    }
}

function Read-LceTestTimings([string]$Output) {
    foreach ($line in ($Output -split '\r?\n')) {
        if ($line -cmatch '^LCE_TIMING\|([A-Za-z0-9._ -]{1,60})\|(Passed|Failed)\|([0-9]{1,4}\.[0-9]{3})$') {
            [pscustomobject]@{
                Name = $Matches[1]
                Status = $Matches[2]
                Seconds = [double]::Parse($Matches[3], [Globalization.CultureInfo]::InvariantCulture)
            }
        }
    }
}
