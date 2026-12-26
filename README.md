<p align="center">
  <img src="img/main-ico.png" width="240" alt="Realistic Bots for SPT 5.0" />
</p>

# Realistic Bots for SPT 5.0

Realistic bot health, PMC archetypes, finite ammo, dynamic combat morale, tactical roaming, and survival AI overhaul for **Single Player Tarkov (`SPT 5.0.x` / Unity 6 / IL2CPP)**.

> Looking for **SPT `4.1.x`**? Use release **`v1.0.0`** from branch `spt-4.1`.

Built as a clean two-layer architecture (`.NET 10` Server Mod + `BepInEx 6` IL2CPP / `DrakiaXYZ-BigBrain 2.0` Client Plugin) designed to deliver intense, human-like firefights **standalone without SAIN**, while staying modular and configurable.

---

## Core Features

### 1. Realistic Bot Health, Metabolism & Finite Ammo (`RealisticBots.Server`)
- **Human-like HP scaling (`CapOnly: true`):** removes bullet-sponge boss/scav pools while keeping `Head <= 35 HP` across all 44 managed roles so armor, helmets, and headshots matter.
- **No hidden infinite ammo (`SecureContainerAmmoStackCount = 0`):** strips SPT's hidden 20 ammo stacks from bot secure containers so bots fight strictly with the magazines and loose rounds they carry.
- **BotReload normalization:** removes inflated `BotReload` skill bonuses from bosses and elite bots.
- **No random patrol drops:** disables `Patrol.DO_RANDOM_DROP_ITEM` so bots stop littering items during patrols.
- **Realistic Energy & Hydration ranges** tuned per faction/role.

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
| Gluhar, Killa, Kollontay, Goons | 500 | 35 / 95 | 85–100 |
| Tagilla, Sanitar, Kaban, Partisan, Zryachiy | 400 | 35 / 80 | 50–85 |
| Cultists / Priest | 380 / 400 | 35 / 75 · 35 / 80 | 50–80 |

*(Event/utility roles such as BTR, Gifter, Zryachiy Event, and Infected are excluded by default in `ExcludedRoles`.)*

---

### 2. Four Realistic PMC Archetypes (`pmc_archetypes.json`)
Preserves native `pmcBEAR` / `pmcUSEC` roles so **all PMC kill quests, dogtags, and faction voicelines work normally**.
- **Zero level-based gear scaling** (`DisableLevelBasedEquipmentScaling: true`): gear is determined by tactical role, not artificial player level brackets.
- **Zero random junk spawn loot** (`DisablePmcSpawnLoot: true`): PMCs enter raids with real combat kits (mags, grenades, structured meds, water/food) instead of random barter junk.
- **Optional validated `WTT-Armory` & `WTT-ContentBackport` pools:** automatically detected on startup with weapon preset mod-tree seeding (zero `BotWeaponGenerator` warnings, gracefully skipped if WTT mods are not installed).

| Archetype | Maps | Role & Gear Identity |
|---|---|---|
| **Assault** | All maps (squads) | Strict faction realism: **BEAR** runs RF calibers, RF armor/rigs/helmets (no Killa gear), `GSSh-01` headsets, dark/camo balaclavas; **USEC** runs strictly NATO rifles, plate carriers, helmets, and comms. |
| **Recon** | Open maps only (excluded on Factory, Labs, Labyrinth) | Lightweight DMRs and bolt-actions + sidearm/SMG, minimal bulk, no ultra-rare meta unicorns (`RSASS` excluded). |
| **Stranded** | All maps | Mixed, worn cross-faction gear and improvised meds; scavenged mid-tier kits. |
| **Lone Pro** | All maps (solo) | High-threat solo operators with suppressed custom rifles/DMRs, top AP ammo, stims, and guaranteed full med/sustenance kit (IFAK/AFAK, tourniquet, bandage, splint, painkiller, water, food). |

Includes configurable **Factory war waves & map bot caps** (`MapBotCapOverrides` and `CustomPmcWavesByMap`) and a bundled local web visualizer (`tools/pmc-visualizer/`) for inspecting and editing loadout pools.

---

