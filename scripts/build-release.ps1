<#
.SYNOPSIS
  Builds, tests, and packages a local SPT 5.0.x release zip (Server + Client)
  for Realistic Bots. On GitHub, pushing tag `vX.Y.Z` automatically runs the
  full cloud build, xUnit tests, VirusTotal scan, and GitHub Release workflow.

.EXAMPLE
  .\scripts\build-release.ps1 -Version 2.2.2 -SptPath "<path-to-SPT>"
#>
param(
  [Parameter(Mandatory = $true)]
  [string]$Version,

  [string]$SptPath = $env:SptPath
)

$ErrorActionPreference = "Stop"
$Version = $Version.TrimStart("v")

if (-not $SptPath) {
  throw "Provide -SptPath '<path-to-SPT-install>' (with BepInEx\plugins\DrakiaXYZ-BigBrain.dll) or set the SptPath environment variable."
}

$repoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot
try {
  Write-Host "=== Building & Testing RealisticBots.Server ($Version) ==="
  dotnet build src\RealisticBots.Server\RealisticBots.Server.csproj -c Release -p:Version="$Version"
  if ($LASTEXITCODE -ne 0) { throw "Server build failed." }

  dotnet test tests\RealisticBots.Server.Tests\RealisticBots.Server.Tests.csproj -c Release
  if ($LASTEXITCODE -ne 0) { throw "Server tests failed." }

  Write-Host "=== Building RealisticBots.Client ($Version) ==="
  dotnet build src\RealisticBots.Client\RealisticBots.Client.csproj -c Release -p:SptPath="$SptPath" -p:Version="$Version"
  if ($LASTEXITCODE -ne 0) { throw "Client build failed." }

  $distDir = Join-Path $repoRoot "dist-release"
  $stageDir = Join-Path $distDir "stage"
  Remove-Item -Recurse -Force $stageDir -ErrorAction SilentlyContinue
  New-Item -ItemType Directory -Force -Path $distDir | Out-Null

  $srvStage = Join-Path $stageDir "SPT_Runtime\user\mods\RealisticBots.Server"
  $cliStage = Join-Path $stageDir "BepInEx\plugins\RealisticBots.Client"
  New-Item -ItemType Directory -Force -Path $srvStage, $cliStage | Out-Null

  Copy-Item "src\RealisticBots.Server\bin\Release\RealisticBots.Server\RealisticBots.Server.dll" $srvStage
  Copy-Item "src\RealisticBots.Server\config.json" $srvStage
  Copy-Item "src\RealisticBots.Server\pmc_archetypes.json" $srvStage
  Copy-Item "src\RealisticBots.Server\boss_archetypes.json" $srvStage
  Copy-Item "src\RealisticBots.Client\bin\Release\RealisticBots.Client\RealisticBots.Client.dll" $cliStage

  $zipName = "RealisticBots_${Version}.zip"
  $zipPath = Join-Path $distDir $zipName
  Remove-Item -Force $zipPath -ErrorAction SilentlyContinue
  Compress-Archive -Path "$stageDir\*" -DestinationPath $zipPath -Force
  Remove-Item -Recurse -Force $stageDir

  $hash = (Get-FileHash $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
  $sumsPath = Join-Path $distDir "SHA256SUMS.txt"
  "$hash  $zipName" | Out-File -FilePath $sumsPath -Encoding ascii -NoNewline

  Write-Host ""
  Write-Host "Package ready:"
  Write-Host "  ZIP:    $zipPath"
  Write-Host "  SHA256: $hash"
  Write-Host "  VT URL: https://www.virustotal.com/gui/file/$hash"
} finally {
  Pop-Location
}
