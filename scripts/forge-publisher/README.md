# Forge Version Publisher (Realistic Bots)

Standalone helper script for publishing a new **GitHub Release** of Realistic Bots to [The Forge](https://sp-mod.com/mod/3754/realistic-bots#versions).

## Workflow Overview
1. **Build & upload release archive locally** (includes both `RealisticBots.Server.dll` and `RealisticBots.Client.dll` compiled against local SPT assemblies):
   ```powershell
   .\scripts\build-release.ps1 -Version 1.0.0 -SptPath "<path-to-SPT>" -PublishGitHub
   ```
   This builds, runs all xUnit tests, packs `dist-release\RealisticBots_1.0.0.zip` (`SPT_Runtime/user/mods/...` + `BepInEx/plugins/...`), uploads it to GitHub Release `v1.0.0`, and triggers `.github/workflows/release.yml` (which scans the `.zip` via **VirusTotal v3 API** using `VIRUSTOTAL_API_KEY` and appends the scan report + SHA-256 to the release notes).

2. **Publish version to The Forge:**
   ```powershell
   # Interactive (fills everything, waits for Enter before clicking "Create Version")
   .\scripts\publish-forge.cmd --wait

   # Auto-submit once CI VirusTotal scan finishes
   .\scripts\publish-forge.cmd --wait --submit

   # Preview filled form without submitting
   .\scripts\publish-forge.cmd --dry-run
   ```

Default Forge target is mod `#3754` (`realistic-bots`), overrideable via `--mod-id` / `--mod-slug` or `FORGE_MOD_ID`.

## Privacy & Security
- Stores Forge login session cookies only in your OS local app data folder (outside git).
- Never stores passwords or API keys in the repository.
- Uses `playwright-core` with your existing Edge or Chrome install.
