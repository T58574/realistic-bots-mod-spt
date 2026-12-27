<p align="center">
  <img src="img/main-ico.png" width="240" alt="Realistic Bots for SPT 5.0" />
</p>

# Realistic Bots for SPT 5.0

Realistic bot health, PMC archetypes, finite ammo, darkness & foliage perception, dynamic combat morale, tactical roaming, and survival AI overhaul for **Single Player Tarkov (`SPT 5.0.x` / Unity 6 / IL2CPP)**.

> Looking for **SPT `4.1.x`**? Use release **`v1.1.0`** from branch `spt-4.1`.

Built as a clean two-layer architecture (`.NET 10` Server Mod + `BepInEx 6` IL2CPP / `DrakiaXYZ-BigBrain 2.0` Client Plugin) designed to deliver intense, human-like firefights **standalone without SAIN**, while automatically adapting to **APBS**, **Gravity**, **ORBIT**, **Fika**, **Questing Bots**, **SAIN**, and **WTT** with zero manual setup.

---

## Core Features

### 1. Realistic Bot Health, Metabolism & Finite Ammo (`RealisticBots.Server`)
- **Human-like HP scaling (`CapOnly: true`):** removes bullet-sponge boss/scav pools while keeping `Head <= 35 HP` across all managed roles so armor, helmets, and headshots matter.
- **True finite ammo (`SecureContainerAmmoStackCount = 0` + `SecureAmmoStacks` clamp):** strips SPT 5.0's hidden secure-container ammo stacks across root bot tables and every `DifficultyVariants` (`easy`, `hard`, `impossible`) table so bots fight strictly with the magazines and loose rounds they carry.
- **No grass X-ray (`DisableLookThroughGrassGlobally: true`):** clears vanilla `Look.LookThroughGrass` across managed bot roles.
- **BotReload normalization & no random patrol drops:** removes inflated boss `BotReload` bonuses and disables `Patrol.DO_RANDOM_DROP_ITEM`.
- **Realistic Energy, Hydration & Skill Normalization:** tuned per faction/role; caps elite 5000–5100 RPG skills (`RecoilControl`, `CovertMovement`, `BotSound`, `MagDrills`, `FirstAid`, etc.), disables `EternityStamina`, lowers `VERTICAL_DIST_TO_IGNORE_SOUND` (`116m -> 14m`), fixes daytime lowered NVGs (`82–100% -> 0%`), enables tactical lasers & night lights, differentiates SPT 5.0's identical PMC difficulty tiers, reins in Rogues (`exusec`), and covers all 72 SPT 5.0 bot roles.

| Group | Total HP | Head / Thorax | Energy / Hydration |
|---|---:|---:|---:|
| Scavs (`assault`) | 320 | 30 / 65 | 40–65 |
| Sniper Scavs (`marksman`) | 360 | 30 / 75 | 55–80 |
| Cursed Scavs (`cursedassault`) | 360 | 35 / 75 | 40–65 |
| PMCs (`pmcbear`, `pmcusec`) | 440 | 35 / 85 | 75–100 |
| Raiders (`pmcbot`) | 400 | 35 / 80 | 60–80 |
| Rogues (`exusec`) | 440 | 35 / 85 | 85–100 |
| Bloodhounds (`arenafighterevent`) | 420 | 35 / 85 | 75–100 |
| Reshala / Guards | 340 / 400 | 30 / 70 · 35 / 80 | 65–85 |
| Shturman & Guards | 440 | 35 / 85 | 80–100 |
| Gluhar, Killa, Kollontay, Goons | 500 | 35 / 95 | 50–100 |
| Tagilla (`bosstagilla`, `bosstagillaagro`) | 600 | 40 / 150 | 90–100 |
| Sanitar, Kaban, Partisan, Zryachiy | 400 | 35 / 80 | 55–85 |
| Cultists / Priest | 380 / 400 | 35 / 75 · 35 / 80 | 50–80 |

*(Event/utility roles such as BTR, Gifter, Zryachiy Event, and Infected are excluded by default in `ExcludedRoles`.)*

---

### 2. Four Realistic PMC Archetypes (`pmc_archetypes.json`)
Preserves native `pmcBEAR` / `pmcUSEC` roles so **all PMC kill quests, dogtags, and faction voicelines work normally**.
- **Zero level-based gear scaling** (`DisableLevelBasedEquipmentScaling: true`) and **zero junk spawn loot** (`DisablePmcSpawnLoot: true`).
- **CQB vs Open map loadouts & night kits:** compact 1x-optic builds with flashlights/lasers on Factory/Labs; automatic NVG chains, suppressors, active lights, and rare thermal optics on night raids.
- **Weighted ammo rarity tiers (`AmmoWeights`):** prevents ultra-rare AP spam on regular Assault PMCs while keeping rare AP on `LonePro`.
- **Optional validated `WTT-Armory` & `WTT-ContentBackport` pools:** automatically detected on startup with recursive preset mod-tree seeding across all difficulty variants.

