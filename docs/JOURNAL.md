# Project Journal: Realistic Bots Mod for SPT

- `last_updated`: `2026-12-25T14:25:00Z`
- `scope`: Server mod (`RealisticBots.Server`, SPT 4.1.x / `.NET 10`) and client plugin (`RealisticBots.Client`, BepInEx 5.4 / `netstandard2.1` / `BigBrain`)
- `owner`: `T58574`

## Current State
- `RealisticBots.Server` is at **`0.3.0`** (`net10.0`, tested against SPT `4.1.7` runtime, `8/8` xUnit tests passing, smoke-tested on real `SPT.Server.exe`).
- `RealisticBots.Client` is at **`0.6.0`** (`netstandard2.1`, Harmony + hard dependency on `xyz.drakia.bigbrain` `1.5.0`, built with `0` warnings / `0` errors).
- Core server features live:
  - Per-group and per-role `BodyParts` HP clamping (`CapOnly: true`), `Energy`/`Hydration` clamping, `BotReload` skill removal, `DisableRandomItemDrop` (`Patrol.DO_RANDOM_DROP_ITEM = false`, `6` roles patched), baseline `Core`/`Aiming`/`Look` difficulty bounds, dynamic assembly version logging, and finite bot ammo (`BotConfig.SecureContainerAmmoStackCount = 0`).
  - Covers all `57` bot roles found in SPT `4.1.7` (`44` managed across `16` groups, `13` excluded by default).
- Core client features live:
  - Kollontay misfire/panic aura blocker (`ActiveHealthController.AddMisfireEffect`).
  - Randomized spawn effects (`Pain`, `Tremor`, arm `Fracture`, optional `LightBleed`, PMC `PainKiller`; default spawn contusion moved to `0.0` in favor of dynamic grenade & helmet-hit contusion).
  - Smart fair hearing (`BotHearingSensor.OnSoundPlayed`: separate multipliers for `step`/`silencedGun`/`gun` + `Physics.Linecast` solid-wall occlusion).
  - `BigBrain` custom layer `RealisticBotsMorale` (priority **`76`** — below `AvoidDangerLayer=80`, `ExfiltrationLayer=79`, `MalfunctionLayer=78`; `40` verified EFT 4.1.7 brains) owning `Flee` (cover-graph + squad spacing), `RetreatHeal` (stays crouched in cover while `Medecine.Using`), `SeekWeapon` (real corpse/loose loaded weapon & compatible ammo pickup via `ItemManipulator`), `Extract` (open exfil routing + `BotLeaveData.RemoveFromMap()`), and `Surrender` (crouch + melee switch + look away).
  - Caliber/slot-compatible `HasCompatibleAmmo` scan (no false positives from looted wrong-caliber rounds), persistent `IsDryDisengaged` flag preventing dry bots from looping back to combat positions.
  - Contextual `BotVoiceMap` (silences stealth cultists/Zryachiy, filters solo squad callouts), combat morale (`BotMemory.GetHit` + helmet-hit contusion), suppression morale (`BotMemory.SetUnderFire`), reload stress tremor (`BotReload.Reload`), dead-only ally/boss death shock (`BotsGroup.RemoveAlly` with `ally.IsDead` guard), grenade shock, dry-enemy push, and sidearm-preserving dry weapon handling.

