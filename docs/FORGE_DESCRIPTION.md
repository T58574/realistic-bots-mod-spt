# Realistic Bots — Stop Fighting Aimbot Terminators

> Ready to copy-paste onto The Forge (`sp-mod.com`).

Tired of scavs spotting you through pitch-black hallways and thick bushes, bots shooting forever out of thin air, bosses tanking headshots like concrete walls, or PMCs sitting AFK in a bathroom for 15 minutes?

**Realistic Bots** makes Scavs, PMCs, Raiders, Rogues, and Bosses play by the same rules you do — **without turning Tarkov into an arcade shooter** and **without requiring SAIN**. Just drop it in and raids immediately feel alive.

- **For SPT `5.0.x`:** download `v2.3.0`
- **For SPT `4.1.x`:** download `v1.2.0` (or `v1.1.0`)

---

## What Actually Changes In Your Raids

### 1. Bots Run Out of Ammo (For Real)
In vanilla Tarkov, bots carry hidden infinite ammo in their secure container. Not anymore.
- Bots only fight with the real magazines and bullets in their rig and pockets.
- When a bot runs dry, it switches straight to its sidearm. If every gun is empty, it looks for a loaded weapon on a nearby body, hides in safe cover to pack loose bullets into a mag, heads for an extract — or pulls its knife and rushes you if you corner it up close.
- Worn scav guns and overheated barrels actually **jam** on AI bots too (your own guns are never touched).

### 2. Human Eyes, Human Ears, No BS
- **Darkness matters:** scavs in dark corridors or at night actually struggle to see you, while PMCs wearing NVGs or using flashlights spot you normally.
- **Bushes actually work:** bots stop beaming you straight through dense foliage unless you give yourself away by shooting or they have a thermal optic.
- **No more 180° ADS sixth-sense:** aiming at an unaware bot's back won't magically alert it anymore.
- **Human turn speed:** flanking works — bots can't snap 180 degrees and laser you mid-spin.
- **Flashlight & NVG blinding:** shine a bright weapon flashlight into a bot's face in CQB or in the dark to throw off its aim — shine it into a bot wearing NVGs and you'll white-out blind it.
- **Fair hearing:** footsteps no longer travel through 10 concrete floors, walls muffle sound, active headsets boost hearing, and heavy helmets/face shields actually narrow vision and muffle sound for bots too.

### 3. Live Firefights, Survival & Voice Chatter
- **Real PMC wars:** BEAR and USEC PMCs actually hunt each other and scavs across the map instead of awkwardly walking past each other or camping spawn rooms.
- **Smart survival:** wounded bots pull back to cover, stop heavy bleeds with tourniquets/bandages, pop painkillers, heal with medkits, and loot corpses for meds or better armor when calm. Squadmates hold the line to cover a healing ally and stop shooting when a teammate walks in front of their barrel.
- **Aggressive when they hear you slip up:** reload, heal, or dry-click right next to an aware PMC/boss and they might push you.
- **Bots actually talk now:** scavs mumble and cough on patrol, PMCs call out contacts, kills, jams, grenades, and bleeds, bosses scream in gunfights, squadmates reply to each other — and if you hit **`F1`** near an enemy bot or boss, they'll talk back. *(Cultists and Zryachiy stay completely silent as they should.)*

### 4. Grounded Health, Faction-Real PMCs & Overhauled Tagilla
- **Fair HP:** Scavs (`320`), Sniper Scavs (`360`), Raiders (`400`), PMCs & Rogues (`440`), Elite Bosses (`500`) — heads stay grounded (`30–35 HP`) so helmets and good shots matter. No more Rogues sniping you across Lighthouse from 220 meters either.
- **Authentic PMCs (quests & dogtags stay intact):** BEAR runs RF weapons & Russian LMGs (PKM/PKP/RPK-16/RPD); USEC runs NATO kits. CQB maps (Factory/Labs) get compact 1x-optic builds with lights/lasers; night raids get real NVGs, suppressors, and rare thermals. Four distinct archetypes (**Assault**, **Recon**, **Stranded**, **Lone Pro**) with zero random junk spawn loot.
- **Tagilla Overhaul:** instead of running around Factory with a tiny rig and an AKS-74U, Tagilla is now a **600 HP** (40 HP head) industrial juggernaut in dark Class 5–6 full-body armor carrying big calibers only (auto-shotguns, ASh-12, KS-23M, RPD/PKM, AK-103/104, RSh-12), plenty of mags, stims, and guaranteed medkits — plus a rare chance to show up wearing his brother Killa's helmet.
- **Optional 100% Boss Spawns:** want bosses on every raid? Flip one setting in `boss_archetypes.json` (off by default so normal progression isn't broken).

---

## Compatibility (Zero Setup Required)

Realistic Bots automatically detects popular mods and steps out of their way — no manual config editing needed.

| Mod | Works? | What Happens Automatically |
|---|---|---|
| **DrakiaXYZ-BigBrain** | **Required** | Needed for the client AI (`>= 2.0.0` on SPT 5.0, `>= 1.5.x` on SPT 4.1). |
| **DrakiaXYZ-Waypoints** | **Recommended** | Better navigation and cover paths on all maps. |
| **APBS** | **Auto-Compatible** | Lets APBS handle PMC/boss gear automatically, and defers HP if you enabled APBS normalized health. Finite ammo, hostility, and client AI stay on. |
| **Gravity** | **Auto-Compatible** | Lets Gravity handle PMC/boss loadouts, waves, and bot caps while keeping 100% PMC hostility, finite ammo, HP, and client AI active. |
| **ORBIT** | **Auto-Compatible** | Defers roaming, gear upgrades, and bot extraction to ORBIT while keeping combat AI, morale, vision/hearing, and friendly-fire guard active. |
| **Fika (Co-op)** | **Auto-Detected (Beta)** | Remote clients automatically pause local AI; host pauses corpse-item swaps to prevent desync while keeping combat AI active for all players. |
| **Questing Bots** | **Auto-Compatible** | Defers idle roaming to Questing Bots automatically. |
| **SAIN** | **Auto-Compatible** | Automatically defers roaming, hearing, voice chatter, and turn limits to SAIN. |
| **WTT-Armory / ContentBackport** | **Auto-Compatible** | Automatically uses WTT gear if installed; skips cleanly if not. |
| **Looting Bots** | **Compatible** | Tip: set `"PmcSpawnWithLoot": false` in Looting Bots server config. |
| **AI Limit** | **Be Careful** | Very low active bot caps (like `6` on Factory) can freeze patrolling bots. |

---

## Install in 2 Steps

1. Make sure **DrakiaXYZ-BigBrain** (and ideally **DrakiaXYZ-Waypoints**) is installed.
2. Extract the zip straight into your SPT root folder (`SPT_Runtime/user/mods/RealisticBots.Server/` and `BepInEx/plugins/RealisticBots.Client/`).

## Quick Settings You Might Want
- **In-game (`F12` → `RealisticBots.Client`):** toggle any feature live, adjust how chatty bots are (`VoiceChatterFrequency`), tune darkness/hearing, or turn off `AutoModCompatibility` if you want full manual control.
- **100% Boss Spawns:** open `SPT_Runtime/user/mods/RealisticBots.Server/boss_archetypes.json` and change `"BossSpawnChanceOverride": { "Enabled": true }`.
- **Health & Finite Ammo:** `SPT_Runtime/user/mods/RealisticBots.Server/config.json`.
- **PMC Archetypes & Waves:** `SPT_Runtime/user/mods/RealisticBots.Server/pmc_archetypes.json`.
