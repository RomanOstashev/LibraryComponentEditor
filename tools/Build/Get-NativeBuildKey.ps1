#requires -Version 5.1
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/NativeCache.ps1"
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Get-NativeRecipeHash $repo (Get-NativeToolchain).Identity
