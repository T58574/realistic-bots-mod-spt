<#
.SYNOPSIS
  Builds, tests, and packages a complete SPT 4.1.x release zip (Server + Client)
  for Realistic Bots, and optionally creates a GitHub Release & triggers VirusTotal CI.

.EXAMPLE
  .\scripts\build-release.ps1 -Version 1.0.0 -SptPath "<path-to-SPT>"
  .\scripts\build-release.ps1 -Version 1.0.0 -SptPath "<path-to-SPT>" -PublishGitHub
#>
param(
  [Parameter(Mandatory = $true)]
  [string]$Version,

  [string]$SptPath = $env:SptPath,

  [switch]$PublishGitHub
)

$ErrorActionPreference = "Stop"
$Version = $Version.TrimStart("v")

if (-not $SptPath) {
  throw "Provide -SptPath '<path-to-SPT-install>' or set the SptPath environment variable."
}

$SptRuntimeDir = Join-Path $SptPath "SPT_Runtime"
if (-not (Test-Path (Join-Path $SptRuntimeDir "SPTarkov.Server.Core.dll"))) {
  throw "SPTarkov.Server.Core.dll not found under $SptRuntimeDir"
}

$repoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot
try {
  Write-Host "=== Building & Testing RealisticBots.Server ($Version) ==="
  dotnet build src\RealisticBots.Server\RealisticBots.Server.csproj -c Release -p:SptRuntimeDir="$SptRuntimeDir" -p:Version="$Version"
  if ($LASTEXITCODE -ne 0) { throw "Server build failed." }

  dotnet test tests\RealisticBots.Server.Tests\RealisticBots.Server.Tests.csproj -c Release -p:SptRuntimeDir="$SptRuntimeDir"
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

  if ($PublishGitHub) {
    $tag = "v$Version"
    Write-Host ""
    Write-Host "=== Uploading $zipName to GitHub Release $tag ==="
    gh release view $tag 2>$null | Out-Null
    if ($LASTEXITCODE -eq 0) {
      gh release upload $tag $zipPath $sumsPath --clobber
    } else {
      gh release create $tag $zipPath $sumsPath --title "Realistic Bots $tag" --notes "Release $tag (pending VirusTotal scan via CI)."
    }
    if ($LASTEXITCODE -ne 0) { throw "gh release upload/create failed." }

    Write-Host "=== Triggering GitHub Actions VirusTotal + Release Notes workflow ==="
    gh workflow run release.yml -f tag="$tag"
    if ($LASTEXITCODE -ne 0) { throw "gh workflow run failed." }
    Write-Host "Done! Run .\scripts\publish-forge.cmd --wait once CI completes."
  }
} finally {
  Pop-Location
}
