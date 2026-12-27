# Project Journal: Realistic Bots Mod for SPT

- `last_updated`: `2026-12-27T16:10:00Z`
- `scope`: Server mod (`RealisticBots.Server`, SPT `5.0.x` / `.NET 10`) and client plugin (`RealisticBots.Client`, BepInEx 6 IL2CPP / `DrakiaXYZ-BigBrain 2.0.0`); legacy SPT `4.1.x` maintained on branch `spt-4.1`.
- `owner`: `T58574`

## Current State
- **`main` (`SPT 5.0.x`):** unified server + client version **`2.2.2`** (`0 warnings / 0 errors`, `39/39` server xUnit tests passing).
  - **Server (`RealisticBots.Server`):** grounded HP pools (`Head <= 35` across all managed roles, `CapOnly: true`, Tagilla promoted to `500 HP` elite tier), `Energy`/`Hydration` ranges, `BotReload` normalization, `DisableRandomItemDrop`, `DisableLookThroughGrassGlobally`, true finite ammo (`SecureContainerAmmoStackCount = 0` + per-role/difficulty-variant `SecureAmmoStacks` clamp), 4 faction-authentic PMC archetypes (`Assault`, `Recon`, `Stranded`, `LonePro`), data-driven **Boss Archetypes** (`boss_archetypes.json`, starting with Tagilla's 4 big-caliber CQB presets + rare Killa helmet Juggernaut), optional WTT validation + recursive preset mod seeding across all `DifficultyVariants`, 100% PMC hostility, anti-AFK responsiveness, staggered multi-map waves, and automatic startup deferral for **APBS** (loadouts + `normalizedHealthPool.enable`) and **Gravity** (loadouts + waves + bot caps).
  - **Client (`RealisticBots.Client`, BigBrain `2.0.0`):** `RealisticBotsMorale` (priority `76`) + `RealisticBotsTacticalRoam` (priority `12`), shared incremental `BotLootIndex`, zero-alloc bot snapshots, indoor-only `LightProbes` darkness & foliage vision, dynamic headgear perception, wall-occluded fair hearing, friendly-fire guard + lateral sidestep, active-threat target priority, dedicated tourniquet/bandage/splint/medkit usage, dry-bot combat-reloadable ammo checks (`TacticalVest`/`Pockets` only, internal-reload gate for loose ammo), desperate CQB melee rush (`<= 7.5m`, `>= 55% HP`), dry cover mag repacking, Kollontay aura blocker, and zero-dependency `ModCompatibility` (`AutoModCompatibility = true`) for **Fika (Beta)**, **ORBIT**, **Questing Bots**, and **SAIN**.
- **`spt-4.1` (`SPT 4.1.x`):** currently at `v1.1.0`; pending backport of `v2.1.1`–`v2.2.2` fixes and Fika/ORBIT/APBS/Gravity auto-compatibility.

## Active Decisions
- `2026-12-26` (supersedes `2026-12-25` independent versions): **Unify Server and Client versions on every release** — CI (`release.yml`) asserts `ModMetadata.cs`, `RealisticBots.Server.csproj`, `RealisticBotsClientPlugin.cs`, and `RealisticBots.Client.csproj` all match the git tag. Source: `verified-earlier`.
- `2026-12-26`: **SPT 5.0 IL2CPP architecture** — `BasePlugin` + `ModulePatch` (`SPT0014`), `BotIdStateStore<T>` keyed by `BotOwner.Id` (replacing `ConditionalWeakTable`), first-tick spawn effects (`SPT0001`), `ClientFirearmController.QuickReloadMag` (`SPT0002`), `Player.OnDead` squad morale, safe extract low-profile hold (replacing `BotLeaveData.RemoveFromMap` which caused `LookSensor` / `CleanUp` NREs in SPT 5.0 `LocalGame`). Source: `verified-earlier`.
- `2026-12-27`: **Zero-config automatic mod compatibility on both Server and Client** — detect APBS (`AutoDisableLoadoutsWithApbs`, `AutoDeferHealthToApbs`), Gravity (`AutoDisableLoadoutsAndWavesWithGravity`), Fika, ORBIT, Questing Bots, and SAIN automatically so users never need manual JSON/`F12` edits (and never accidentally disable `ForceAllPmcsHostile` or `TunePmcResponsiveness`). Source: `verified-this-turn`.
- `2026-12-27`: **Strict combat-reloadable ammo detection** — `BotWeaponScavenger.HasAmmoForWeapon` inspects only `TacticalVest` and `Pockets` (matching EFT `BotReload`) and counts loose `Ammo` only for weapons supporting internal/chamber reload (`InternalMagazine`, `OnlyBarrel`, `ExternalMagazineWithInternalReloadSupport`). Source: `verified-this-turn`.

## Risks and Incident Lessons
- **Incident (`2026-12-25`, `v0.3.0` stack overflow):** never call `BotReload.CanReload` / `BotWeaponInfo.CheckHaveAmmoForReload` inside reload/selector hooks; keep ammo checks read-only with a `[ThreadStatic]` guard.
- **Incident (`2026-12-25`, `v0.6.0` blinking corpse slots):** always pass `simulate: true` to `ItemManipulator` / `Magazine.Apply` and chain follow-ups inside `TryRunNetworkTransaction` callbacks with an in-flight timeout guard.
- **Incident (`2026-12-27`, `v2.1.0` Customs stutters, restless bots, prone crawling, post-kill freezes):**
  - Cause: per-bot full-map `LootItems` loops, uncached raycasts/LightProbes, missing `BotLay.GetUp(false)`, blacked-leg-only extract disengagement, and overwriting `GoalEnemy` with unseen enemies.
  - Fix (`v2.1.1`): incremental `BotLootIndex`, cached perception/vision/occlusion lookups, `EnsureStandingUp`, `<25% HP` / untreated heavy-bleed extract gate, unseen-target `GoalEnemy` guard, and `DifficultyVariants` weapon/ammo seeding. Verified live (`~130 FPS` Customs vs `~89 FPS` vanilla; confirmed fixed by community reports).
- **Incident (`2026-12-27`, `v2.2.0` dry rifle-pistol ping-pong):**
  - Cause: `HasAmmoForWeapon` scanned `Backpack` and counted loose bullets for `ExternalMagazine` rifles/pistols; `BotPreventDrySlotSwitchPatch` allowed switches when all slots were dry.
  - Fix (`v2.2.1`): `RigAndPocketSlots`-only scan, `SupportsInternalOrChamberReload` gate, block all dry-to-dry switches, add desperate CQB melee rush and safe cover mag repacking.
- **Incident (`2026-12-27`, `v2.2.0` Gravity + blind PMCs at 15m & APBS HP overwrite):**
  - Cause: disabling `pmc_archetypes.json` manually for Gravity also turned off `ForceAllPmcsHostile` and `TunePmcResponsiveness`; outdoor baked `LightProbes` crushed overcast/dusk `VisibleDist` to the `14m` floor; APBS `normalizedHealthPool.enable=true` was capped downward by `BotPatchEngine`.
  - Fix (`v2.2.2`): automatic Gravity server deferral (preserving hostility/responsiveness), indoor-only `LightProbes` + `22m` dim floor, and `AutoDeferHealthToApbs` reading APBS `config/config.json`.
- **Open Risk (`Fika` co-op):** Fika host/client detection and corpse-sync protection are implemented by source/API analysis and marked `Beta` pending live multi-player verification.

## Config and Environment
- **Toolchain:** `.NET 10 SDK`; Server builds purely against `SPTushonka.* 5.0.0` NuGet packages (`nuget.config`); Client builds against `BepInEx.Unity.IL2CPP`, `EscapeFromTushonka.GameLibs`, `SPTushonka.Modules`, and `DrakiaXYZ-BigBrain 2.0.0` (`-p:SptPath=<path>` or `.libs/`).
- **Release CI (`.github/workflows/release.yml`):** pushing tag `vX.Y.Z` verifies version alignment across all 4 project/source files, builds Server + Client, runs all xUnit tests, packages `RealisticBots_X.Y.Z.zip` + `SHA256SUMS.txt`, scans via VirusTotal v3, and publishes the GitHub Release.
- **Forge Publishing (`scripts/forge-publisher/publish.mjs`):** Playwright helper targeting Forge mod `#3754` (`sp-mod.com`), storing browser cookies only in OS local app data outside git.

## Hygiene Debt
- Backport `v2.1.1`–`v2.2.2` fixes and auto-compatibility (Fika, ORBIT, APBS, Gravity) to branch `spt-4.1` (`v1.2.0`).
- Consider adding pure unit tests for client helper math/classifiers if client logic grows further.

## Verification Log
- `2026-12-27`: `v2.1.1` live-verified on SPT `5.0.0` Customs (smooth frame times, zero `BotWeaponGenerator` warnings, active tourniquet/bandage/splint usage, community confirmation of stutter fix).
- `2026-12-27`: `v2.2.0` built (`0 warnings / 0 errors`, `28/28` tests), live-verified on SPT `5.0.0`, published on GitHub + VirusTotal + Forge (`#3754`).
- `2026-12-27`: `v2.2.2` (`8c803c4`) built (`0 warnings / 0 errors`), `30/30` xUnit tests passed (including `IsGravityPresent` & `IsApbsNormalizedHealthEnabled`), deployed locally for pre-release testing.
