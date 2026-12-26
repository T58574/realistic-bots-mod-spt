# Realistic Bots (SPT 5.0 / 4.1) — Forge Mod Page Description

> Copy-paste ready Markdown for The Forge (`sp-mod.com`).

## Overview

**Realistic Bots** is a full server + client (`BigBrain`) realism overhaul for **SPT 5.0.x** (`v2.0.0`, Unity 6 / IL2CPP) and **SPT 4.1.x** (`v1.0.0`) designed to make Scavs, PMCs, Raiders, Rogues, and Bosses fight, move, run out of ammo, heal, and react like real operators — **standalone without requiring SAIN**.

Instead of inflated boss HP pools, infinite hidden reserve ammo, and bots camping in spawn rooms for 5 minutes, Realistic Bots rebuilds bot survivability, PMC gear archetypes, situational awareness, and tactical combat survival from the ground up.

---

## What Changes?

### Server-Side (`RealisticBots.Server`)
- **Grounded Health Pools (`CapOnly: true`):**
  - Scavs `320 HP`, Sniper Scavs `360 HP`, Raiders `400 HP`, PMCs & Rogues `440 HP`, Elite Bosses `500 HP`.
  - **All managed roles keep `Head <= 35 HP`** so helmets, visors, and accurate headshots actually matter.
- **True Finite Bot Ammo:** strips SPT's hidden 20 ammo stacks inside bot secure containers (`SecureContainerAmmoStackCount = 0`). Bots only shoot the real magazines and loose ammo they carry.
- **4 Realistic PMC Archetypes (Zero Level Scaling, Zero Junk Spawn Loot):**
  - **Assault:** strict faction realism (BEAR = RF calibers, RF armor/helmets, GSSh-01, tactical dark balaclavas, no Killa armor; USEC = NATO weapons, rigs, helmets, comms).
  - **Recon:** light DMR / sniper + sidearm/SMG on open maps only (excluded on Factory, Labs, Labyrinth; no ultra-rare RSASS).
  - **Stranded:** mixed worn cross-faction gear and improvised kits.
  - **Lone Pro:** solo high-threat operators with suppressed custom rifles, top AP ammo, stims, and full med/food/water kits.
  - Preserves native `pmcBEAR` / `pmcUSEC` roles so **all PMC kill quests, dogtags, and voicelines work cleanly**.
  - Optional validated **WTT-Armory** & **WTT-ContentBackport** weapon/gear pools (auto-detected on startup with automatic preset mod seeding; zero errors if WTT is not installed).
  - Tuned **Factory PMC war waves & bot caps** out of the box.
- **100% PMC Hostility & Anti-AFK Calibration:**
  - Eliminates SPT's default 15% friendly same-faction PMC roll so PMCs never ignore you until shot.
  - Fixes vanilla `7.8s` spawn sensor blindness, `72–325s` patrol camping timers, and `1m` rear-hearing radius for PMCs, Raiders (`pmcbot`), Rogues (`exusec`), and Scavs.

### Client-Side (`RealisticBots.Client`, BigBrain)
- **Tactical Roam & Gunfire Investigation (`BigBrain` priority `12`):**
  - Stops PMCs and Scavs from sitting in bathrooms/spawns. Idle bots patrol the map and investigate live gunfire within `85m` (`38m` for Scavs), with squad spread (`3.5–5.5m`) and instant yield on enemy contact.
- **Combat Survival & Morale (`BigBrain` priority `76`, below Grenade Avoid `80` / Exfil `79` / Jam `78`):**
  - **No Dry Weapon Ping-Pong:** switches straight to a loaded pistol/secondary and prevents vanilla from cycling back to empty guns.
  - **Corpse Weapon & Ammo Scavenging:** completely dry bots search corpses/ground for loaded weapons or compatible mags, stash dry primary guns in their backpack (or drop them), equip the trophy, drop empty incompatible mags, and get back in the fight.
  - **Safe Tactical Retreat & Med Survival:** wounded/bleeding bots retreat via cover graph with squad spacing, pop painkillers/stims for blacked legs, heal while watching the last known threat angle (35s combat memory), abort immediately if rushed `<12m`, or loot corpses for meds when empty.
  - **Extraction & Surrender:** dry or critically crippled bots with no weapons/meds permanently disengage and extract; cornered unarmed Scavs crouch and surrender.
  - **Calm Post-Combat Behavior:** tactical mag repacking in cover and ruined-armor (`<25%`) / weak-scav-gun corpse upgrades.
- **Human Perception & Squad Combat:**
  - **Active Flank/Rear Target Switching:** breaks vanilla tunnel vision when a closer enemy shoots or sprints behind a bot.
  - **Fair Hearing & Headgear Physics:** separate sound multipliers (steps / silenced / loud gunshots), solid-wall occlusion beyond `7.5m`, lowered face shield FOV/range penalties (+ cracked visor penalty), deafening helmet muffling, and active headset footstep boosts.
  - **Punish Player Vulnerability & Squad Cover-Fire:** aggressive bots that already know about you push when they hear you reload, heal, jam, or dry-click (zero ESP); squadmates hold the line with cover fire when an ally falls back to heal or scavenge.
  - **Kollontay Aura Disabled**, helmet-hit contusion, deduplicated grenade shock, suppression tremor, and stealth/solo-aware voice lines.

---

## Requirements & Compatibility

- **Required:** `SPT 5.0.x` + **DrakiaXYZ-BigBrain** (`>= 2.0.0`) for `v2.0.0`, or `SPT 4.1.x` + **DrakiaXYZ-BigBrain** (`>= 1.5.0`) for `v1.0.0`.
- **Recommended:** **DrakiaXYZ-Waypoints**.
- **WTT-Armory / WTT-ContentBackport:** natively supported (optional).
- **Looting Bots:** compatible (recommended: set `"PmcSpawnWithLoot": false` in Looting Bots server config).
- **SAIN:** compatible, though SAIN overrides client vision/hearing/aggro. If running SAIN, disable `EnableFairHearing` and `EnableTacticalRoam` in `F12`.
- **Questing Bots:** compatible — disable `EnableTacticalRoam` in `F12` so both mods don't compete over idle PMC movement.
- **AI Limit:** avoid very low active bot limits (e.g. `6` on Factory) or high recheck delays (`300` frames), which can freeze patrolling bots.

---

## Installation

1. Install **DrakiaXYZ-BigBrain** (and optionally **DrakiaXYZ-Waypoints**).
2. Extract the zip directly into your SPT root folder:
   - `SPT_Runtime/user/mods/RealisticBots.Server/`
   - `BepInEx/plugins/RealisticBots.Client/`
3. Launch the SPT server and customize client toggles anytime in-game via **`F12` -> `RealisticBots.Client`**.

---

## Configuration Examples

### Disable Factory wave overrides (`pmc_archetypes.json`)
Set `"CustomPmcWavesByMap": {}` or adjust individual wave `Chance` / `EscortAmount` / `Time`.

### Keep same-faction PMCs occasionally friendly (`pmc_archetypes.json`)
Set `"ForceAllPmcsHostile": false`.

### Play alongside SAIN or Questing Bots (`F12` in-game)
- Under `[Scenarios]`: set `EnableTacticalRoam = false` (if using Questing Bots / SAIN roaming).
- Under `[FairHearing]`: set `EnableFairHearing = false` (if you want SAIN to fully control hearing).
