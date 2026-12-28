# Forge version publisher

Uploads a GitHub Release of Realistic Bots to [The Forge](https://sp-mod.com/mod/3754/realistic-bots#versions).

## Workflow

1. Tag and push a release (for example, `git tag -a v2.2.2 -m "Release v2.2.2" && git push origin v2.2.2`).
   - `.github/workflows/release.yml` builds `RealisticBots.Server` and `RealisticBots.Client` (SPT `5.0.0` / IL2CPP), runs xUnit tests, packs `RealisticBots_<version>.zip` and `SHA256SUMS.txt`, scans via VirusTotal v3, and publishes the GitHub Release.
   - Local packaging: `.\scripts\build-release.ps1 -Version 2.2.2 -SptPath "<path-to-SPT>"`.

2. Upload to The Forge:
   ```powershell
   # Interactive (fills form, waits for Enter before submitting)
   .\scripts\publish-forge.cmd --version 2.2.2 --wait

   # Submit automatically after the VirusTotal scan finishes
   .\scripts\publish-forge.cmd --version 2.2.2 --wait --submit

   # Fill form without submitting
   .\scripts\publish-forge.cmd --version 2.2.2 --dry-run
   ```

Default target is mod `#3754` (`realistic-bots`), SPT constraint `~5.0.0`, dependency `DrakiaXYZ-BigBrain ~2.0.0`. Override with `--mod-id`, `--mod-slug`, `--spt`, or `FORGE_MOD_ID`.

## Session storage

Uses `playwright-core` with your local Edge or Chrome install. Forge cookies stay in the OS local app data folder outside git; no passwords or API keys are stored in this repo.
