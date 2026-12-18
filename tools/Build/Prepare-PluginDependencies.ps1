#requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [string]$SdkDirectory,
    [switch]$Reuse
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -ne 'Desktop' -or -not [Environment]::Is64BitProcess) {
    throw 'Run this script with 64-bit Windows PowerShell 5.1 (powershell.exe).'
}

$tools = Split-Path -Parent $PSScriptRoot
$required = @('Renga.NET.PluginUtility.dll', 'Interop.Renga.dll', 'Renga.WPF.Styles.dll')
$stamp = Join-Path $Destination 'plugin-dependencies.json'
$inputs = @($PSCommandPath, "$tools/Prepare-RengaRuntime.ps1", "$tools/Setup/InteropImporter.cs", "$PSScriptRoot/RengaSdkPins.txt")
function Get-DependencyHash([string]$Path) {
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
}

# The locally recorded hashes belong to outputs generated from pinned upstream inputs.
# A changed verifier/importer, missing file or modified dependency invalidates the cache.
$recipe = ($inputs | ForEach-Object { Get-DependencyHash $_ }) -join ':'
if ($Reuse -and -not $SdkDirectory -and (Test-Path -LiteralPath $stamp -PathType Leaf)) {
    try {
        $manifest = Get-Content -LiteralPath $stamp -Raw | ConvertFrom-Json
        $matchesCache = $null -ne $manifest -and $manifest.recipe -eq $recipe
        foreach ($name in $required) {
            $file = Join-Path $Destination $name
            $matchesCache = $matchesCache -and (Test-Path -LiteralPath $file -PathType Leaf) -and
                ($manifest.files.$name -eq (Get-DependencyHash $file))
        }
        if ($matchesCache) {
            Write-Output 'Renga dependencies: verified cache hit; SDK download, COM import and styles download skipped.'
            return
        }
    } catch {
        Write-Verbose "Dependency cache cannot be read; preparing again: $_"
    }
}

[IO.Directory]::CreateDirectory($Destination) | Out-Null
if (Test-Path -LiteralPath $stamp) { Remove-Item -LiteralPath $stamp -Force }
$work = Join-Path $Destination ([guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($work) | Out-Null
try {
    & "$tools/Prepare-RengaRuntime.ps1" -Destination $work -SdkDirectory $SdkDirectory

    $stylesZip = Join-Path $work 'Renga.WPF.Styles.zip'
    $stylesUrl = 'https://github.com/RengaSoftware/RengaWpfStyles/releases/download/v1.0.0.0/Relnga.WPF.Styles.zip'
    Invoke-WebRequest $stylesUrl -UseBasicParsing -OutFile $stylesZip
    if ((Get-FileHash $stylesZip -Algorithm SHA256).Hash -ne 'cd3bbf049ad32599b9b016d6e45d7cad4d0dc61c8ecbdc32d73dbca24ed643fa') {
        throw 'Unexpected Renga.WPF.Styles v1.0.0.0 archive.'
    }
    $archive = [IO.Compression.ZipFile]::OpenRead($stylesZip)
    try {
        [IO.Compression.ZipFileExtensions]::ExtractToFile($archive.GetEntry('Renga.WPF.Styles.dll'), (Join-Path $work 'Renga.WPF.Styles.dll'), $true)
    } finally {
        $archive.Dispose()
    }

    $hashes = @{}
    foreach ($name in $required) { $hashes[$name] = Get-DependencyHash (Join-Path $work $name) }
    Get-ChildItem -LiteralPath $work -File -Filter '*.dll' | Copy-Item -Destination $Destination -Force
    @{ recipe = $recipe; files = $hashes } | ConvertTo-Json | Set-Content -LiteralPath $stamp -Encoding UTF8
    Write-Output 'Renga dependencies: prepared from verified inputs.'
} finally {
    Remove-Item -LiteralPath $work -Recurse -Force
}
