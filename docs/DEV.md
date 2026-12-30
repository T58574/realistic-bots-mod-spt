# Developer Guide & Engineering Journal (`RealisticBots`)

- `last_updated`: `2026-12-30T09:18:00Z`
- `scope`: Server mod (`RealisticBots.Server`, SPT `5.0.x` / `.NET 10`) and Client plugin (`RealisticBots.Client`, BepInEx 6 IL2CPP / `DrakiaXYZ-BigBrain 2.0.0`); legacy SPT `4.1.x` (Mono / BepInEx 5 / `netstandard2.1`) maintained on branch `spt-4.1`.
- `owner`: `T58574`

---

## Architecture

Two-layer design keeping database/generation rules on the server and runtime AI/perception on the client:

- **`src/RealisticBots.Server/` (`.NET 10`, `SPTushonka.* 5.0.0`):**
  - `RealisticBotsPatcher.cs` (`OnLoadOrder.PostLoad + 100`): loads `config.json`, `pmc_archetypes.json`, `boss_archetypes.json`; runs auto-detection for APBS (`AutoDisableLoadoutsWithApbs`, `AutoDeferHealthToApbs`) and Gravity (`AutoDisableLoadoutsAndWavesWithGravity`).
  - `BotPatchEngine.cs`: HP pools across all 72 SPT 5.0 roles (`CapOnly: true`, `boss_juggernaut_600` = 600 HP / Head 40 for Tagilla, `Head <= 35` for other managed roles), Energy/Hydration, `BotReload` removal, elite 5000–5100 RPG `SkillCaps`, `core.json` tweaks (`VERTICAL_DIST_TO_IGNORE_SOUND` `116m -> 14m`, `MOVING_AIM_COEF`), `bot.json` equipment fixes (daytime NVGs off, tactical lasers & night/Factory lights, pristine durability normalization), Rogue (`exusec`) bounds, PMC difficulty tier spread (`easy`/`normal`/`hard`/`impossible`), and `SecureAmmoStacks` clamping across root tables + `DifficultyVariants`.
  - `PmcArchetypeEngine.cs`, `PmcModCatalog.cs`, `PmcArchetypePatches.cs`: 4 faction-split PMC archetypes (`Assault`, `Recon`, `Stranded`, `LonePro`), CQB vs Open map split, night NVG/thermal/light guarantor, WTT startup validation & recursive preset mod seeding across all `DifficultyVariants`, 100% PMC hostility across all 3 SPT 5.0 layers, anti-AFK responsiveness, staggered multi-map waves.
  - `BossArchetypeEngine.cs`, `BossArchetypesConfig.cs`, `boss_archetypes.json`: data-driven boss loadout overhaul (case-insensitive role resolution, `EquipmentBuilds`/`WeaponBuilds` cleared per boss, medkits/tourniquets/stims seeded + grenade-eviction fallback in `PmcGuaranteedKitLootPatch`) and `BossSpawnChanceOverride` for genuine map bosses.
- **`src/RealisticBots.Client/` (`net10.0`, BepInEx 6 IL2CPP, `BigBrain 2.0.0`):**
  - BigBrain layers: `RealisticBotsMoraleLayer` (priority `76`, below Grenade Avoid `80` / Exfil `79` / Jam `78`) and `RealisticBotsTacticalRoamLayer` (priority `12`).
  - Performance primitives: `BotIdStateStore<T>` / `BotPtrStateStore<T>` (IL2CPP-safe, cleared via `BotRaidResetPatch` + `BotStateRegistry`), shared incremental `BotLootIndex` (max 64 items / 0.5s + death tail scan), zero-alloc `GetCachedActiveBots()` (`0.25s`), cached darkness/foliage/occlusion/gear-perception lookups.
  - Combat & perception patches: `BotNightAndFoliageVisionPatch`, `BotFlashlightDazzlePatch`, `BotGearPerceptionPatch` (+ `LookSensorSafetyPatch`), `BotFairHearingPatch`, `BotAntiAdsEspPatch`, `BotTurnLimitPatch`, `BotWeaponMalfunctionPatch`, `BotFriendlyFirePatch`, `BotTargetPriorityPatch`, `BotHostilityPatch`, `BotMoralePatch`, `BotSuppressionPatch`, `BotSquadMoralePatch`, `BotOutOfAmmoPatch`, `BotPunishPlayerVulnerabilityPatch`, `BotVoiceMap` + `BotVoiceChatterPatch` (direct `Player.Say` with `ETagStatus` masks + 16m spatial crowd throttle), `DisableKollontayMisfirePatch`.
  - `ModCompatibility.cs`: zero-dependency runtime detector (`IL2CPPChainloader.Instance.Plugins`, refreshed on `GameWorld.OnGameStarted`) for **Fika**, **ORBIT**, **Questing Bots**, and **SAIN** (deferring `TacticalRoam`, `FairHearing`, `VoiceChatterAndBanter`, `TurnSpeedLimit`).

