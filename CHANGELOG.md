# Changelog

All notable changes to `RealisticBots` are documented in this file.

## [2.4.1] - 2026-12-30
### Added
- **Per-Map AI Limiter Settings in `F12` (`Performance - AI Limiter (Per-Map)`):** added individual settings for all 11 SPT maps (`Customs`, `Factory`, `GroundZero`, `Interchange`, `Labs`, `Labyrinth`, `Lighthouse`, `Reserve`, `Shoreline`, `Streets`, `Woods`) plus an `OtherMaps` fallback for event/modded maps. Each map exposes 5 live-reactive controls (`Enabled`, `Scav Distance`, `PMC/Sniper Distance`, `Pause Below Alive Bots`, and `Max Active Bots Cap`) so players can calibrate performance per location for their hardware (e.g. tighter limits on Streets while keeping Factory/Labs disabled) without restarting the game.

### Fixed
- **Clean Wake & Raid-End Handling (`BotAiLimiter`):** added `MovementResume()` when waking sleeping bots so resumed movement never stalls, and added a raid-end `GameWorld.Dispose` hook to wake all sleeping bots before EFT raid cleanup. Verified on a 32-minute Woods raid (`122.1 FPS` avg, `0.17ms` AI cost, `17/17` awakened bots active, `0` critical anomalies).

## [2.4.0] - 2026-12-29
### Added
- **Built-in Role-Aware AI Limiter (`BotAiLimiter`):** sleeps distant bots by role tier (Scavs at shorter ranges than PMCs/Snipers/Rogues; bosses kept awake by default) with a `45s` raid-start delay, low-bot auto-pause, active-firefight/heal/reload/door protection, scoped-optic wake up to `450m`, and an optional hard active-bot cap. Disabled automatically on small CQB maps (Factory, Labs, Labyrinth). Measured `+33 FPS` (`+41.6%`) on Customs with `0.16ms` average AI frame cost on Factory.
- **SBEU Combat Tactics & Phased PMC POI Routing (`BotTacticalCombat`, `RealisticBotsTacticalRoamLayer`):**
  - Tactical bots (PMCs, Raiders, Rogues, Bosses, Guards) flush enemies out of cover (`8-28m`) with ally-safe grenades and push after detonation.
  - Coordinated squad crossfire flanking picks left/right cover angles away from teammates and aborts cleanly on contact or hits.
  - Automatic rifles and SMGs switch to full-auto in CQB (`<=28m`), with sharper PMC/boss aim speed, turn limits, and first-contact reaction times.
  - Early-raid PMC routing sends squads into real map points of interest (such as Factory 3rd-floor offices) instead of stalling near spawn rooms.
- **Active `MeleeRush` Layer & Boss Combat Stims (`RealisticBotsMoraleLayer`, `BotFleeController`):** melee-only bots, melee bosses (Tagilla, Killa, Kolontay), and cornered dry bots actively sprint and swing under real EFT `Berserk`. Melee bosses also pop combat stimulators (`Propital`, `Zagustin`, etc.) when wounded, bleeding, or crippled.
- **Sidearm-to-Rifle Battlefield Upgrades (`BotWeaponScavenger`):** PMCs and combat bots reduced to a pistol now upgrade to loaded corpse rifles within `26m` once a fight settles.

### Fixed
- **Full IL2CPP Interop Hardening (`Il2CppCastExtensions`, 21 client files):** replaced unsafe C# `is`/`as` casts, `ReferenceEquals` checks on IL2CPP wrappers, `IEffect.GetType().Name` calls, and `BotWeaponManager.HaveBullets` (which threw native NREs mid-spawn) with safe native pointer/ID checks and `TryCast<T>()`. Restores squad morale, friendly-fire lane checks, suppression/reload tremor, helmet contusion, and native medical-effect detection.
- **Stuck Hands, Dry-Weapon Switching & Reload Loops (`BotFleeController`, `BotWeaponScavenger`, `BotMedSurvivalHelper`, `RealisticBotsMoraleLayer`):**
  - Routed all bot heals, bleeds, and stims through native `BotMedecine.FirstAid` and `Stimulators` instead of raw `HealthController.ApplyItem`, eliminating permanent empty-hand freezes after healing.
  - Added a stuck-hands and wedged-`Medecine.Using` watchdog, extended `RetreatHeal` wait to `8.5s` so heavy-bleed/AFAK animations finish cleanly, and unblocked `TrySwitchToBestLoadedSlot` when `WeaponManager.IsReady` drops after looting.
  - Rewrote corpse weapon/mag looting as a strict sequential network transaction (equip -> drop incompatible mags -> grab up to 3 compatible loaded mags into rig/pockets only -> switch hands) and added a 3-in-14s dry-reload loop breaker.
- **Server Weapon Modding, Optics, Rigs & Difficulty Audit (`BossArchetypeEngine`, `PmcArchetypeEngine`, `PmcModCatalog`, `BotPatchEngine`):**
  - Fixed donor bot role names (`pmcbear`, `pmcusec`, `pmcbot`, `exusec`, `boss*`) so Tagilla's AK-104 and 30+ PMC guns spawn properly modded instead of bare stock.
  - Added duplicate primary-optic removal (`RemoveDuplicatePrimaryOptics`), restored `bot.json` blacklist filters, fixed lowercase armor plate slot seeding (`left_side_plate`, etc.), preserved revolver `camora_*` slots, gave Tagilla verified 2x2 rigs (`MPPV Bearing`, `Ten-Speed SF`) for LMG spare boxes, zeroed double-spawned vanilla boss meds, and fixed monotonic PMC difficulty tier scaling and `sandbox` hostility.