## Active Decisions
- `2026-12-25`: **Split Server vs Client layers** — HP/Energy/Hydration/BotReload/finite ammo/baseline difficulty live in `RealisticBots.Server`; live status effects, morale, fleeing, fair hearing, and Kollontay aura live in `RealisticBots.Client`. Reason: SPT `database/bots/types/*.json` `health` only contains `BodyParts`, `Energy`, `Hydration`, and `Temperature`. Source: `verified-earlier`. Verification: `SPT 4.1.7` bot JSON inspection.
- `2026-12-25`: **Keep `CapOnly: true` default on server** — clamp values downward (`Math.Min`) so bots weakened by other mods are never buffed back up. Reason: avoid silent overwrite conflicts with other server mods (e.g., SVM). Source: `verified-earlier`. Verification: `BotPatchEngineTests.CapOnly_NeverBuffsWeakerBots`.
- `2026-12-25`: **Head HP stays `<= 35` across all managed roles** — even `500 HP` elite bosses (Gluhar, Killa, Kollontay, Goons) keep `Head = 35` (`30` for scavs/marksmen/Reshala) so armor/helmets matter instead of bullet-sponge heads. Reason: user design requirement. Source: `verified-earlier`. Verification: `config.json` audit + live Factory raid test (BS round to Tagilla head = 1 shot).
- `2026-12-25`: **No guaranteed bleeds or leg fractures on spawn** — scav `LightBleedChance = 0.0`, only arm fractures allowed. Reason: spawn bleeds kill bots off-screen before contact; leg fractures plus overweight turn bots into immobile AFK targets. Source: `training-cold` (accepted design decision).
- `2026-12-25`: **Use `BotConfig.SecureContainerAmmoStackCount = 0` for finite bot ammo** — remove SPT's `20` hidden ammo stacks inside bots' `SecuredContainer` instead of patching `BotReload.AddAmmoToMag` (which legitimately packs real pocket/rig ammo). Source: `verified-earlier`. Verification: SPT `4.1.7` smoke test (`ReserveAmmo: 20->0 stacks`) + live raid confirmation (bots run dry and switch to sidearms).
- `2026-12-25`: **Direct emergency weapon scavenging + dry exfil instead of passive `Looting Bots` handoff (`v0.6.0`)** — supersedes the `v0.5.0` passive `SeekCorpse` -> `ClearIntent` handoff. Reason: Mono.Cecil audit of `Skwizzy.LootingBots 1.8.1` proved `LootingLayer` runs at priority `4`/`5` and requires `BotOwner.Memory.IsPeace == true`, so it can never fire for a dry bot in combat. `RealisticBots` now directly equips loaded weapons + spare compatible mags via `ItemManipulator` and routes un-rearmable dry bots to open extracts (`ExfiltrationController` + `BotLeaveData.RemoveFromMap`), while keeping `Looting Bots` in charge of calm general looting. Source: `verified-earlier` (Mono.Cecil IL inspection).
- `2026-12-25`: **Lower `RealisticBotsMoraleLayer` priority from `88` to `76`** — verified against `PmcUsecLayersStrategy` and `AssaultGroupLayersStrategy` (`AvoidDangerLayer=80`, `ExfiltrationLayer=79`, `MalfunctionLayer=78`, `FightRequestLayer=70`, `PmcUsecLayer=60`, `AssaultHaveEnemyLayer=50`). Ensures grenade evasion, extraction, and jam clearing always preempt morale overrides. Source: `verified-earlier` (Mono.Cecil IL inspection).
- `2026-12-25`: **Use `DrakiaXYZ-BigBrain` (`CustomLayer` / `CustomLogic`) for all bot locomotion** — superseded `v0.3.0`/`v0.4.x` direct `Mover.GoToPoint` calls from `UpdateManual`. Reason: direct mover calls fight vanilla AI and `Looting Bots` brain layers every frame, causing twitching and CPU thrash. Source: `verified-earlier`. Verification: `v0.5.0` clean build against `DrakiaXYZ-BigBrain 1.5.0`.
- `2026-12-25`: **No SAIN hard dependency; test standalone first** — `SAIN` is optional/disabled in user's test setup (note: `Black Division` and `MoreBotsAPI` declare hard dependencies on `me.sol.sain`). Reason: isolate vanilla AI + `RealisticBots` behavior without SAIN overriding vision/hearing/aggro. Source: `verified-earlier`. Verification: SPT `4.1.7` `ModValidator` log inspection.

