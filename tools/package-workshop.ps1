<#
.SYNOPSIS
  Build the mod and fill its Steam Workshop workspace (workshop\BingBongWarning\content\BingBongWarning\) for
  Mega Crit's official uploader (https://github.com/megacrit/sts2-mod-uploader). With -Upload, also runs it.

.EXAMPLE
  .\tools\package-workshop.ps1                                   # stage only, no upload
.EXAMPLE
  .\tools\package-workshop.ps1 -Upload -Uploader "C:\path\to\ModUploader.exe"
#>
param(
    [switch]$Upload,
    # Path to ModUploader.exe. Defaults to tools\sts2-mod-uploader\ModUploader.exe in this repo.
    [string]$Uploader,
    [string]$Sts2Path
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$mods = @('BingBongWarning')

# Release build into dist\ without touching the game's mods folder.
$dotnetArgs = @('build', (Join-Path $root 'BingBongWarning.sln'), '-c', 'Release', '-nologo', '-p:InstallToGame=false')
if ($Sts2Path) { $dotnetArgs += "-p:Sts2Path=$Sts2Path" }
& dotnet @dotnetArgs
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

foreach ($m in $mods) {
    $dist = Join-Path $root "dist\$m"
    $ws = Join-Path $root "workshop\$m"
    $content = Join-Path $ws 'content'
    $target = Join-Path $content $m

    if (Test-Path $content) { Remove-Item $content -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $target | Out-Null
    # Workshop users don't need debug symbols.
    Copy-Item (Join-Path $dist '*') $target -Recurse -Exclude '*.pdb'
    Write-Host "$m -> $target" -ForegroundColor Green

    if (-not (Test-Path (Join-Path $ws 'workshop.json'))) {
        Write-Warning ("$m has no workshop.json yet. Double-click ModUploader.exe once: it creates a NewModWorkspace " +
            "folder. Copy NewModWorkspace\workshop.json into $ws and fill it in (text in $ws\description.txt).")
        continue
    }

    if ($Upload) {
        if (-not $Uploader) { $Uploader = Join-Path $root 'tools\sts2-mod-uploader\ModUploader.exe' }
        if (-not (Test-Path $Uploader)) { throw "ModUploader.exe not found at '$Uploader'. Pass -Uploader <path>." }
        Push-Location (Split-Path -Parent $Uploader)
        try {
            & $Uploader upload -w $ws
            if ($LASTEXITCODE -ne 0) { throw "Upload of $m failed; see mod-uploader.log next to ModUploader.exe." }
        }
        finally { Pop-Location }
        Write-Host "$m uploaded. Keep $ws\mod_id.txt: later uploads update the same Workshop item." -ForegroundColor Green
    }
}