## [2.3.0] - 2026-12-27
### Added
- **Tagilla Juggernaut Overhaul (`boss_archetypes.json`):** upgraded Tagilla to `600 HP` (fair `40 HP` head) across 4 dark-industrial Class 5–6 full-body armor presets (`Redut-T5`, `THOR IC`, `Korund-VM Black`, `Redut-M`, `Defender-2`, `6B13 KE`) with big calibers only (auto-shotguns, `ASh-12`, `KS-23M`, `RPD`/`PKM`/`PKP`, `AK-103`/`AK-104`, `RSh-12`), dark 20–25-cell rigs, active Factory lights/lasers, guaranteed medkits/tourniquets/stims, and a rare `16%` chance to wear brother Killa's helmet + class-6 visor.
- **Optional 100% Boss Spawns (`BossSpawnChanceOverride` in `boss_archetypes.json`):** off by default; flip `"Enabled": true` to force `100%` (or custom) spawn chances for map bosses without touching PMCs, raiders, rogues, or scavs.
- **Bot Mumbling, Combat Chatter & `F1` Replies:** bots now mumble and cough on patrol, trash-talk and taunt in gunfights, call out kills, grenades, jams, bleeds, and suspicious noise, answer squadmates, and talk back when you press `F1` nearby (Cultists/Zryachiy remain silent; adjustable via `VoiceChatterFrequency` in `F12`).
- **Flashlight Dazzling & NVG Blinding:** shining a bright weapon flashlight into a bot's face dazzles them in darkness/CQB and causes severe NVG whiteout blinding up to `38m` (thermals unaffected).
- **Anti-ADS Sixth-Sense ESP & Human Turn Limits:** bots no longer snap 180° just because you aimed at their back; turn speeds are capped per role tier with realistic flank-snap settling (`>100°`) and no sideways mid-spin shooting.
- **AI Weapon Jams:** worn (`<93%` durability) and overheated weapons now jam on AI bots (never affects human players).
- **Full SPT 5.0 72-Role & Preset Realism Pass:** covers all 17 new SPT 5.0 roles, caps 5000–5100 bot RPG skills, lowers vertical footstep hearing (`116m -> 14m`), fixes daytime lowered NVGs, enables tactical lasers/night lights, caps Rogue (`exusec`) sight/range, differentiates PMC difficulty tiers, and normalizes 100% pristine event-bot durability.
- **Automatic Gravity & APBS Health Compatibility:** auto-detects Gravity (deferring loadouts, waves, boss spawn overrides, and bot caps while keeping PMC hostility, HP, finite ammo, and client AI active) and defers HP to APBS when APBS `normalizedHealthPool` is enabled.

### Fixed
- **Outdoor Overcast / Shade Blindness:** stopped baked outdoor LightProbes from blinding bots under trees or clouds in daylight.
- **Cornered Dry Bots at Extracts:** dry bots holding at an extract with a melee weapon now fight back if you walk right up to them (`<= 7.5m`).
- **SAIN Coexistence & Stability:** automatically defers the new voice chatter and turn limits when SAIN is installed, and eliminated death-frame `LookSensor` NREs.