## Risks and Mitigations
- **Incident lesson (`2026-12-25`, `v0.3.0` silent crash):** `BotWeaponInfo.CheckHaveAmmoForReload()` calls `BotReloadMagazine.CanReload` -> `GetMagazineForReload` -> `BotOutOfAmmoPatch.Postfix` -> infinite recursion -> `StackOverflowException` (no Windows Event `1000`, no Unity stack trace). **Mitigation (`v0.4.0+`):** direct read-only inventory/equipment scan + `[ThreadStatic]` re-entrancy guard. Never call `BotReload` or `BotWeaponInfo` ammo checks inside reload/selector hooks. Verification: `Mono.Cecil` IL trace + fixed in `v0.4.0`.
- **Incident lesson (`2026-12-25`, `v0.4.0` CPU spike & twitchy AI):** calling `container.GetAllItems()` every `0.5s` per bot, `9` `NavMesh.SamplePosition` calls per repath, uncapped `TryChangeWeaponCauseNoAmmo`, and `Mover.GoToPoint(..., force: true)` from `UpdateManual` caused pathfinding thrash and high CPU load. **Mitigation (`v0.4.1`–`v0.5.0`):** `1.5s` light tick, `2s` cached ammo check (only re-scanned on dry state or reload/selector events), `8s` dry-handler cooldown, `3` `NavMesh` probes max, and `BigBrain` ownership of locomotion. Verification: code audit + clean build; live CPU profiling still needed in raid.
- **Incident lesson (`2026-12-25`, PMC spawn loot drop bug):** PMCs dumping spawn loot (BTC, Ripstop, Spark Plug, Wires) on raid entry was traced via Mono.Cecil to `Skwizzy.LootingBots` (`PmcSpawnWithLoot: true` + `LootingBrain.OnSpawnAsync -> CleanupInventoryAsync -> ThrowUndervaluedItemsAsync` with `PMC: Min loot value threshold = 15000`), plus vanilla `DO_RANDOM_DROP_ITEM: true` in `bear.json`/`usec.json`/`assault.json`. **Mitigation:** set `PmcSpawnWithLoot: false` in `Skwizzy.LootingBots/Config/config.json` and added `DisableRandomItemDrop: true` in `RealisticBots.Server v0.3.0`.
- **Unverified `v0.6.0` in-raid edge cases:** `BotWeaponScavenger` `ItemManipulator.Move`/`Swap` and `BotExfilHelper.TryCompleteExtraction` (`LeaveData.RemoveFromMap`) need live in-raid verification across Factory/Customs to confirm zero hands-busy/inventory-lock errors when bots swap dry guns or despawn at extracts.
- **Compatibility risk with `SAIN`:** if a user re-enables `SAIN`, its client-side vision/hearing/aggro overrides can mask server `difficulty` caps and `BotFairHearingPatch`.

## Config and Environment
- **SPT target:** `4.1.x` (verified on `4.1.7`), server runtime **`net10.0`**, `.NET 10 SDK` required for builds.
- **SPT 4.1 API conventions (verified):** `IModMetadata` (with `HasPrepatcher`, not `AbstractModMetadata`), `IOnLoad.OnLoadAsync(CancellationToken)`, `OnLoadOrder.PostLoad` (not `PostDBModLoader`), direct DI injection for `BotTable` and `BotConfig`.
- **Build parameters:** pass `-p:SptRuntimeDir=<path>` for server (links exact runtime `SPTarkov.*.dll` instead of older NuGet `4.1.2`) and `-p:SptPath=<path>` for client (`Assembly-CSharp.dll`, `BepInEx`, `DrakiaXYZ-BigBrain.dll`). Do not hardcode machine-specific paths.
- **Recommended companion mod settings observed during testing:**
  - `Ai Limit` (`com.dvize.ailimit.cfg`): default `Bot Limit (At Distance) = 6` and `Delay frames = 300` freezes most bots as AFK statues; disable for testing or raise cap to `16-20` and reduce delay to `60`.
  - `Looting Bots` (`me.skwizzy.lootingbots.cfg`): default `Enable corpse looting = Scav, Pmc, PlayerScav, Raider` excludes bosses/followers/cultists/bloodhounds; set to `All` if desired, enable `Use weight restriction = true`, and consider enabling line-of-sight checks.
  - `SAIN` (`CoreOverrides.json`): sets door hearing to `40m` / breach to `70m`, `CAN_SHOOT_TO_HEAD: true`. Disabling SAIN requires also disabling mods that depend on `me.sol.sain` (e.g., `Black Division`, `MoreBotsAPI`), or SPT `ModValidator` blocks loading all server mods.