---

## Build, test, and release

Requires **.NET 10 SDK**.

```powershell
# Server (NuGet only, no local game files needed)
dotnet build src/RealisticBots.Server/RealisticBots.Server.csproj -c Release

# Server unit tests (42 xUnit tests)
dotnet test tests/RealisticBots.Server.Tests/RealisticBots.Server.Tests.csproj -c Release

# Client (requires DrakiaXYZ-BigBrain 2.0.0 via -p:SptPath or .libs/)
dotnet build src/RealisticBots.Client/RealisticBots.Client.csproj -c Release -p:SptPath="<path-to-SPT>"

# Local release archive
.\scripts\build-release.ps1 -Version 2.4.1 -SptPath "<path-to-SPT>"
```

- **Local PMC Loadout Visualizer:** `python3 tools/pmc-visualizer/server.py` (reads `docs/spt-catalog/catalog.json`, `extra.json`, and `tools/pmc-visualizer/icons/`). Item reference dumps live in `docs/spt-catalog/GEAR.md` and `WEAPONS.md`.
- **Cloud CI/CD (`.github/workflows/release.yml`):** pushing tag `vX.Y.Z` verifies version alignment across all 4 targets (`ModMetadata.cs`, `RealisticBots.Server.csproj`, `RealisticBotsClientPlugin.cs`, `RealisticBots.Client.csproj`), builds Server + Client, runs xUnit tests, packages `RealisticBots_X.Y.Z.zip` (including `config.json`, `pmc_archetypes.json`, `boss_archetypes.json`) + `SHA256SUMS.txt`, extracts the matching `CHANGELOG.md` section, scans via VirusTotal v3, and publishes the GitHub Release.
- **Forge Publisher (`scripts/forge-publisher/publish.mjs`):** Playwright uploader targeting Forge mod `#3754`, storing browser cookies strictly in OS local app data outside git.

---

## Active decisions and constraints
- `2026-12-26`: Unified Server/Client versioning. All 4 version targets must match the release tag; enforced by `release.yml`.
- `2026-12-26`: SPT 5.0 IL2CPP constraints: `BasePlugin` + `ModulePatch` (`SPT0014`), `BotIdStateStore<T>` instead of `ConditionalWeakTable`, first-tick spawn effects (`SPT0001`), `ClientFirearmController.QuickReloadMag` (`SPT0002`), `Player.OnDead` squad morale, and safe extract low-profile hold instead of `BotLeaveData.RemoveFromMap`.
- `2026-12-27`: Automatic mod compatibility. Detects and defers to APBS, Gravity, Fika, ORBIT, Questing Bots, and SAIN on startup/raid start so users do not break hostility or responsiveness toggles by hand.
- `2026-12-27`: Direct `Player.Say` voice routing. Bypasses `BotTalk.TrySay` queue/group throttling using contextual `ETagStatus` masks (`Unaware`/`Aware`/`Combat`, faction, solo/coop, health) with a `16m` spatial throttle, silent stealth roles, and SAIN auto-deferral.
- `2026-12-27`: Data-driven boss archetypes (`boss_archetypes.json`). Uses case-insensitive role lookup (surviving `System.Text.Json` Ordinal dictionaries), clears `EquipmentBuilds`/`WeaponBuilds` per boss, and seeds med pools with a grenade-eviction fallback so bosses always spawn with meds.

---

