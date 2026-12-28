# Realistic Bots

> Source text for The Forge (`sp-mod.com`).

Realistic Bots puts Scavs, PMCs, Raiders, Rogues, and Bosses under the same core rules as the player: finite ammo, working darkness and foliage, capped turn speeds, and grounded HP. It runs standalone without SAIN.

- SPT `5.0.x`: download `v2.3.0`
- SPT `4.1.x`: download `v1.2.0` (or `v1.1.0`)

---

## Gameplay changes

### Finite ammo and jams
Vanilla bots pull infinite ammo from a hidden secure container. Realistic Bots removes it.
- Bots shoot only the magazines and loose rounds in their rig and pockets.
- When a gun runs dry, the bot switches to its sidearm. If every gun is empty, it searches nearby bodies for a loaded weapon, repacks loose rounds in cover, heads for an extract, or charges with melee if cornered within `7.5m`.
- Worn (`<93%` durability) and overheated weapons jam on AI bots. Player malfunction rates are untouched.

### Vision and hearing
- Darkness reduces naked-eye bot sight outdoors at night and inside unlit buildings. PMCs with NVGs, thermals, or flashlights keep normal visibility.
- Dense bushes block bot sight beyond CQB unless you fire or the bot carries a thermal optic.
- Aiming at an unaware bot from behind no longer triggers the ADS sixth-sense alert.
- Turn speed is capped by role tier so flanking works instead of instant mid-spin shots.
- Weapon flashlights dazzle bots in darkness and CQB, and blind NVG users up to `38m` (thermals stay unaffected).
- Vertical sound detection drops from `116m` to `14m`. Walls muffle noise, active headsets boost hearing, and heavy helmets or lowered face shields narrow FOV and muffle sound for bots too.

### Firefights, survival, and voice lines
- BEAR and USEC PMCs fight each other and scavs across the map instead of ignoring each other or sitting in spawn rooms.
- Wounded bots fall back to cover, stop heavy bleeds with tourniquets or bandages, use painkillers and medkits, and loot corpses for meds or intact armor after combat. Squadmates hold the line for a healing ally and stop bursts when a friendly crosses their firing lane.
- Aggressive PMCs and bosses within about `18m` may push if they already know about you and hear a reload, heal, dry-click, or jam.
- Scavs mumble and cough on patrol. PMCs call out contacts, kills, jams, grenades, and bleeds. Bosses taunt in gunfights, squadmates answer each other, and nearby bots react when you hit `F1`. Cultists and Zryachiy stay silent.

### Health pools, PMC loadouts, and Tagilla
- HP totals are capped per role: Scavs `320`, Sniper Scavs `360`, Raiders `400`, PMCs and Rogues `440`, Elite Bosses `500`. Heads stay at `30-35 HP`. Rogue (`exusec`) visible distance is capped at `155m`.
- Native `pmcBEAR` and `pmcUSEC` roles stay intact for quests and dogtags. BEAR spawns with RF weapons and Russian LMGs (PKM, PKP, RPK-16, RPD); USEC spawns with NATO kits. Factory and Labs get compact 1x-optic builds with lights and lasers, while night raids get NVGs, suppressors, and rare thermals. Four archetypes (`Assault`, `Recon`, `Stranded`, `LonePro`) replace random junk spawn loot.
- Tagilla is rebuilt with `600 HP` (`40 HP` head), dark Class 5-6 full-body armor presets, heavy calibers (auto-shotguns, ASh-12, KS-23M, RPD/PKM, AK-103/104, RSh-12), stims, guaranteed medkits, and a `16%` chance to wear Killa's helmet.
- Optional boss spawn override is off by default. Set `"Enabled": true` under `BossSpawnChanceOverride` in `boss_archetypes.json` to force `100%` or custom spawn chances on map bosses.

---

## Mod compatibility

Realistic Bots detects supported mods at startup or raid load and defers overlapping systems automatically.

| Mod | Status | Automatic behavior |
|---|---|---|
| DrakiaXYZ-BigBrain | Required | Client AI dependency (`>= 2.0.0` on SPT 5.0, `>= 1.5.x` on SPT 4.1). |
| DrakiaXYZ-Waypoints | Recommended | Better navigation and cover paths on all maps. |
| APBS | Compatible | Defers PMC/boss gear to APBS, plus HP if APBS `normalizedHealthPool` is enabled. Finite ammo, hostility, and client AI stay on. |
| Gravity | Compatible | Defers PMC/boss loadouts, waves, boss spawn overrides, and bot caps while keeping PMC hostility, finite ammo, HP, and client AI on. |
| ORBIT | Compatible | Defers roaming, gear upgrades, and bot extraction to ORBIT. Combat AI, morale, vision/hearing, and friendly-fire guard stay on. |
| Fika (co-op) | Beta | Remote clients pause local AI. Host pauses corpse-item swaps to avoid desync while keeping combat AI active. |
| Questing Bots | Compatible | Defers idle roaming to Questing Bots. |
| SAIN | Compatible | Defers roaming, hearing, voice chatter, and turn limits to SAIN. |
| WTT-Armory / ContentBackport | Compatible | Uses WTT items when installed and skips cleanly otherwise. |
| Looting Bots | Compatible | Set `"PmcSpawnWithLoot": false` in the Looting Bots server config. |
| AI Limit | Caveat | Very low active bot caps (such as `6` on Factory) can freeze patrolling bots. |

---

## Install

1. Install DrakiaXYZ-BigBrain (and DrakiaXYZ-Waypoints if you want better cover paths).
2. Extract the release zip into your SPT root folder (`SPT_Runtime/user/mods/RealisticBots.Server/` and `BepInEx/plugins/RealisticBots.Client/`).

## Configuration

- Live client toggles (`F12` -> `RealisticBots.Client`): turn features on or off, tune `VoiceChatterFrequency`, darkness/hearing multipliers, or disable `AutoModCompatibility` for manual control.
- Boss spawns and Tagilla presets: `SPT_Runtime/user/mods/RealisticBots.Server/boss_archetypes.json`
- HP pools and finite ammo: `SPT_Runtime/user/mods/RealisticBots.Server/config.json`
- PMC archetypes and waves: `SPT_Runtime/user/mods/RealisticBots.Server/pmc_archetypes.json`