- **Verified EFT `4.1.7` client API hooks:**
  - `ActiveHealthController.AddMisfireEffect` (only 2 callers: `BossKolontay.OnEnemyHitted`, `BossKolontayBaseFightLayer.EndOneMeleeAttack`).
  - `ActiveHealthController.Tremor`, `ActiveHealthController.Berserk`, `ActiveHealthController.Wound` are `NestedPublic` (usable directly via `AddEffect<T>`).
  - `BotOwner.PostActivate`, `BotOwner.UpdateManual`, `BotOwner.Memory` (`public EFT.BotMemory`), `BotReload._owner` (`public`), `BotWeaponSelector._owner` (`public`), `BotsGroup.RemoveAlly`, `BotsGroup.DeadBodiesController.BodiesByGroup`, `BotHearingSensor.IsSoundHeard`.

## Open Questions
- How should `v0.5.0` `BigBrain` layer priority (`88`) be tuned relative to vanilla grenade evade, boss combat, and `Looting Bots`? (Check exact layer priorities in `BigBrain` debug overlay.)
- What specific behaviors still feel "off" or buggy after the user's `v0.5.0` raid test? (Collect concrete map/bot/log notes via `DebugLogging = true`.)
- Should `Killa`/`Tagilla` vision cone limits dynamically check whether the closed visor/face shield is actually equipped and down vs raised/broken?
- Should we add a lightweight ambient patrol/roam `BigBrain` layer for playing without `SAIN` or `Questing Bots`?
- Should `RealisticBots.Server` version (`0.2.0`) and `RealisticBots.Client` version (`0.5.0`) stay independent or be unified on release tags?

## Hygiene Debt
- Add automated unit tests for pure `RealisticBots.Client` decision helpers (role classifiers, cooldown math, `BotVoiceMap` fallback) where Unity runtime isn't required.
- No CI workflow yet in GitHub repo (`.github/workflows`).
- Add `RealisticBots.sln` at repo root? Not needed until multi-project IDE workflow becomes painful; currently each `.csproj` builds cleanly standalone.
- Keep `README.md` synchronized with `CHANGELOG.md` when moving to `v0.6.0+`.

## Verification Log
- `2026-12-25`: Verified all `57` SPT `4.1.7` bot roles accounted for once in `config.json` (Python check + xUnit `BundledConfigJson_DeserializesWithoutDuplicates`).
- `2026-12-25`: `RealisticBots.Server v0.2.0` built (`0` warnings, `0` errors), `7/7` xUnit tests passed, real `SPT.Server.exe 4.1.7` smoke test printed `Stage 1/v0.2.0 APPLIED: 44 bot roles (HP: 40, Energy/Hydration: 44, Difficulty: 25, ReloadSkill: 15, ReserveAmmo: 20->0 stacks, CapOnly: True)`.
- `2026-12-25`: Verified in live raid that Tagilla dies in 1 BS headshot, reload/fire speed feels realistic, and bots run dry and switch to sidearms.
- `2026-12-25`: `RealisticBots.Server v0.3.0` built (`0` warnings, `0` errors), `8/8` xUnit tests passed, real `SPT.Server.exe 4.1.7` smoke test printed `[RealisticBots] v0.3.0 APPLIED: 44 bot roles (HP: 40, Energy/Hydration: 44, Difficulty: 25, ReloadSkill: 15, RandomDropOff: 6, ReserveAmmo: 20->0 stacks, CapOnly: True)` and `LootingBots` logged `Removing loot from usec/pmcusec/bear/pmcbear`.
- `2026-12-25`: `RealisticBots.Client v0.6.0` built (`0` warnings, `0` errors), deployed to Windows SPT, and verified live load in `EscapeFromTarkov.exe`: `[RealisticBots.Client] RealisticBots.Client 0.6.0 loaded with BigBrain layer 'RealisticBotsMorale' (priority 76, 40 brains)` with zero Harmony warnings/errors. Live raid behavior verification (dry weapon scavenge, exfil despawn, suppression, helmet contusion) is ready to run.