| Archetype | Maps | Role & Gear Identity |
|---|---|---|
| **Assault** | All maps (squads) | Strict faction realism: **BEAR** runs RF calibers + Russian LMGs (PKM, PKP, RPK-16, RPD/RPDN), RF armor/helmets, `GSSh-01`, dark balaclavas; **USEC** runs NATO rifles, plate carriers, helmets, and comms. |
| **Recon** | Open maps only (excluded on Factory, Labs, Labyrinth) | Lightweight DMRs and bolt-actions + sidearm/SMG, minimal bulk. |
| **Stranded** | All maps | Mixed, worn cross-faction gear and improvised meds; scavenged mid-tier kits. |
| **Lone Pro** | All maps (solo) | High-threat solo operators with suppressed custom rifles/DMRs, rare top AP ammo, stims, and guaranteed full med/sustenance kit. |

Includes configurable **staggered multi-map PMC waves & balanced `BotMaxPvE` caps** (`MapBotCapOverrides`, `CustomPmcWavesByMap`, `AdditionalPmcWavesByMap`) and a bundled local web visualizer (`tools/pmc-visualizer/`).

---

### 3. Hostility & Responsiveness Calibration (`RealisticBots.Server`)
- **100% PMC Hostility (`ForceAllPmcsHostile: true` + client safety net):** guarantees BEAR vs USEC and PMCs vs Scavs always fight across every map table while keeping own squadmates protected.
- **Anti-AFK & Anti-Camp Tuning (`TunePmcResponsiveness: true`):** cuts vanilla spawn sensor blindness (`7.8s -> 1.0s`), trims patrol camping timers (`72–325s -> 10–40s`), and raises rear close-panic hearing radius (`1m -> 10m` PMCs/Raiders/Rogues, `7m` Scavs).

---

### 4. Dynamic Combat AI, Perception & Survival (`RealisticBots.Client`, BigBrain)
Runs two clean `DrakiaXYZ-BigBrain` layers with hot-path caching (shared incremental `BotLootIndex`, zero-alloc bot snapshots, cached vision/darkness/occlusion lookups, and staggered ticks):

- **Tactical Roam Layer (`RealisticBotsTacticalRoam`, priority `12`):**
  - Pulls idle PMCs and scavs out of spawns/bathrooms to patrol and investigate live gunshots (`85m` PMCs / `38m` scavs) with `3.5–5.5m` squad spread and instant combat yield (`32m`).
- **Morale & Survival Layer (`RealisticBotsMorale`, priority `76`):**
  - Sits below grenade evasion (`80`), exfiltration (`79`), and jam clearing (`78`).
  - **Smart Dry-Weapon Handling & Desperate CQB Melee:** switches directly to a loaded sidearm/secondary, blocks all dry-to-dry weapon cycling, triggers a desperate CQB melee rush when a healthy dry combat bot (`>= 55% HP`) is within `7.5m` of an enemy, and packs loose rounds into rig/pocket magazines in safe cover (`>= 20m`).
  - **Corpse Weapon & Ammo Scavenging (`SeekWeapon`):** dry bots search nearby corpses/ground for loaded weapons or compatible mags, stash their dry primary in their backpack (or drop it), equip the trophy, drop empty incompatible mags, and rejoin the fight.
  - **Dedicated Meds & Crippled Survival (`RetreatHeal`, `SeekMeds`):** applies dedicated tourniquets/hemostatics, bandages, splints, painkillers, and medkits; retreats to cover when badly wounded (`<48% HP` beyond CQB) while watching the threat angle, aborts if rushed `<12m`, or scavenges corpses for meds when empty.
  - **Extraction (`Extract`) & Surrender (`Surrender`):** dry or critically crippled (`<25% HP` / untreated heavy bleed) bots with no usable weapons/meds disengage cleanly; cornered unarmed scavs crouch and surrender.
  - **Post-Combat Polish (`RepackMags`, `CombatUpgrade`):** calm bots pack loose rounds into partial mags in cover and swap ruined armor (`<25%`) or weak scav guns for intact gear from nearby corpses.
