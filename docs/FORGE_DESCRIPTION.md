# Realistic Bots (SPT 5.0 / 4.1) — Forge Mod Page Description

> Copy-paste ready Markdown for The Forge (`sp-mod.com`).

## Overview

**Realistic Bots** is a full server + client (`BigBrain`) realism overhaul for **SPT 5.0.x** (`v2.3.0`, Unity 6 / IL2CPP) and **SPT 4.1.x** (`v1.1.0`) designed to make Scavs, PMCs, Raiders, Rogues, and Bosses fight, see, hear, run out of ammo, heal, and react like real operators — **standalone without requiring SAIN**, and with **zero-config automatic compatibility** for major SPT ecosystem mods.

Instead of inflated boss HP pools, infinite hidden reserve ammo, X-ray night/bush vision, and bots camping in spawn rooms for 5 minutes, Realistic Bots rebuilds bot survivability, PMC gear archetypes, situational awareness, and tactical combat survival from the ground up.

---

## What Changes?

### Server-Side (`RealisticBots.Server`)
- **Grounded Health Pools (`CapOnly: true`):**
  - Scavs `320 HP`, Sniper Scavs `360 HP`, Raiders `400 HP`, PMCs & Rogues `440 HP`, Elite Bosses `500 HP`, Tagilla Juggernaut `600 HP` (`Head = 40 HP`).
  - **All regular roles & elite bosses keep `Head <= 35 HP`** (Tagilla `40 HP`) so helmets, visors, and accurate headshots actually matter.
