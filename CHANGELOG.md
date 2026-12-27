# Changelog

All notable changes to `RealisticBots` are documented in this file.

## [1.2.0] - 2026-12-27 (SPT 4.1.7 Backport of v2.3.0)
### Added
- **Data-Driven Boss Archetype Engine (`boss_archetypes.json`, `BossArchetypeEngine`, `BossArchetypesConfig`):** Tagilla (`bosstagilla` / `bosstagillaagro`) receives 4 dark Class 5-6 big-caliber archetypes (`HeavyBreacher`, `Juggernaut`, `BrothersMaskJuggernaut` with Killa Maska-1SCh KE + visor without welding mask clipping, `Berserker`), 5-6 spare mags, guaranteed medkits/tourniquet/stims (with grenade-eviction fallback so bosses never spawn without meds), and case-insensitive role resolution. Optional `BossSpawnChanceOverride` defaults to `Enabled: false`.
- **Organic Voice Chatter & Banter (`BotVoiceMap`, `BotVoiceChatterPatch`):** direct 6-arg `Player.Say` with accurate `ETagStatus` masks (bypassing `BotTalk.TrySay` throttles), ambient patrol mumbling, ongoing combat chatter, standoff taunts, boss war cries, kill/grenade/malfunction/injury/noise callouts, squad acknowledgments, and reactive replies to player `F1` or enemy voices (16m anti-crowd window, configurable `EnableCombatChatterAndBanter` and `VoiceChatterFrequency` in F12, automatically deferred to SAIN).
- **Realism Combat & Perception Patches:**
  - `BotFlashlightDazzlePatch`: active visible flashlight glare & NVG whiteout blinding (up to 38m, `FlashlightBlinded` voice cue, thermals unaffected).
  - `BotAntiAdsEspPatch`: blocks unseen/behind-back ADS sixth-sense alerts (`BotEnemyLookData`).
  - `BotTurnLimitPatch`: caps `BotSteering` turn speeds (`215 deg/s` baseline), blocks >32° mid-spin sideways shots, adds `0.28s` shoulder-settle delay on >100° flank snaps (automatically deferred to SAIN).
  - `BotWeaponMalfunctionPatch`: realistic durability (<93%) and overheat malfunction floors strictly for AI bots (18s per-bot jam cooldown, never alters player guns).
- **Server Realism Calibration (`BotPatchEngine`, `config.json`):** `boss_juggernaut_600` (600 HP, Head 40 for `bosstagilla` / `bosstagillaagro`), `SkillCaps` elite RPG skill normalization, `core.json` tweaks (`VERTICAL_DIST_TO_IGNORE_SOUND` 116m -> 14m, `MOVING_AIM_COEF` floor 0.45), `bot.json` equipment fixes (daytime NVGs off, tactical lasers on tactical/boss roles, night & Tagilla Factory lights, pristine durability normalization), Rogue (`exusec`) & movement/aim-punch/drop-shot/turn-speed bounds, PMC difficulty tier spread, and `DisablePmcWeaponEnhancements`.
- **Automatic Mod Compatibility (`ModCompatibility` + Server APBS/Gravity detection):** BepInEx 5 `Chainloader.PluginInfos` detection for **Fika** (`com.fika.core`: pauses remote clients, pauses host corpse/repack mutations for co-op sync, enables multi-human vulnerability pushes), **ORBIT** (defers `TacticalRoam`, `CombatGearUpgrade`, `ExtractWhenDry`), **Questing Bots** (defers `TacticalRoam`), and **SAIN** (defers `TacticalRoam`, `FairHearing`, `VoiceChatterAndBanter`, `TurnSpeedLimit`). Server auto-defers loadouts to APBS/Gravity, waves to Gravity, and HP pools to APBS when `normalizedHealthPool.enable = true`.
- **Performance & Dry-Bot Overhaul:** `BotLootIndex` (amortized 64-item/tick spatial index), zero-alloc `GetCachedActiveBots()`, `BotIdStateStore<T>`, `EnsureStandingUp`, `<25% HP` / heavy-bleed extract gate, unseen `GoalEnemy` guard, dedicated hemostatic/bandage/splint treatment, indoor-only `LightProbes` + 22m dim vision floor, `LookSensorSafetyPatch` `BotState != Active` guard, `RigAndPocketSlots`-only ammo check with `SupportsInternalOrChamberReload`, dry-to-dry slot-switch blocking, desperate CQB melee rush (including cornered dry bots at extracts `<= 7.5m`), and dry cover mag repacking.

### Fixed
- Kept SPT 4.1.7 compatibility strictly intact: omitted SPT 5.0-only bot roles (`config.json`), `GainSightCoef`, `DifficultyVariants`, `EquipmentBuilds`/`WeaponBuilds`, `SecureAmmoStacks`, `ETagFilter`, and `OnCough`/`OnTearGasCough`.
- Resolved obfuscated Mono EFT 4.1.7 component owner/player/prefab fields by reflection type scan (`BotReflectionHelper`).