- **Active Combat & Human Perception Patches:**
  - **Night, Indoor Darkness, Foliage & Flashlight/NVG Blinding (`BotNightAndFoliageVisionPatch`, `BotFlashlightDazzlePatch`):** scales vision distance and spotting speed using `TOD_Sky`, dark-zone triggers, `AIData.IsInside`, indoor-only Unity `LightProbes`, and foliage occlusion while respecting NVGs, thermal optics, flashlights, cultist/Zryachiy specialists, and target giveaways — plus bright visible weapon flashlights dazzle bots in darkness/CQB and cause severe NVG whiteout blinding up to `38m`.
  - **Anti-ADS-ESP, Turn-Speed Limits & Wear-Based Weapon Jams (`BotAntiAdsEspPatch`, `BotTurnLimitPatch`, `BotWeaponMalfunctionPatch`):** disables Tarkov's sixth-sense ADS detection from behind/unseen angles, caps `BotSteering` turn rates with flank-snap aim settling and mid-spin shot blocking, and gives AI bots realistic weapon jams on worn (`<93%` durability) or overheated guns (zero effect on human players).
  - **Friendly-Fire Guard (`BotFriendlyFirePatch`):** cancels/interrupts bursts when a teammate or friendly bot crosses the firing lane and sidesteps laterally after `0.55s` to clear the lane.
  - **Smart Active-Threat Target Priority (`BotTargetPriorityPatch`):** switches bots off passive observers onto enemies actively shooting or hitting them, with hysteresis and unseen-target guards.
  - **Fair Hearing & Headgear Physics (`BotFairHearingPatch`, `BotGearPerceptionPatch`):** separate multipliers for footsteps, suppressed, and loud gunfire with cached wall occlusion beyond `7.5m`; lowered face shields, cracked visors, deafening helmets, and active headsets dynamically alter vision and hearing.
  - **Squad Cover-Fire & Player Vulnerability Push:** squadmates hold the line when an ally retreats to heal/scavenge; nearby aggressive bots aware of a human player push when they hear a reload, heal, or dry-click (wall/headset attenuated, zero ESP).
  - **Combat Morale, Organic Mumbling & Reactive Voice Banter (`BotVoiceMap`, `BotVoiceChatterPatch`):** Kollontay misfire aura disabled, grenade shock, helmet-hit contusion, suppression tremor, ally/boss death reactions, plus direct `Player.Say` situational voice lines: patrol mumbling/coughing, ongoing combat chatter and standoff taunts, boss war cries, kill/grenade/malfunction/injury callouts, squadmate acknowledgments, and reactive replies when a nearby player (`F1`) or enemy speaks (Cultists/Zryachiy remain silent; `VoiceChatterFrequency` tunable in `F12`).

---

## Compatibility

Automatic runtime compatibility is enabled out of the box (`AutoModCompatibility = true` in `F12` on client, `AutoDisableLoadoutsWithApbs = true` in `pmc_archetypes.json` on server).