### 3. Hostility & Responsiveness Calibration (`RealisticBots.Server`)
- **100% PMC Hostility (`ForceAllPmcsHostile: true`):** fixes SPT's default 15% friendly same-faction PMC chance (`bearEnemyChance: 85`) so BEAR/USEC PMCs never ignore a same-faction player until shot.
- **Anti-AFK & Anti-Camp Tuning (`TunePmcResponsiveness: true`):** applied to PMCs, Raiders (`pmcbot`), Rogues (`exusec`), and Scavs:
  - Cuts vanilla spawn sensor blindness (`WaitNewLookSensor`: `7.8s` -> `1.0s`).
  - Cuts vanilla patrol camping (`ReserveTimeStay`: `72s` -> `10s`, `ChangeWayTime`: `325s` -> `40s`, `TryChooseReserveWayOnStart: false`).
  - Raises close rear-hearing snap radius (`BotClosePanicDist`: `1m` -> `10m` for PMCs/Raiders/Rogues, `7m` for Scavs).

---

### 4. Dynamic Combat AI, Morale & Survival (`RealisticBots.Client`, BigBrain)
Runs two clean `DrakiaXYZ-BigBrain` layers with hot-path throttling (2 Hz roam checks, 4 Hz CQB linecasts, zero-alloc field access):

- **Tactical Roam Layer (`RealisticBotsTacticalRoam`, priority `12`):**
  - Sits strictly below all combat/pursuit/morale layers and right above vanilla spawn-camping patrol (`0..5`).
  - Pulls idle PMCs and scavs out of spawns/bathrooms to patrol across the map or investigate recent live gunshots (`85m` PMCs / `38m` scavs).
  - Keeps squads together with `3.5–5.5m` spread around the leader and yields instantly on enemy contact.
- **Morale & Survival Layer (`RealisticBotsMorale`, priority `76`):**
  - Sits cleanly below grenade evasion (`80`), exfiltration (`79`), and jam clearing (`78`).
  - **Smart Dry-Weapon Handling:** switches directly to a loaded sidearm/secondary without dry rifle ping-pong; blocks vanilla from switching back to an empty firearm.
  - **Corpse Weapon & Ammo Scavenging (`SeekWeapon`):** dry bots search nearby corpses/ground for loaded weapons or compatible mags, stash their empty primary in their backpack (or drop it), equip the trophy into `FirstPrimaryWeapon`, drop empty incompatible mags, and rejoin the fight.
  - **Crippled & Med Survival (`RetreatHeal`, `SeekMeds`):** wounded bots retreat via native cover graph with squad spacing, pop painkillers/stims for blacked legs, heal in cover while watching the last known threat angle (35s combat memory), abort immediately if rushed `<12m`, or scavenge corpses for meds when empty.
  - **Raid Extraction (`Extract`) & Surrender (`Surrender`):** dry or critically crippled bots with no available weapons/meds disengage permanently and route to an open extract; cornered unarmed scavs crouch, drop aim, and cower.
  - **Post-Combat Polish (`RepackMags`, `CombatUpgrade`):** calm bots pack loose rounds into partial mags in cover and swap ruined armor (`<25%`) or weak scav guns for intact gear from nearby corpses.
- **Active Combat & Perception Patches:**
  - **Flank/Rear Target Switching (`EnableActiveTargetSwitching`):** breaks vanilla tunnel vision when a closer hostile shoots or steps behind a bot.
  - **Fair Hearing & Dynamic Headgear Perception (`BotFairHearingPatch`, `BotGearPerceptionPatch`):** separate multipliers for footsteps (`0.78x`), suppressed (`0.85x`), and loud gunfire (`0.95x`) with wall occlusion beyond `7.5m` (`0.72x`); lowered face shields narrow FOV/range (`Narrow`/`Wide` + cracked visor penalty), deafening helmets muffle sound, active headsets boost footstep hearing.
  - **Squad Cover-Fire & Player Vulnerability Push:** squadmates hold the line with brief Berserk when an ally retreats to heal/scavenge; nearby aggressive bots that already know about the player push when they hear a reload, heal, jam, or dry-click (wall & headset attenuated, zero ESP).
  - **Combat Morale & Voices:** Kollontay misfire aura disabled, grenade shock (deduplicated across limbs), helmet-hit contusion, suppression tremor, ally/boss death reactions, and stealth/solo-aware `BotVoiceMap`.