## [1.1.0] - 2026-12-26 (SPT 4.1.7 Backport of v2.1.0)
### Added
- **Friendly-Fire Guard (`BotFriendlyFirePatch`, `EnableFriendlyFireGuard`):** stops squadmates and nearby friendly bots from shooting through each other in `ShootData.Shoot()` and mid-burst in `ShootData.ManualUpdate()`, with lateral NavMesh sidestepping when persistently blocked.
- **Active-Threat Target Priority (`BotTargetPriorityPatch`, `EnableSmartTargetPriority`):** tracks live hits and nearby enemy gunfire so bots immediately drop passive observers and engage whoever is actively shooting or hitting them (`BotCalcGoal.CalcGoalForBot` + `1.6s` hysteresis).
- **Night, Indoor Darkness & Bush/Foliage Vision (`BotNightAndFoliageVisionPatch`):** combines `TOD_Sky`/`HourServer`, `BotLight._isInDarkPlace`, `AIData.IsInside`, Unity `LightProbes` luminance, NVG/thermal/flashlight awareness, target giveaways (flashlight/flare/muzzle flash), and 4 Hz `LayersMaskController.Foliage` linecasts (`EnemyInfo.GetVisibilityChangeSpeedK`).
- **Global No-Grass Vision (`DisableLookThroughGrassGlobally`):** sets `Look.LookThroughGrass = false` across all managed bot roles by default.
- **CQB vs Open Map Loadouts & Night Gear Guarantor (`PmcModCatalog`):** splits PMC primary pools for CQB vs Open maps (1x collimators/holos only on CQB, higher suppressors & flashlights), detects live night raids (`NightMaps` + `RaidConfiguration.IsNightRaid` + `WeatherHelper`), un-blacklists REAP-IR/mount/FLIR on night rolls, sets `LightIsActiveNightChancePercent = 85` and `NvgIsActiveChanceNightPercent = 100`, and guarantees complete SPT 4.1.7 NVG chains (`Togglable.On = true`), thermal scopes (with NVG + flashlight fallback), and active flashlights (including side-rail mounts) via `EnsureNightAndCqbGearOnBot`.
- **Strict BEAR vs USEC Faction Pools & Weighted Ammo Tiers:** splits all 4 archetypes (`Assault`, `Recon`, `Stranded`, `LonePro`) into BEAR vs USEC weapon pools with Russian LMGs (`PKM`, `PKP`, `RPK-16`, `RPD`, `RPDN`), leaner Assault loot (~20% fewer mags/grenades/consumables), and rarity-weighted `AmmoWeights` removing ultra-rare AP spam.
- **Map PMC Wave Rebalance (`AdditionalPmcWavesByMap`):** trims Factory PMC wave density by ~20% (`MaxBotCap 16`, `BotMaxPvE 19`, 6 staggered waves) and adds staggered mid-raid PMC reinforcement waves (+25–30% PMCs) across all other major maps (preserving SPT 4.1.x `CustomPmcWaves` compatibility).
- **Multi-Layer PMC Faction Hostility (`BotHostilityPatch` + Server):** enforces 100% opposing PMC faction (`BEAR <-> USEC`) and `PMC <-> Scav` hostility across `PmcConfig.HostilitySettings`, `BotGlobalsMindSettings`, every playable location's `BotLocationModifier.AdditionalHostilitySettings` (including `Sandbox` and Scav `Neutral -> AlwaysEnemies`), plus a client `BotsGroup.IsPlayerEnemy` safety net protecting own squadmates.

### Fixed
- **Stockless rifles & required weapon mod slots:** seeds required weapon mod trees via `BotEquipmentModPoolService.GetRequiredModsForWeaponSlot` and forces `100%` spawn chances on all stock/pistol-grip slot variants (`mod_stock`, `mod_stock_000`, `mod_stock_001`, `mod_stock_akms`, `mod_stock_axis`, `mod_pistol_grip_akms`, `mod_pistolgrip_000`).
- **Magazine repack self-transfer & dry switch guard:** excludes cartridges inside `StackSlot`/magazines/weapons from `TryFindRepackPair`, `HasAmmoForWeapon`, and corpse scans, and skips redundant `TryChangeToSlot` calls when `HandsController` already holds the target firearm.
- **Safe extract hold & `LookSensor` guard (`LookSensorSafetyPatch`):** replaces destructive `BotLeaveData.RemoveFromMap()` with safe low-profile extract hold and guards `LookSensor.UpdateLook` against destroyed `BifacialTransform` references.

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
- **`RetreatHeal` loop spam (88x in a single raid):** `TryHandleMedicalNeed` and `BotMoralePatch` now enforce `CanAttemptHealNow` (`NextHealTime` cooldown) before triggering `RetreatHeal`, and `HasUsableHealOrBleedMed` checks actual treatment capability (`HeavyBleeding` vs `LightBleeding` vs HP medkit) — unlocking `SeekMeds` and crippled `Extract` when a bot lacks the right med.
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
- **Dynamic Headgear Vision & Hearing (`BotGearPerceptionPatch`, `EnableDynamicGearPerception`):** inspects actually equipped & lowered `FaceShieldComponent` (`Narrow`/`Wide` + visor cracks `Hits >= 2`), helmet `ArmorComponent.Deaf` (`EDeafStrength`), and active `EquipmentSlot.Earpiece` across all bots (bosses, PMCs, scavs), scaling `LookSensor.VisibleDist`/`ClearVisibleDist`/`VISIBLE_ANGLE` and `BotFairHearingPatch`.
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
- **Direct Weapon & Ammo Scavenging (`BotWeaponScavenger`):** dry bots scan nearby corpses and loose ground items (`ScavengeSearchRadiusMeters = 45m`) for genuinely loaded weapons or compatible mags/ammo, sprint there, crouch for `1.5s`, equip the loaded weapon (+ up to 2 spare compatible mags from corpses), refresh `BotWeaponManager`/`Selector`, and shout `BackInFight`.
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