| Mod | Status | Automatic Behavior / Notes |
|---|---|---|
| **SPT `5.0.x`** | **Required** | Built and live-verified on SPT `5.0.0` (EFT `1.3.5.1`, Unity 6, IL2CPP, `.NET 10`). For SPT `4.1.x`, use `v1.1.0`. |
| **DrakiaXYZ-BigBrain** (`>= 2.0.0`) | **Required** | Hard dependency for `RealisticBots.Client` on SPT 5.0. |
| **DrakiaXYZ-Waypoints** | **Recommended** | Improves NavMesh coverage for roaming, flanking, and cover. |
| **APBS (Acid's Progressive Bot System)** | **Auto-Compatible** | Detected automatically on startup (`AutoDisableLoadoutsWithApbs`, `AutoDeferHealthToApbs`). Defers PMC loadouts/presets to APBS, and automatically defers bot HP pools if APBS `normalizedHealthPool.enable` is `true` (otherwise Realistic Bots HP `Head <= 35` stays active). Finite ammo, hostility, responsiveness, waves, and client AI stay active. |
| **ORBIT** | **Auto-Compatible** | Detected automatically via BepInEx (`com.chazut.orbit`). Automatically defers `TacticalRoam`, `CombatGearUpgrade`, and `ExtractWhenDry` to ORBIT so macro routing/questing/looting/exfil never clash while combat AI, morale, vision/hearing, friendly-fire guard, and target priority stay active. |
| **Fika (Co-op)** | **Auto-Detected (Beta)** | Zero hard dependency (`com.fika.core`). Non-host remote clients automatically pause local bot AI hooks (keeping Kollontay aura protection); host/headless instances automatically pause corpse-looting, gear-upgrade, and mag-repack inventory mutations to prevent co-op corpse desync while extending player-vulnerability pushes to all human teammates (`!player.IsAI`). Real multi-player co-op testing is ongoing. |
| **Questing Bots** | **Auto-Compatible** | Automatically defers `TacticalRoam` so both mods do not compete over idle PMC patrol movement. |
| **SAIN** | **Auto-Compatible** | Automatically defers `TacticalRoam`, `FairHearing`, `VoiceChatterAndBanter`, and `TurnSpeedLimit`. SAIN still controls its own vision/aggro brain layers. |
| **WTT-Armory / WTT-ContentBackport** | **Auto-Compatible** | Optional pools automatically detected and validated on startup; safely skipped if absent. |
| **Looting Bots** | **Compatible** | Recommended: set `"PmcSpawnWithLoot": false` in `LootingBots` server config. |
| **Gravity** | **Auto-Compatible** | Detected automatically on startup (`AutoDisableLoadoutsAndWavesWithGravity`). Defers PMC loadouts, waves, and map bot caps to Gravity while keeping 100% PMC hostility, responsiveness, HP, finite ammo, and client AI active. |
| **AI Limit** | **Caution** | Very low active bot caps (e.g. `6` on Factory) or `300`-frame recheck delays can freeze patrolling bots. |

---

## Installation

1. Install **DrakiaXYZ-BigBrain** (required) and **DrakiaXYZ-Waypoints** (recommended).
2. Download the latest `RealisticBots_<version>.zip` from Releases / The Forge.
3. Extract directly into your SPT root folder. You should end up with:
   - `<SPT>/SPT_Runtime/user/mods/RealisticBots.Server/` (`RealisticBots.Server.dll`, `config.json`, `pmc_archetypes.json`, `boss_archetypes.json`)
   - `<SPT>/BepInEx/plugins/RealisticBots.Client/` (`RealisticBots.Client.dll`)
4. Start the SPT server and verify the startup log prints:
   `[RealisticBots] v2.3.0 APPLIED: ...`

---

## Configuration

- **Server HP, difficulty & finite ammo:** edit `SPT_Runtime/user/mods/RealisticBots.Server/config.json` (`CapOnly`, `DryRun`, `AutoDeferHealthToApbs`, `EnableFiniteAmmo`, `DisableLookThroughGrassGlobally`, `DisableRandomItemDrop`, per-group HP and difficulty caps).
- **Boss archetypes & spawn chance override (`boss_archetypes.json`):** data-driven boss loadout overhaul starting with **Tagilla** (`600 HP`, `Head = 40`, 4 dark-industrial big-caliber CQB archetypes — auto-shotguns, `ASh-12`, `7.62` LMGs/rifles, `KS-23M`, `RSh-12` sidearm, 5–6 spare mags in black/grey 20–25-cell rigs, full-body Class 5–6 armor `Redut-T5`/`THOR IC`/`Korund-VM`/`Defender-2`/`6B13 KE`, guaranteed medkits/stims, and a rare `16%` Juggernaut preset wearing brother Killa's `Maska-1SCh KE` + class-6 visor; automatically defers to APBS/Gravity when installed). Also includes optional `BossSpawnChanceOverride` (`Enabled: false` by default) to set 100% or custom boss spawn rates across maps.
- **PMC archetypes, APBS/Gravity compat, hostility & waves:** edit `SPT_Runtime/user/mods/RealisticBots.Server/pmc_archetypes.json` (`AutoDisableLoadoutsWithApbs`, `AutoDisableLoadoutsAndWavesWithGravity`, `ForceAllPmcsHostile`, `TunePmcResponsiveness`, `DisablePmcSpawnLoot`, `EnableOptionalWttPools`, `AmmoWeights`, `MapBotCapOverrides`, `CustomPmcWavesByMap`, `AdditionalPmcWavesByMap`).
- **Client AI & auto-compatibility toggles:** press **`F12`** in-game (`RealisticBots.Client`) to toggle `Compatibility -> AutoModCompatibility`, every scenario, darkness/foliage vision, hearing multipliers, tactical roam, target priority, friendly-fire guard, and debug logging live.

---

## Building from Source

Requires **.NET 10 SDK**.

```powershell
# Server (builds directly against SPT 5.0.0 NuGet packages)
dotnet build src/RealisticBots.Server/RealisticBots.Server.csproj -c Release

# Server unit tests (41 xUnit tests)
dotnet test tests/RealisticBots.Server.Tests/RealisticBots.Server.Tests.csproj -c Release

# Client (requires DrakiaXYZ-BigBrain 2.0.0 via -p:SptPath or .libs/)
dotnet build src/RealisticBots.Client/RealisticBots.Client.csproj -c Release -p:SptPath="<path-to-SPT>"
```

Release packaging and Forge upload helpers live in `scripts/` (`build-release.ps1` and `publish-forge.cmd`).

## License
MIT