## Incident lessons and risks
- `2026-12-25` (`v0.3.0` stack overflow): never call `BotReload.CanReload` / `CheckHaveAmmoForReload` inside reload/selector hooks; keep ammo checks read-only with a `[ThreadStatic]` guard.
- `2026-12-25` (`v0.6.0` blinking corpse slots): always pass `simulate: true` to `ItemManipulator` / `Magazine.Apply` and chain follow-ups in `TryRunNetworkTransaction` callbacks with timeout guards.
- `2026-12-27` (`v2.1.0` Customs stutters, prone crawling, post-kill freezes): fixed via incremental `BotLootIndex`, cached raycasts/probes/snapshots, `EnsureStandingUp` (`BotLay.GetUp(false)`), `<25% HP` / heavy-bleed extract gate, unseen-target `GoalEnemy` guard, and `DifficultyVariants` mod/ammo seeding (`~130 FPS` Customs vs `~89 FPS` vanilla).
- `2026-12-27` (`v2.2.0` dry rifle-pistol ping-pong): fixed via `RigAndPocketSlots`-only scan, `SupportsInternalOrChamberReload` gate for loose ammo, blocking all dry-to-dry switches, desperate CQB melee rush, and safe cover mag repacking.
- `2026-12-27` (`v2.2.0` Gravity + outdoor overcast blindness + APBS HP): fixed via automatic Gravity deferral, indoor-only `LightProbes` + `22m` dim floor, and `AutoDeferHealthToApbs`.
- `2026-12-27` (`v2.3.0` pre-release audit): fixed case-sensitive boss role lookup (`bossTagilla` vs `bosstagilla`), boss grenade-only pocket overwrite starving medkits, `LookSensorSafetyPatch` death-frame `BifacialTransform` NRE (added unthrottled `BotState != Active` & null-transform checks), `GrenadeShock` shout on NVG flashlight blinding, and SAIN overlap on new voice chatter / turn limits.
- `2026-12-29` (`v2.4.0` IL2CPP & live telemetry lessons):
  - Never use C# `is`/`as` on IL2CPP interface/base wrappers (`IHealthController`, `IBotOwner`, `Item`, `AbstractHandsController`, `IAIData`); always use `.AsIl2Cpp<T>()` / `.TryCast<T>()`.
  - Never use `ReferenceEquals` on IL2CPP proxy wrappers (two managed wrappers can point to the same native object); compare `.Id` or `.Pointer`.
  - Never use `eff.GetType().Name` on IL2CPP `IEffect` proxies; read native class name via `IL2CPP.il2cpp_class_get_name(IL2CPP.il2cpp_object_get_class(obj.Pointer))`.
  - Never call `BotWeaponManager.HaveBullets` (throws native NRE mid-spawn/melee) and never call `HealthController.ApplyItem(...)` directly on AI bots (bypasses `BotMedecine.AidCallback -> TakePrevWeapon()`, leaving hands permanently stuck in `MedsController`/`EmptyHandsController`). Route all bot heals/stims through native `BotMedecine.FirstAid` / `Stimulators`.
  - Gate stuck-hands and dry-weapon recovery watchdogs on `bot.BotState == EBotState.Active` (not `WeaponManager.IsReady == true`), because `EmptyHandsController` itself sets `IsReady = false`.
- **Open Risk (`Fika` co-op):** host/client detection and corpse-sync protection are implemented by API analysis and marked `Beta` pending live multi-player testing.

---

## Backlog and verification log
- **Next milestones:** expand `boss_archetypes.json` to other bosses (Killa, Reshala, Shturman, Gluhar, Sanitar, Kaban) and test large-map AI Limiter + POI routing on Streets/Lighthouse/Woods.
- **Verification log:**
  - `2026-12-27`: `v2.2.0` and `v2.3.0` published on GitHub + VirusTotal + Forge (`#3754`).
  - `2026-12-29`: `v2.4.0` published on GitHub + VirusTotal (`0/67`) + Forge (`#3754`).
  - `2026-12-30`: `v2.4.1` verified live on 32-minute Woods raid (`122.1 FPS` avg / `0.17ms` AI with `31-36` alive bots, `17/17` awakened bots active, `0` critical anomalies) with per-map AI Limiter controls in `F12` and `42/42` xUnit tests.