## [2.2.1] - 2026-12-27
### Fixed
- **Dry Bot Rifle <-> Pistol Ping-Pong When Carrying Loose Ammo or Backpack Mags (`BotWeaponScavenger`, `BotOutOfAmmoPatch`, `BotFleeController`):**
  - Fixed `BotWeaponScavenger.HasAmmoForWeapon` to strictly check immediately reloadable slots (`TacticalVest` and `Pockets`, matching EFT's `BotReload`) and only count loose `Ammo` for weapons that actually support internal/chamber reloading (`InternalMagazine`, `OnlyBarrel`, `ExternalMagazineWithInternalReloadSupport`). Previously, `ExternalMagazine` rifles/pistols (AK, M4, AS VAL, etc.) carrying loose rounds or backpack mags falsely reported `HasAmmo == true`, bypassing out-of-ammo handling and causing endless dry rifle <-> pistol cycling.
  - Updated `BotPreventDrySlotSwitchPatch` (`BotWeaponSelector.TryChangeToSlot`) to block ALL switches to dry firearms even when every equipped firearm is empty (preventing dry-to-dry cycling and preventing vanilla from yanking melee-rushing bots back to empty rifles), immediately routing them into dry-bot survival behavior.
  - Updated `BotWeaponScavenger.TryFindRepackPair` to target magazines in `TacticalVest` / `Pockets` so repacked rounds are immediately reloadable, and filtered combat ammo scavenging so `ExternalMagazine` bots prioritize loaded weapons and loaded mags over bare loose rounds.

### Added
- **Desperate Close-Range Melee Charge & Dry Cover Repacking (`BotFleeController`, `RealisticBotsMoraleLayer`):**
  - Healthy, non-coward combat bots (PMCs, Raiders, Rogues, Guards, Bosses with `>= 55% HP` and intact legs/painkiller) that run completely dry right next to an alive enemy (`<= 7.5m`) now draw their melee weapon for a desperate CQB charge (`10s` window) instead of turning their back point-blank; if the enemy escapes (`> 15m`) or dies, they automatically transition to scavenging/repacking/extracting.
  - Dry bots that fall back to safe cover (`>= 20m` from unseen threats) while carrying loose compatible rounds and an empty rig/pocket mag now pack rounds into their magazine in cover and rejoin the fight once rearmed.

## [2.2.0] - 2026-12-27
### Added
- **Automatic APBS (Acid's Progressive Bot System) Compatibility (`RealisticBots.Server`):** detects APBS (`acidphantasm-progressivebotsystem` / `com.acidphantasm.progressivebotsystem`) automatically at startup via `AutoDisableLoadoutsWithApbs` (default `true` in `pmc_archetypes.json`). When APBS is installed, Realistic Bots automatically defers PMC gear pools, weapon preset seeding, level-scaling overrides, and runtime loadout hooks to APBS while keeping Realistic Bots health pools (`Head <= 35 HP`), finite ammo (`SecureAmmoStacks`), 100% PMC hostility, responsiveness tuning, custom waves, and full client AI active.
- **Automatic Fika Co-op, ORBIT, Questing Bots & SAIN Compatibility (`ModCompatibility`, `AutoModCompatibility`):** zero-dependency runtime detection via BepInEx `IL2CPPChainloader.Instance.Plugins` (refreshed on `GameWorld.OnGameStarted`, toggleable via `F12` -> `Compatibility` -> `AutoModCompatibility`, default `true`):
  - **Fika (`com.fika.core`):** detects host/headless vs remote client via soft reflection on `FikaBackendUtils`. Non-host remote clients automatically pause local bot AI hooks (keeping Kollontay aura protection active); host/headless instances automatically pause local corpse-looting, gear-upgrade, and mag-repack inventory mutations to prevent co-op corpse desync while extending player-vulnerability pushes (`BotPunishPlayerVulnerability`) to all alive human teammates (`!player.IsAI`).
  - **ORBIT (`com.chazut.orbit`):** automatically defers `TacticalRoam`, `CombatGearUpgrade`, and `ExtractWhenDry` so ORBIT owns macro routing, questing, looting, and extraction while Realistic Bots handles combat morale, perception, vision/hearing, friendly-fire prevention, and active target priority.
  - **Questing Bots:** automatically defers `TacticalRoam` so both mods never compete over idle PMC patrol movement.
  - **SAIN (`me.sol.sain`):** automatically defers `TacticalRoam` and `FairHearing`.
- **Expanded Compatibility Documentation (`README.md`, `docs/FORGE_DESCRIPTION.md`):** refreshed feature summaries to `v2.2.0` and added a full compatibility matrix covering APBS, ORBIT, Fika, Questing Bots, SAIN, WTT-Armory/ContentBackport, Looting Bots, Gravity, and AI Limit.

## [2.1.1] - 2026-12-27
### Fixed
- **SPT 5.0 PMC Weapon Generation Warnings on `easy` / `hard` / `impossible` Difficulties (`PmcArchetypeEngine`, `PmcModCatalog`, `BotPatchEngine`):** SPT 5.0's `BotGenerator.ApplyDifficultyVariant` swaps `BotInventory` and `BotGeneration` with `BotType.DifficultyVariants[difficulty]` before generating bots, bypassing root-only mod seeding. Weapon default presets, recursive required mod candidates (including fallback candidates when a single preset mod is blacklisted or conflicts), night/tactical mods, and `SecureAmmoStacks` finite-ammo clamps now propagate into every difficulty variant (`easy`, `hard`, `impossible`) as well as the root bot table.
- **Periodic Raid Stutters & FPS Drops on Large Maps (`BotLootIndex`, `BotNightAndFoliageVisionPatch`, `BotFairHearingPatch`, `BotFriendlyFirePatch`, `BotTargetPriorityPatch`, `BotGearPerceptionPatch`):**
  - Replaced per-bot full-map loops over thousands of IL2CPP `GameWorld.LootItems` entries in `BotWeaponScavenger` and `BotMedSurvivalHelper` with a shared, incremental `BotLootIndex` (max 64 items per 0.5s globally + immediate tail scan on `Player.OnDead`).
  - Eliminated per-shot `List<BotOwner>` allocations in `BotFriendlyFireHelper` via a zero-allocation `0.25s` cached active-bot list and reduced mid-burst checks to `0.18s`.
  - Cached global `TOD_Sky` outdoor light (`2.5s`), per-bot `DarknessVisionModifiers` + `LightProbes` (`1.2s`, skipped in bright outdoor daylight), per-`(bot, target)` foliage raycasts (`0.65s`, `75m` cap), and `BotGearPerception` equipment scans (`12s`, invalidated on scavenge).
  - Deduplicated per-frame gunshot tracking and added `0.45s` per-`(bot, source)` wall-occlusion raycast caching in `BotFairHearingPatch`.
  - Throttled `BotCalcGoal.CalcGoalForBot` active-threat scoring to `0.35s` when the current target is alive, and balanced open-map `BotMaxPvE` caps (Customs `34 -> 28`, Woods `38 -> 32`, Shoreline `35 -> 30`, Interchange/Reserve/Lighthouse `-> 29`).
- **Bots Running Position-to-Position & Prone-Crawling Across the Map (`RealisticBotsTacticalRoamLayer`, `RealisticBotsMoraleLayer`, `BotFleeController`, `BotMoralePatch`, `BotMedSurvivalHelper`):**
  - Added `BotFleeController.EnsureStandingUp` (`BotLay.GetUp(false)`) whenever BigBrain morale/roam layers start, move, or stop. This stops bots that went prone in combat from crawling across the map.
  - Removed blacked-leg-only permanent disengagement (`IsCriticallyCrippled` now triggers extract only at `<25% HP` or untreated heavy bleed, and Assault PMCs now always carry at least 1 painkiller), stopping healthy armed PMCs from limping/extracting for minutes after winning a fight.
  - Retuned `TacticalRoam` (`campThreshold` `5.5s/11s -> 22s/32s`, cooldown `18–28s`, `calmDuration >= 12s`, `32m` combat yield) and combat morale (`ScavHitPanicChance` `0.45 -> 0.25` only below `70% HP`, `RetreatHeal` only below `48% HP` beyond `18m`, removed blind PMC hit-flee) so bots hold angles and fight instead of jogging away.
- **Bots Freezing After a Kill (`BotFairHearingPatch`, `BotTargetPriorityPatch`, `BotFleeController`, `BotWeaponScavenger`, `RealisticBotsMoraleLayer`):**
  - Stopped `BotFairHearingPatch`, `BotTargetPriorityTracker`, and `TrySwitchToCloserVisibleThreat` from overwriting `BotMemory.GoalEnemy` with unseen (`!IsVisible && !HaveSeen`) targets behind walls.
  - Cleared dead `LastKnownThreatPlayer` records in `TryGetRecentThreatPosition` so bots stop staring at or placing danger points on corpses they just killed.
  - Fixed `BotWeaponScavenger.RefreshAndSwitchWeapon` not to clear `IsWeaponReady = false` mid-transition, called `BotOwner.MovementResume()` on BigBrain layer exit, and tightened post-combat `RepackMags` (`>=18s` calm, `6s` max) and `RetreatHeal` (`0.95s` no-start abort, `5s` max).

- **Dedicated Hemostatic, Bandage & Splint Usage (`BotMedSurvivalHelper`, `BotFleeController`):** bots now directly apply dedicated tourniquets/hemostatics (`CALOK-B`, `CAT`, `Esmarch`), bandages, and splints via `HealthController.ApplyItem` (and refresh `BotFirstAid` when a medkit runs low like `12/400` AFAK) instead of ignoring bandages/tourniquets and draining medkits for heavy bleeds.
- **Dry Bot Stuck-Crouch Safety Net (`BotOutOfAmmoPatch`, `BotFleeController`, `BotExfilHelper`, `RealisticBotsMoraleLayer`):** forced fresh ammo check in `BotOutOfAmmoPatch`, added a periodic empty-weapon safety check in `TickBot` so dry bots never park crouched in vanilla cover, added stuck detection to `UpdateFlee`, kept `UnSpawnPoint` fallbacks >= 35m away, and made extract hold break away if a hostile approaches within 22m.
- **Zero-Interop Vision & Per-Frame Hot-Path Caching (`BotNightAndFoliageVisionPatch`, `BotGearPerceptionPatch`, `BotTargetPriorityPatch`, `RealisticBotsTacticalRoamLayer`):** cached final `EnemyInfo.GetVisibilityChangeSpeedK` multipliers by native pointer (`0.50s`), throttled `LookSensorSafetyPatch` transform checks (`0.35s`), moved `CalcGoalForBot` and `TacticalRoam.ShouldRoam` throttles ahead of IL2CPP property reads, and staggered `TickBot` phase across bots.

## [2.1.0] - 2026-12-26
### Added
- **Friendly-Fire Prevention & Firing-Lane Sidestep (`BotFriendlyFirePatch`, `EnableFriendlyFireGuard`):** guards both `ShootData.Shoot()` and mid-burst `ShootData.ManualUpdate()` (10 Hz) with a fast geometric safety cylinder over squadmates and nearby non-enemy bots (`0.62m` radius), cancelling/interrupting bursts when a teammate crosses the line of fire and issuing a short lateral NavMesh sidestep after `0.55s` to clear the lane.
- **Smart Active-Threat Target Priority (`BotTargetPriorityPatch`, `EnableSmartTargetPriority`):** tracks live hits (`BotMemory.GetHit`) and nearby hostile gunfire (`BotMemory.SetUnderFire`, `BotFairHearingPatch`), immediately switching PMCs, bosses, and scavs off passive observers onto enemies actively shooting or damaging them, and re-scoring `BotCalcGoal.CalcGoalForBot` with `1.6s` hysteresis to prevent crossfire spin-thrash.
- **Realistic Night, Indoor Darkness & Foliage Vision (`BotNightAndFoliageVisionPatch`, `EnableNightAndDarknessVision`, `EnableFoliageVisionPenalty`):**
  - Combines outdoor sky light (`TOD_Sky` / `HourServer`), EFT dark-zone triggers (`BotLight.IsInDarkPlace`), indoor state (`AIData.IsInside`), and baked Unity `LightProbes.GetInterpolatedProbe` luminance so naked-eye bots have realistic reduced vision at night and inside unlit buildings (Interchange MEGA, dark warehouses, bunkers, unlit rooms) while preserving active NVGs, weapon/head thermal optics (`ThermalVisionComponent`), tactical flashlights, cultist/Zryachiy night specialists, CQB silhouettes, and target giveaways (flashlights, flares, unsuppressed gunfire).
  - Applies cached `4 Hz` foliage occlusion (`AIData.FoliageIntersectionPercent` + `LayersMaskController.Foliage` linecast) to stop X-ray beaming through dense bushes beyond CQB unless the target fires or the bot has a thermal optic.
- **Global Server `DisableLookThroughGrassGlobally` (`RealisticBots.Server`):** disables vanilla `Look.LookThroughGrass` across all managed bot roles (Scavs, PMCs, Raiders, Rogues, Bosses) by default unless explicitly overridden.
- **CQB vs Open Map Loadout Split & Night Raid Equipment (`PmcModCatalog`, `PmcArchetypeEngine`, `PmcArchetypePatches`):**
  - Automatically detects night raids (`factory4_night`, `laboratory_dark`, `RaidConfiguration.IsNightRaid`, and `WeatherHelper.IsNightTime`) and equips night PMCs with NVG-compatible helmets, complete NVG chains (`Togglable.On = true`, never bare mounts), night thermal scope rolls (`ECHO1`, `REAP-IR` + mount, `FLIR`, `Shakhin`, `T12W`, keeping `T-7` excluded), 85–95% suppressors, and active weapon flashlights/lasers (`LightIsActiveNightChancePercent = 85`, attaching side rails such as AK-12 `mod_mount_001` when needed).
  - Separates CQB maps (`factory*`, `laboratory*`, `labyrinth`, `terminal`) from Open maps: CQB Assault & LonePro PMCs use compact CQB weapon pools, **1x collimators/holos only** (no 4x/sniper scopes on Factory/Labs), 80–90% suppressors (filtered directly on `mod_muzzle`), high-ergo foregrips, and 95–100% flashlight/laser combos when not running thermal.
- **Strict Faction Weapon Authenticity & Russian LMGs (`pmc_archetypes.json`):** split all 4 archetypes (`Assault`, `Recon`, `Stranded`, `LonePro`) into strict `BEAR` and `USEC` pools; removed all non-RF/NATO weapons (`NL545`, `Mk47 Mutant`, `RD-704`, `UZI`, etc.) from BEAR and added authentic Russian LMGs (**PKM, PKP, RPK-16, RPD, RPDN**).
- **Weighted Ammo Rarity Tiers & Assault Loot Rebalance (`AmmoWeights`):** reduced Assault PMC loot by ~20% (leaner magazine/grenade/consumable counts) and introduced rarity-weighted ammo tiers per caliber, removing ultra-rare AP spam (`M995`, `SSA AP`, `MAI AP`, `Igolnik`, `BS`, `M61/M993`, `PBP`) from regular Assault PMCs and pistols while keeping high-tier AP rare on `LonePro`.
- **Staggered Multi-Map PMC Wave Tuning (`AdditionalPmcWavesByMap`):** trimmed Factory PMC density by ~20% (`MaxBotCap 20 -> 16`, 6 staggered waves) and added staggered mid-raid PMC reinforcement waves (+25–30% total PMCs across Customs, Woods, Shoreline, Interchange, Reserve, Lighthouse, Streets, Labs, and Ground Zero) to keep raid-start CPU load smooth.

### Fixed
- **Opposing PMC Factions Not Fighting Each Other (`ApplyPmcHostility` + `BotPmcFactionHostilityPatch`):** enforced 100% `AlwaysEnemies` between `pmcBEAR` and `pmcUSEC` (plus PMCs vs Scavs) across `PmcConfig.HostilitySettings`, `BotType.Mind.EnemyBotTypes`, all playable location `AdditionalHostilitySettings` tables (including `Sandbox`), and a client-side safety net in `BackendAdditionalHostilityMainCheckHostilityRule` (own squadmates remain protected).
- **SPT 5.0 Pre-Baked `EquipmentBuilds` / `WeaponBuilds` Bypass & Thermal Blacklist:** bypassed pre-baked helmet builds that spawned bare `TATM` mounts without NVGs, filtered `WeaponBuilds` for CQB/suppressor/thermal constraints, un-blacklisted `REAP-IR`/`FLIR` from SPT's default PMC `mod_scope` blacklist, and forced `100%` spawn chances on all stock/grip slot variants (`mod_stock_000`, `mod_stock_001`, `mod_stock_akms`, `mod_stock_axis`, `mod_pistol_grip_akms`) so rifles never spawn missing stocks.

## [2.0.1] - 2026-12-26
### Fixed
- **Finite Bot Ammo on SPT 5.0 (`RealisticBots.Server`):** SPT 5.0 introduced per-role/per-weapon `BotGeneration.Items.SecureAmmoStacks` (10–27 hidden stacks in `SecuredContainer` across 61/72 bot types) which bypassed `BotConfig.SecureContainerAmmoStackCount = 0`. `BotPatchEngine.ApplySecureAmmoStacks` now clamps `SecureAmmoStacks` across all non-excluded roles while respecting `CapOnly` and `DryRun`.
- **Per-frame `LookSensor.UpdateLook` NRE spam & raid-end `BaseLocalGame.CleanUp` NREs (`RealisticBots.Client`):** replaced unsafe `BotLeaveData.RemoveFromMap()` calls in `BotExfilHelper` (which destroyed bot `GameObject`s asynchronously without cleaning up `BaseLocalGame._players` or active `LookSensor` tasks in SPT 5.0 LocalGame) with safe low-profile extract hold, and added `LookSensorSafetyPatch` to guard `LookSensor.UpdateLook` against destroyed `BifacialTransform`s and unregister orphaned sensors from `AITaskManager`.
- **Tactical mag-repack self-transfer error spam (`LoadMagOperation: Error: Cannot transfer`):** `BotWeaponScavenger.TryFindRepackPair` now excludes cartridges seated inside `StackSlot`/`Magazine`/`Weapon` containers returned recursively by `GetAllItems()` and skips magazines seated inside stashed weapons.
- **Strict compatible ammo detection & duplicate weapon-switch guard:** `HasAmmoForWeapon`, `TryInspectCorpse`, and `DropUselessEmptyMags` no longer treat incompatible same-caliber magazines (e.g. 9x19 pistol mags for an UZI) or rounds inside them as usable ammo for another firearm; `BotNoAmmoSelectorPatch` and `RefreshAndSwitchWeapon` also skip redundant `TryChangeToSlot` calls when `HandsController.Item` already holds that weapon (eliminating `OnWeaponTaken fail` log errors).

## [2.0.0] - 2026-12-26
### Changed (SPT 5.0.0 / Unity 6 / IL2CPP Port)
- **Server (`SPTushonka.Server.Core 5.0.0`, `~5.0.0`):** updated packages and metadata to SPT `5.0.0`, dropped legacy `bear`/`usec` bot types (keeping `pmcbear`/`pmcusec`), removed deprecated `PmcConfig.CustomPmcWaves` assignment (writing directly to `Location.Base.BossLocationSpawn`), added SPT 5.0 map support (`icebreaker`, `sandbox_start`, `lighthouse2`, `terminal`, `factory_event`, `laboratory_dark`, `laboratory_event`), and added recursive required-mod seeding + `100%` structural `WeaponModsChances` guarantees so SPT 5.0 `BotWeaponGenerator` builds all archetype weapons with zero missing-slot warnings.
- **Client (`net10.0`, BepInEx 6 / IL2CPP, `BigBrain 2.0.0`):** migrated plugin entry point from `BaseUnityPlugin` to `BasePlugin` + `Load()`, converted all Harmony patches to `SPTushonka.Reflection.Patching.ModulePatch` (`SPT0014` compliant), replaced `ConditionalWeakTable<BotOwner, T>` with IL2CPP-safe `BotIdStateStore<T>` keyed by `BotOwner.Id` with raid-start cleanup (`BotRaidResetPatch`), replaced reflection field access in `LookSensor` with direct interop properties, updated `BotsGroup.Member` casts for `IBotOwner`, moved spawn effects to first-tick application (`SPT0001`), switched quick-reload hook to `ClientFirearmController` (`SPT0002`), removed shared-empty `ShotMisfired` hook (`SPT0003`), and switched squad-death morale to `Player.OnDead`.
- **Full Cloud CI/CD Release Pipeline:** GitHub Actions now builds BOTH `RealisticBots.Server` and `RealisticBots.Client` (via SP-Tushonka NuGet `EscapeFromTushonka.GameLibs 1.3.5.1` + `BigBrain 2.0.0`), runs all 20 tests, packages the SPT 5.0 zip, and submits it to VirusTotal automatically on tag push.

## [1.0.0] - 2026-12-26
### Added
- **Four Realistic PMC Archetypes (`pmc_archetypes.json`):** `Assault` (strict BEAR RF / USEC NATO gear split), `Recon` (open maps only, excluded on Factory/Labs/Labyrinth), `Stranded` (mixed battered gear), and `LonePro` (solo elite with suppressed rifles, top AP ammo, stims, and full med/food/water kit). Preserves native `pmcBEAR`/`pmcUSEC` roles for kill quests and dogtags, disables level-based gear scaling, and disables random junk spawn loot.
- **Optional `WTT-Armory` & `WTT-ContentBackport` Support:** startup item validation + automatic default-preset mod-tree seeding into PMC bot tables (`SeedPresetModsIntoBotType`) for zero `BotWeaponGenerator` warnings.
- **Factory War Waves & Map Bot Cap Overrides:** configurable `MapBotCapOverrides` and `CustomPmcWavesByMap` for active Factory firefights.
- **Tactical Roam & Gunfire Investigation (`RealisticBotsTacticalRoamLayer`, BigBrain priority `12`):** pulls idle PMCs and Scavs out of spawn rooms and bathrooms to patrol the map and investigate nearby live gunshots (`85m` PMCs / `38m` Scavs), with squad spread (`3.5–5.5m`) and instant combat yield.
- **Active Flank & Rear Target Switching (`EnableActiveTargetSwitching`):** breaks vanilla tunnel vision when a closer hostile shoots or sprints behind a bot.
- **100% PMC Hostility & Anti-AFK Calibration (`ForceAllPmcsHostile`, `TunePmcResponsiveness`):** fixes SPT's 15% friendly same-faction PMC chance, cuts vanilla spawn sensor blindness (`7.8s -> 1.0s`), reduces patrol camping timers (`72–325s -> 10–40s`), and raises rear close-panic hearing radius (`1m -> 10m` for PMCs/Raiders/Rogues, `7m` for Scavs).
- **Local PMC Loadout Visualizer (`tools/pmc-visualizer/`):** offline-icon browser UI for inspecting and editing archetype pools.
- **Release CI/CD & Forge Publisher:** GitHub Actions CI (`ci.yml`), VirusTotal v3 release scanner (`release.yml`), local SPT 4.1 release packager (`scripts/build-release.ps1`), and Playwright Forge publisher (`scripts/publish-forge.cmd`).

### Fixed & Optimized
- **Dry weapon ping-pong & 35s combat memory (`Client v0.9.0`):** direct switch to loaded firearm slot (`BotNoAmmoSelectorPatch`), block vanilla switching back to dry guns (`BotPreventDrySlotSwitchPatch`), live `EnemyInfos` CQB threat guard during healing/repacking, and threat-angle facing in cover.
- **Hearing & morale calibration (`Client v0.10.0`):** skipped CQB wall occlusion inside `7.5m`, raised default hearing multipliers (`0.78 / 0.72`), deduplicated `GrenadeShock` across limbs (`4.5s` cooldown), prevented `99% HP` scav hit panic and `81% HP` light-bleed retreat mid-fight.
- **Hot-path performance (`Client v0.10.1`):** throttled `TacticalRoam` `IsActive()` to `2 Hz` and CQB linecasts to `4 Hz`, replaced `FieldInfo.SetValue` in `LookSensor` with zero-alloc `FieldRefAccess`, added `0.6s` hit-invalidated medical status caching, cached lowercase role strings, and fast-filtered `LootItems` before `NavMesh.SamplePosition`.

## v0.8.0 (Client) - 2026-12-25
### Fixed
- **`RetreatHeal` loop spam (88x in a single raid):** `TryHandleMedicalNeed` and `BotMoralePatch` now enforce `CanAttemptHealNow` (`NextHealTime` cooldown) before triggering `RetreatHeal`, and `HasUsableHealOrBleedMed` checks actual treatment capability (`HeavyBleeding` vs `LightBleeding` vs HP medkit), which unlocks `SeekMeds` and crippled `Extract` when a bot lacks the right med.
- **Tube-fed shotgun `Reload stress` spam:** added a `12s` per-bot cooldown in `BotReloadStressPatch` so shell-by-shell shotgun reloads roll tremor once per reload instead of per shell.

### Added
- **Punish Player Reload / Heal / Dry-Click / Jam (`BotPunishPlayerVulnerabilityPatch`, `EnablePunishPlayerVulnerability`):** patches `Player.FirearmController` (`ReloadMag`, `QuickReloadMag`, `ReloadWithAmmo`, `DryShot`, `ShotMisfired`) and `Player.MedsController.Spawn`. Up to 2 nearby aggressive bots that already know about the player (`GoalEnemy`) and can hear it (attenuated by walls and headgear deafness) rush with `Berserk` + push callout (`18s` per-bot cooldown).
- **Tactical Squad Cover-Fire Pairing (`EnableSquadCoverFire`):** when a squadmate retreats to heal (`RetreatHeal`) or scavenge a weapon (`SeekWeapon`), the closest healthy armed ally within `18m` gets `HoldLineUntil` (prevents panic fleeing), brief `Berserk`, and `CoveringAlly` voice callout (`Covering` / `Suppress` / `HoldPosition`).

## v0.7.0 (Client) - 2026-12-25
### Fixed
- **Blinking weapons on source corpses:** switched all `ItemManipulator.Move`, `QuickFindAppropriatePlace`, and `Magazine.Apply` calls to `simulate: true` + `TryRunNetworkTransaction` callbacks so source corpse UI slots update cleanly without stuck pending icons.
- **AFK crouch freeze after looting / `RetreatHeal`:** added an in-flight transaction guard (`_txInFlight` with `4.5s` safety timeout), refreshed `BotWeaponSelector` (`UpdateWeaponsList` + `IsWeaponReady = false` + `TryChangeToSlot`/`SetSlotItem`) only inside completion callbacks, aborted `RetreatHeal` if healing fails to start (`1.1s`) or if an armed enemy closes within `10m` with line of sight.

### Added
- **Smart Weapon Rotation (`EnableSmartWeaponRotation`):** dry PMCs stash their empty primary gun into their backpack when space permits (else drop it via `ThrowItem`), equip the scavenged loaded weapon directly into `FirstPrimaryWeapon`, and drop up to 2 empty incompatible mags to free vest/pocket space.
- **Post-Combat Gear Upgrade (`EnableCombatGearUpgrade`):** calm bots with ruined armor (`<25%` durability) or low-tier scav guns (`<=10`-round mag) swap for intact armor (`>=55%`) or loaded rifles on nearby corpses (`<=18m`).
- **Dynamic Headgear Vision & Hearing (`BotGearPerceptionPatch`, `EnableDynamicGearPerception`):** inspects equipped and lowered `FaceShieldComponent` (`Narrow`/`Wide` + visor cracks `Hits >= 2`), helmet `ArmorComponent.Deaf` (`EDeafStrength`), and active `EquipmentSlot.Earpiece` across all bots (bosses, PMCs, scavs), scaling `LookSensor.VisibleDist`/`ClearVisibleDist`/`VISIBLE_ANGLE` and `BotFairHearingPatch`.
- **Tactical Magazine Repacking (`EnableTacticalMagRepack`):** calm bots (`>10s` out of combat) crouch in cover and pack loose compatible rounds into partial magazines via native `Magazine.Apply(..., 1, simulate: true)` at ~1.5 rounds/sec, cancelling immediately on enemy contact.
- **Crippled / Blacked-Leg Survival & Med Scavenging (`BotMedSurvivalHelper`, `EnableCrippledSurvival`):** bots with blacked legs, heavy bleeds, or `<30% HP` take painkillers/stimulators/FirstAid in cover, search nearby corpses/ground for painkillers or medkits (`SeekMeds`, `<=35m`) when empty, and disengage to `Extract` when critically crippled with no meds available.

## v0.6.0 (Client) & v0.3.0 (Server) - 2026-12-25
### Fixed
- **Dry-bot yo-yo flee loop:** dry non-melee bots now stay `IsDryDisengaged` inside the `BigBrain` state machine instead of clearing intent after `10s`/`24m` and walking back to their combat position with an empty gun.
- **Squad conga-line fleeing:** `TryPickCoverFleePoint` uses EFT's native cover graph (`BotCoversData.GetClosePoints`) with squadmate spacing and jittered multi-distance NavMesh fallbacks, plus `Steering.LookToMovingDirection()`.
- **Broken `SeekCorpse` -> `LootingBots` handoff:** replaced passive corpse-arrival handoff (which could never trigger `LootingBots` while `!IsPeace` at priority `4`/`5`) with real `BotWeaponScavenger` weapon/ammo inspection and direct `ItemManipulator` pickup/equip.
- **Wrong-caliber ammo false positives:** `HasCompatibleAmmo` now checks magazine slot compatibility (`Slot.CheckCompatibility`) and matching weapon `AmmoCaliber` instead of treating any random looted bullet/mag as usable ammo.
- **`BigBrain` priority conflict:** lowered `RealisticBotsMoraleLayer` priority from `88` to **`76`** so vanilla `AvoidDangerLayer` (`80`), `ExfiltrationLayer` (`79`), and `MalfunctionLayer` (`78`) always take precedence.
- **Wrong/missing brain names in `SupportedBrains`:** fixed `FollowerGluharSecurity` -> `FollowerGluharProtect` and added `BossZryachiy`, `Fl_Zraychiy`, `SctPredvst`, `PrizrakSt`, `TagillaFollower`, `Obdolbs` (verified against EFT `4.1.7`).
- **`BotSquadMoralePatch` false triggers:** added `if (!ally.IsDead) return;` guard on `BotsGroup.RemoveAlly` so despawns/extractions do not trigger ally/boss-killed panic.
- **`RetreatHeal` premature cancel:** crouching bots stay in cover while `BotOwner.Medecine.Using` is active (up to `9s` cap) before releasing BigBrain control.
- **`Surrender` posture:** cornered unarmed cowards now crouch (`SetPose(0f)`), switch to melee (dropping empty-gun aim), look away, and transition to scavenge/extract once the threat backs off.
- **`BotMoralePatch` threat origin:** stopped falling back to `damageInfo.HitPoint` (on the bot's own body); derives origin from shooter, `MasterOrigin`, or incoming shot direction.
- **Stealth & solo voice chatter:** silenced stealth cultists and Zryachiy in `BotVoiceMap`, and filtered squad-only callouts (`CoverMe`, `HoldPosition`, `Covering`, `NeedHelp`) when `MembersCount <= 1`.
- **Server version logging:** `RealisticBotsPatcher` now logs the assembly version dynamically instead of hardcoded `v0.2.0`.

### Added
- **Direct Weapon & Ammo Scavenging (`BotWeaponScavenger`):** dry bots scan nearby corpses and loose ground items (`ScavengeSearchRadiusMeters = 45m`) for loaded weapons or compatible mags/ammo, sprint there, crouch for `1.5s`, equip the loaded weapon (+ up to 2 spare compatible mags from corpses), refresh `BotWeaponManager`/`Selector`, and shout `BackInFight`.
- **Dry-Bot Raid Extraction (`BotExfilHelper`):** when no usable weapon/ammo is available, dry bots disengage permanently, select an open reachable exfiltration point away from the threat (`ExfiltrationController` / `UnSpawnPoints`), traverse tactically (opportunistically grabbing loaded weapons passed en route), and despawn cleanly via `BotLeaveData.RemoveFromMap()`.
- **Smart Sound-Type & Wall-Occlusion Fair Hearing (`BotFairHearingPatch`):** patches `BotHearingSensor.OnSoundPlayed` with separate multipliers for `step` (`0.55x`), `silencedGun` (`0.85x`), and `gun` (`0.95x`) plus `Physics.Linecast` solid-wall occlusion (`0.65x`).
- **Suppression Morale (`BotSuppressionPatch`):** patches `BotMemory.SetUnderFire` to apply brief tremor and suppression callouts to scavs/Reshala/guards under near-miss gunfire.
- **Dynamic Helmet-Hit Contusion (`BotMoralePatch`):** surviving a head/helmet armor hit or ricochet applies brief contusion + tremor (default spawn contusion chances lowered to `0.0` in favor of dynamic combat contusion).
- **Server `DisableRandomItemDrop` (`v0.3.0`):** clears `Patrol.DO_RANDOM_DROP_ITEM` across managed roles (`BotPatchEngineTests`: `8/8` passing).

## v0.5.0 (Client) - 2026-12-25
### Changed
- Migrated fleeing, retreating to heal, dry corpse-seeking, and cornered surrender into a native `DrakiaXYZ-BigBrain` layer (`RealisticBotsMoraleLayer` + `RealisticBotsMoraleLogic`, priority `88`, `34` bot brains).
- Added hard BepInEx dependency on `xyz.drakia.bigbrain`.
- Stripped direct `Mover.GoToPoint` calls out of `UpdateManual` so the mod no longer fights vanilla AI or `Looting Bots`.
- Removed duplicate `EnablePostCombatScavenge` behavior (left to `Looting Bots`'s native `BigBrain` layer).

## v0.4.1 (Client) - 2026-12-25
### Fixed
- Eliminated in-raid CPU/GC hot loops: increased bot tick interval from `0.5s` to `1.5s`, cached `HasAnyAmmoLeft` for `2s`, re-scanned inventory only on dry/reload/selector events, capped `NavMesh.SamplePosition` probes from `9` to `3`, and added `8s` dry-handler / `4s` repath cooldowns.
- Increased voice cooldowns (`FirstContact`, `LostVisual`, `Reloading`) to reduce repetitive chatter.
- Disabled `EnablePostCombatScavenge` by default to prevent conflicts with `Looting Bots`.

## v0.4.0 (Client) - 2026-12-25
### Fixed
- Fixed silent `StackOverflowException` crash caused by calling `BotWeaponInfo.CheckHaveAmmoForReload()` (which calls `BotReloadMagazine.CanReload` -> `GetMagazineForReload` -> infinite recursion). Replaced with a pure direct equipment/inventory scan plus `[ThreadStatic]` re-entrancy guard.

### Added
- 7 dynamic combat scenarios (each toggleable in BepInEx `F12` under `Scenarios`):
  1. Wounded tactical retreat and `FirstAid` self-heal (`<60%` HP).
  2. Squad morale reactions on boss/ally death (`BotsGroup.RemoveAlly`: panic/tremor vs berserk).
  3. Cornered unarmed scav surrender/cower when no escape space exists.
  4. Post-combat scavenging toward nearby fresh corpses.
  5. Grenade/explosion shock (`DoContusion`, `Tremor`, shout, retreat).
  6. Nearby aggressive enemy push (`Berserk` + shout) when an enemy runs completely dry.
  7. Dry bot seeks nearest corpse to rearm (via `Looting Bots`), then returns to combat once ammo is detected again.
- Expanded `BotVoiceMap` with loot, heal, ally-down, boss-down, grenade shock, surrender, push-dry, and back-in-fight phrases.

## v0.3.0 (Client) - 2026-12-25
### Added
- Active NavMesh fleeing controller (`BotFleeController`) using the real threat position for `SetPanicPoint`.
- `BotNoAmmoSelectorPatch` preserving sidearm switching while ammo remains in another firearm slot, stopping endless empty weapon cycling, and triggering melee rush + `Berserk` for Tagilla/Killa/Kolontay when completely dry.
- Contextual `BotVoiceMap` (`EPhraseTrigger` pools with per-bot cooldowns).
- HP-ratio-aware hit panic and wounded PMC retreat.

## v0.2.0 (Server + Client) - 2026-12-25
### Added
- **Server:** finite bot ammo via `BotConfig.SecureContainerAmmoStackCount = 0` (`EnableFiniteAmmo` toggle in `config.json`), removing SPT's `20` hidden ammo stacks inside bots' `SecuredContainer`.
- **Client:** native `ActiveHealthController.Tremor` on spawn, `BotMoralePatch` (`BotMemory.GetHit` panic/tremor/berserk with cooldown), `BotOutOfAmmoPatch` + `BotReloadStressPatch`, and `BotFairHearingPatch` (`BotHearingSensor.IsSoundHeard` scaling, default `0.65x`).

## v0.1.0 (Server + Client) - 2026-12-25
### Added
- **Server (`net10.0`, SPT `4.1.x`):** `BotPatchEngine`, `config.json` covering all `57` SPT `4.1.7` bot roles (`44` managed across `16` groups, `13` excluded), `CapOnly` clamping, `DryRun`, config validation warnings, `Energy`/`Hydration` tuning, `BotReload` skill normalization, baseline `Core`/`Aiming`/`Look` difficulty limits (including `MiddleDist`, `VisibleDisnaceWithLight`, `LookThroughGrass`), and `7` xUnit tests.
- **Client (`netstandard2.1`, BepInEx 5.4):** `DisableKollontayMisfirePatch` (`ActiveHealthController.AddMisfireEffect`), `BotSpawnEffectsPatch` (`Pain`, `Contusion`, arm `Fracture`, optional `LightBleed`, PMC `PainKiller`) using `ConditionalWeakTable`.