---

## Compatibility

| Mod | Status | Notes |
|---|---|---|
| **SPT `5.0.x`** | Required | Built and live-verified on SPT `5.0.0` (EFT `1.3.5.1`, Unity 6, IL2CPP, `.NET 10`). For SPT `4.1.x`, use `v1.0.0`. |
| **DrakiaXYZ-BigBrain** (`>= 2.0.0`) | Required | Hard dependency for `RealisticBots.Client` on SPT 5.0. |
| **DrakiaXYZ-Waypoints** | Recommended | Improves NavMesh coverage for roaming, flanking, and extraction. |
| **WTT-Armory / WTT-ContentBackport** | Optional (Supported) | Automatically detected and validated on startup; safely skipped if absent. |
| **Looting Bots** | Compatible | Set `"PmcSpawnWithLoot": false` in `LootingBots` server config so PMCs don't drop loot on spawn. |
| **SAIN** | Optional | Compatible, though SAIN overrides client vision/hearing/aggro. If using SAIN, consider disabling `EnableFairHearing` and `EnableTacticalRoam` in `F12`. |
| **Questing Bots** | Compatible | Disable `EnableTacticalRoam` in `F12` so both mods do not compete over idle PMC patrol movement. |
| **AI Limit** | Caution | Low active bot limits (e.g. `6` on Factory) or `300`-frame recheck delays can freeze roaming bots. Raise caps or disable AI Limit on small maps. |
| **Fika** | Untested | Developed and tested for singleplayer SPT. |

---

## Installation

1. Install **[DrakiaXYZ-BigBrain](https://hub.sp-tarkov.com/)** (required) and **DrakiaXYZ-Waypoints** (recommended).
2. Download the latest `RealisticBots_<version>.zip` from Releases / The Forge.
3. Extract directly into your SPT root folder. You should end up with:
   - `<SPT>/SPT_Runtime/user/mods/RealisticBots.Server/` (`RealisticBots.Server.dll`, `config.json`, `pmc_archetypes.json`)
   - `<SPT>/BepInEx/plugins/RealisticBots.Client/` (`RealisticBots.Client.dll`)
4. Start the SPT server and verify the startup log prints:
   `[RealisticBots] v2.0.0 APPLIED: 42 bot roles (...)`

---

## Configuration

- **Server HP, difficulty & finite ammo:** edit `SPT_Runtime/user/mods/RealisticBots.Server/config.json` (supports `CapOnly`, `DryRun`, `EnableFiniteAmmo`, `DisableRandomItemDrop`, per-group HP and difficulty caps).
- **PMC archetypes, hostility & map waves:** edit `SPT_Runtime/user/mods/RealisticBots.Server/pmc_archetypes.json` (`ForceAllPmcsHostile`, `TunePmcResponsiveness`, `DisablePmcSpawnLoot`, `EnableOptionalWttPools`, per-map spawn weights, and custom waves).
- **Client AI & combat toggles:** press **`F12`** in-game (`RealisticBots.Client`) to toggle every scenario, hearing multiplier, tactical roam, target switching, and debug logging live.

---

## Building from Source

Requires **.NET 10 SDK**.

```powershell
# Server (against local SPT 4.1.x runtime, or omit -p:SptRuntimeDir to use NuGet 4.1.2 fallback)
dotnet build src/RealisticBots.Server/RealisticBots.Server.csproj -c Release -p:SptRuntimeDir="<path-to-SPT_Runtime>"

# Server unit tests (20 xUnit tests)
dotnet test tests/RealisticBots.Server.Tests/RealisticBots.Server.Tests.csproj -c Release -p:SptRuntimeDir="<path-to-SPT_Runtime>"

# Client (requires local SPT client assemblies + BigBrain)
dotnet build src/RealisticBots.Client/RealisticBots.Client.csproj -c Release -p:SptPath="<path-to-SPT>"
```

Release packaging and Forge upload helpers live in `scripts/` (`build-release.ps1` and `publish-forge.cmd`).

## License
MIT
