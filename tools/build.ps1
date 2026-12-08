<#
.SYNOPSIS
  Build the mod and install it into <game>\mods\.

.EXAMPLE
  .\tools\build.ps1
.EXAMPLE
  .\tools\build.ps1 -Configuration Debug
.EXAMPLE
  .\tools\build.ps1 -NoInstall          # build into dist\ only
#>
param(
    [ValidateSet('Release', 'Debug')]
    [string]$Configuration = 'Release',
    [switch]$NoInstall,
    [string]$Sts2Path
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

if (-not $NoInstall -and (Get-Process -Name 'SlayTheSpire2' -ErrorAction SilentlyContinue)) {
    Write-Warning 'Slay the Spire 2 is running. Close it first: the game locks the mod DLLs.'
    exit 1
}

$dotnetArgs = @('build', (Join-Path $root 'BingBongWarning.sln'), '-c', $Configuration, '-nologo')
if ($NoInstall) { $dotnetArgs += '-p:InstallToGame=false' }
if ($Sts2Path)  { $dotnetArgs += "-p:Sts2Path=$Sts2Path" }

& dotnet @dotnetArgs
exit $LASTEXITCODE
