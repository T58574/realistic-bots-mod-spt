# Forge Version Publisher (Realistic Bots)

Standalone helper script for publishing a **GitHub Release** of Realistic Bots to [The Forge](https://sp-mod.com/mod/3754/realistic-bots#versions).

## Workflow Overview
1. **Tag & push a release** (e.g. `git tag -a v2.2.2 -m "Release v2.2.2" && git push origin v2.2.2`):
   - `.github/workflows/release.yml` automatically builds **both** `RealisticBots.Server` and `RealisticBots.Client` (SPT `5.0.0` / IL2CPP), runs all xUnit tests, packages `RealisticBots_<version>.zip` + `SHA256SUMS.txt`, scans the archive via **VirusTotal v3**, and publishes the GitHub Release.
   - For local offline packaging, run `.\scripts\build-release.ps1 -Version 2.2.2 -SptPath "<path-to-SPT>"`.

2. **Publish version to The Forge:**
   ```powershell
   # Interactive (fills everything, waits for Enter before clicking "Create Version")
   .\scripts\publish-forge.cmd --version 2.2.2 --wait

   # Auto-submit once CI VirusTotal scan finishes
   .\scripts\publish-forge.cmd --version 2.2.2 --wait --submit

   # Preview filled form without submitting
   .\scripts\publish-forge.cmd --version 2.2.2 --dry-run
   ```

Default Forge target is mod `#3754` (`realistic-bots`), SPT constraint `~5.0.0`, dependency `DrakiaXYZ-BigBrain ~2.0.0` (overrideable via `--mod-id`, `--mod-slug`, `--spt`, or `FORGE_MOD_ID`).

## Privacy & Security
- Stores Forge login session cookies only in your OS local app data folder (outside git).
- Never stores passwords or API keys in the repository.
- Uses `playwright-core` with your existing Edge or Chrome install.