- **True Finite Bot Ammo:** strips SPT 5.0's hidden ammo stacks inside bot secure containers (`SecureContainerAmmoStackCount = 0` + per-role `SecureAmmoStacks` clamp across all difficulty variants). Bots only shoot the real magazines and loose ammo they carry.
- **4 Realistic PMC Archetypes (CQB/Open Split, Night Kits, Weighted Ammo Tiers):**
  - **Assault:** strict faction realism (BEAR = RF calibers, Russian LMGs like PKM/PKP/RPK-16/RPD, RF armor/helmets, GSSh-01, tactical dark balaclavas; USEC = NATO weapons, rigs, helmets, comms).
  - **Recon:** light DMR / sniper + sidearm/SMG on open maps only (excluded on Factory, Labs, Labyrinth).
  - **Stranded:** mixed worn cross-faction gear and improvised kits.
  - **Lone Pro:** solo high-threat operators with suppressed custom rifles, rare top AP ammo, stims, and full med/food/water kits.
  - **CQB & Night Awareness:** compact 1x-optic CQB builds on Factory/Labs; automatic NVG chains, suppressors, active flashlights/lasers, and rare thermal optics on night raids.
  - Preserves native `pmcBEAR` / `pmcUSEC` roles so **all PMC kill quests, dogtags, and voicelines work cleanly**.
  - Optional validated **WTT-Armory** & **WTT-ContentBackport** pools (auto-detected on startup; zero errors if not installed).
  - **Boss Archetype Overhaul & Optional 100% Boss Spawns (`boss_archetypes.json` — starting with Tagilla):** upgrades Tagilla (`600 HP`, `Head = 40`) into a true Factory juggernaut with 4 dark-industrial big-caliber CQB presets (automatic 12g shotguns, `ASh-12`, `RPDN`/`PKM`/`PKP`, `AK-103`/`AK-104`, `KS-23M`, `RSh-12` sidearm, 5–6 spare mags in black/grey 20–25-cell rigs, full-body Class 5–6 dark armor `Redut-T5`/`THOR IC`/`Korund-VM`/`Defender-2`/`6B13 KE`, guaranteed `AFAK`/`Salewa` + `CALOK-B` + stims, and a rare `16%` chance to wear his brother Killa's `Maska-1SCh` helmet + class-6 visor). Includes optional `BossSpawnChanceOverride` (`Enabled: false` by default) to force 100% or custom map boss spawn rates.
  - Staggered **multi-map PMC waves & balanced `BotMaxPvE` caps** for active raids with smooth frame times.
- **100% PMC Hostility, SPT 5.0 Preset & Skill Normalization (`72` roles):**
  - Enforces 100% hostility between BEAR/USEC PMCs and Scavs, disables `LookThroughGrass` globally, fixes vanilla spawn blindness (`7.8s -> 1.0s`), long patrol camp timers, `1m` rear-hearing radius, `116m -> 14m` vertical sound distance, daytime lowered NVGs (`82–100% -> 0%`), pristine 100% event-bot durability, elite 5000–5100 RPG skills (`RecoilControl`, `CovertMovement`, `BotSound`, etc.), over-tuned Rogues (`exusec`), drop-shots, and identical PMC difficulty tiers across all 72 SPT 5.0 roles.

### Client-Side (`RealisticBots.Client`, BigBrain)
- **Realistic Night, Indoor Darkness, Foliage & Flashlight/NVG Blinding:**
  - Combines sky light (`TOD_Sky`), EFT dark-zone triggers, indoor state, and indoor-only Unity `LightProbes` so naked-eye bots have reduced vision at night and in unlit interiors (without falsely blinding outdoor bots in overcast/shade) while preserving active NVGs, thermal optics, flashlights, cultist/Zryachiy specialists, and target giveaways (flashlights/flares/gunfire).
  - Applies cached foliage occlusion so bots cannot beam through dense bushes beyond CQB unless you fire or they run thermal optics.
  - Bright visible weapon flashlights aimed into a bot's eyes dazzle naked-eye bots in darkness/CQB and cause severe NVG whiteout blinding up to `38m` (thermal optics immune).
- **Anti-ADS-ESP, Turn-Speed Limits & Wear-Based Weapon Malfunctions:**
  - Disables Tarkov's sixth-sense ADS detection when aiming at an unaware bot from behind or while unseen.
  - Caps bot rotation speeds per role tier (`215 deg/s` baseline), blocks sideways mid-spin shots (`>32°`), and adds brief shoulder-settle aim delay (`0.28s`) after sudden `>100°` flank snaps.
  - Makes low weapon durability (`<93%`) and overheating trigger realistic weapon jams on AI bots (never alters human player jam odds).
- **Friendly-Fire Guard & Active Target Priority:**
  - Cancels/interrupts bursts when a squadmate or friendly bot crosses the firing lane and issues a lateral sidestep to clear the line of fire.
  - Immediately switches bots off passive observers onto whoever is actively shooting or damaging them, without overwriting `GoalEnemy` with unseen targets behind walls.
- **Combat Survival & Morale (`BigBrain` priority `76`, below Grenade Avoid `80` / Exfil `79` / Jam `78`):**
  - **No Dry Weapon Ping-Pong:** switches straight to a loaded pistol/secondary and blocks vanilla from cycling back to dry guns (or ping-ponging between two empty guns when carrying loose rounds or backpack mags).
  - **Desperate CQB Melee Charge & Dry Cover Repacking:** healthy dry combat bots (`>= 55% HP`) right next to an enemy (`<= 7.5m`) draw their melee weapon for a close-range charge instead of turning their back point-blank; dry bots in safe cover (`>= 20m`) carrying loose rounds and an empty rig/pocket mag pack rounds back into their magazine and rejoin the fight.
  - **Corpse Weapon & Ammo Scavenging:** completely dry bots search corpses/ground for loaded weapons or compatible mags, stash dry primaries in their backpack (or drop them), equip the trophy, and rejoin the fight.
  - **Dedicated Meds & Safe Retreat:** bots use dedicated tourniquets/hemostatics, bandages, splints, painkillers, and medkits; retreat to cover when badly wounded (`<48% HP` beyond CQB) while watching the threat angle, abort if rushed `<12m`, or loot corpses for meds when empty.
  - **Extraction & Surrender:** dry or critically crippled bots with no weapons/meds disengage cleanly; cornered unarmed Scavs crouch and surrender.
  - **Calm Post-Combat Behavior:** tactical mag repacking in cover and ruined-armor (`<25%`) / weak-scav-gun corpse upgrades.
- **Tactical Roam (`BigBrain` priority `12`) & Human Perception:**
  - Pulls idle bots out of spawn rooms to patrol and investigate nearby gunfire (`85m` PMCs / `38m` Scavs) with squad spread and instant combat yield.
  - **Organic Mumbling, Combat Chatter & Reactive Voice Banter:** direct `Player.Say` situational voices with patrol mumbling/coughing, ongoing firefight chatter and standoff taunts, boss war cries, kill/grenade/malfunction/injury callouts, squad acknowledgments, and live replies when you press `F1` or an enemy speaks nearby (Cultists/Zryachiy stay silent; tunable via `VoiceChatterFrequency` in `F12`).
  - Fair hearing (separate step / silenced / loud multipliers + wall occlusion beyond `7.5m`), dynamic headgear physics (lowered face shields, cracked visors, deafening helmets, active headsets), player-vulnerability pushes (reload/heal/dry-click, zero ESP), squad cover-fire, Kollontay aura disabled, helmet-hit contusion, grenade shock, and suppression tremor.
- **Performance-Engineered for SPT 5.0:** shared incremental `BotLootIndex`, cached vision/darkness/occlusion lookups, zero-allocation active-bot snapshots, and staggered ticks to prevent periodic stutters on large maps.

---

## Requirements & Mod Compatibility

**Automatic Mod Compatibility** is enabled by default (`AutoModCompatibility = true` in `F12`, `AutoDisableLoadoutsWithApbs = true` in `pmc_archetypes.json`). No manual config edits are required for supported mods.

| Mod | Compatibility | Automatic Behavior / Notes |
|---|---|---|
| **SPT `5.0.x`** | **Required** | `v2.3.0` targets SPT `5.0.x` (Unity 6 / IL2CPP). For SPT `4.1.x`, use `v1.1.0`. |
| **DrakiaXYZ-BigBrain (`>= 2.0.0`)** | **Required** | Hard dependency for `RealisticBots.Client` on SPT 5.0 (`>= 1.5.0` on SPT 4.1). |
| **DrakiaXYZ-Waypoints** | **Recommended** | Improves NavMesh coverage for roaming, flanking, and cover. |
| **APBS (Acid's Progressive Bot System)** | **Auto-Compatible** | Detected automatically on server startup (`AutoDisableLoadoutsWithApbs`, `AutoDeferHealthToApbs`). Defers PMC loadouts/presets to APBS automatically, and also defers bot HP pools automatically if APBS `normalizedHealthPool.enable` is `true` (otherwise Realistic Bots HP `Head <= 35` stays active). Finite ammo, hostility, responsiveness, waves, and full client AI stay active. |
| **ORBIT** | **Auto-Compatible** | Detected automatically on client startup. Defers `TacticalRoam`, `CombatGearUpgrade`, and `ExtractWhenDry` to ORBIT so macro routing, questing, looting, and exfil never conflict while combat morale, vision/hearing, friendly-fire guard, and target priority stay active. |
| **Fika (Co-op)** | **Auto-Detected (Beta)** | Zero hard dependency. Non-host remote clients automatically pause local bot AI hooks; hosts/headless automatically pause corpse-looting, gear-upgrade, and mag-repack inventory mutations to prevent co-op corpse desync while extending player-vulnerability pushes to all human teammates. *Note: multi-player co-op testing is ongoing — feedback welcome!* |
| **Questing Bots** | **Auto-Compatible** | Automatically defers `TacticalRoam` so both mods do not compete over idle PMC movement. |
| **SAIN** | **Auto-Compatible** | Automatically defers `TacticalRoam`, `FairHearing`, `VoiceChatterAndBanter`, and `TurnSpeedLimit`. Note that SAIN still owns its own vision/aggro brain layers. |
| **WTT-Armory / WTT-ContentBackport** | **Auto-Compatible** | Optional weapon/gear pools auto-detected and validated on startup; safely skipped if absent. |
| **Looting Bots** | **Compatible** | Recommended: set `"PmcSpawnWithLoot": false` in Looting Bots server config. |
| **Gravity** | **Auto-Compatible** | Detected automatically on server startup (`AutoDisableLoadoutsAndWavesWithGravity`). Defers PMC loadouts, custom waves, and map bot caps to Gravity while keeping 100% PMC hostility, responsiveness, HP, finite ammo, and full client AI active — no manual `pmc_archetypes.json` editing needed. |
| **AI Limit** | **Use Caution** | Very low active bot caps (e.g. `6` on Factory) or long recheck delays (`300` frames) can freeze patrolling bots. |

---

## Installation

1. Install **DrakiaXYZ-BigBrain** (and optionally **DrakiaXYZ-Waypoints**).
2. Extract the zip directly into your SPT root folder:
   - `SPT_Runtime/user/mods/RealisticBots.Server/`
   - `BepInEx/plugins/RealisticBots.Client/`
3. Launch the SPT server and customize any setting live in-game via **`F12` -> `RealisticBots.Client`**.

---

## Configuration Tips

- **Override automatic client compatibility (`F12`):** toggle `Compatibility` -> `AutoModCompatibility = false` to manually control every individual layer.
- **Override automatic APBS server deferral (`pmc_archetypes.json`):** set `"AutoDisableLoadoutsWithApbs": false` (not recommended if APBS is managing PMC gear).
- **Disable custom PMC waves (`pmc_archetypes.json`):** set `"CustomPmcWavesByMap": {}` and `"AdditionalPmcWavesByMap": {}`.
- **Force 100% boss spawns (`boss_archetypes.json`):** set `"BossSpawnChanceOverride": { "Enabled": true, "DefaultChancePercent": 100 }` (only affects map bosses, never PMCs/raiders/rogues/scavs).
- **Tune bot voice chatter (`F12`):** adjust `Voices -> VoiceChatterFrequency` (`0.25–2.5`) or toggle `EnableCombatChatterAndBanter`.
