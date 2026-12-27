# PMC Archetypes (`pmc_archetypes.json`)

Reference guide for `src/RealisticBots.Server/pmc_archetypes.json` (`v2.2.2`, SPT `5.0.x`).

## Core Rules
- **Native roles preserved:** PMCs stay `pmcBEAR` / `pmcUSEC`, so kill quests, dogtags, and faction voicelines work normally.
- **No artificial level scaling (`DisableLevelBasedEquipmentScaling: true`):** gear, plates, and ammo come from tactical role and faction rather than player level brackets.
- **No junk spawn loot (`DisablePmcSpawnLoot: true`):** PMCs spawn with combat kits (magazines, grenades, structured meds, water/food) instead of random barter items.
- **100% PMC Hostility (`ForceAllPmcsHostile: true`) & Anti-AFK (`TunePmcResponsiveness: true`):** enforces BEAR vs USEC and PMC vs Scav hostility across all playable map tables, cuts vanilla `7.8s` spawn blindness to `1.0s`, shortens patrol camp timers, and raises rear close-panic hearing radius.
- **Optional WTT support (`EnableOptionalWttPools: true`):** `WTT-Armory` and `WTT-ContentBackport` items are validated at startup with recursive default-preset mod seeding across root tables and every `DifficultyVariants` (`easy`, `hard`, `impossible`) table; missing WTT mods are skipped silently with zero warnings.
- **Automatic Mod Compatibility:**
  - `AutoDisableLoadoutsWithApbs: true` — automatically defers PMC gear/loadouts/preset seeding to **APBS** while keeping hostility, responsiveness, waves, finite ammo, and client AI active.
  - `AutoDisableLoadoutsAndWavesWithGravity: true` — automatically defers PMC gear/loadouts, custom/additional waves, and map bot caps to **Gravity** while keeping 100% PMC hostility, responsiveness, HP, finite ammo, and client AI active.

## Map-Aware & Time-Aware Loadouts
- **CQB vs Open Map Split:**
  - **CQB maps** (`factory4_day`, `factory4_night`, `laboratory`, `laboratory_dark`, `labyrinth`, `terminal`): `Assault` and `LonePro` use compact CQB weapon pools, **1x collimators/holos only** (no 4x/sniper optics), high suppressor rates, high-ergo grips, and active weapon flashlights/lasers.
  - **Open maps** (`bigmap`, `woods`, `shoreline`, `lighthouse`, `interchange`, `rezervbase`, `tarkovstreets`, `sandbox`, `sandbox_high`): full rifle/DMR/LMG pools and `Recon` sniper/DMR squads enabled.
- **Night Raids:** detected automatically via night map IDs (`factory4_night`, `laboratory_dark`), `RaidConfiguration.IsNightRaid`, and `WeatherHelper.IsNightTime`. Night PMCs roll NVG-compatible helmets with complete active NVG chains (`Togglable.On = true`, never bare mounts), high suppressor chance (`85–95%`), active tactical lights (`LightIsActiveNightChancePercent = 85`), and rare night thermal optics (`ECHO1`, `REAP-IR` + mount, `FLIR`, `Shakhin`, `T12W`; `T-7` stays excluded).
- **Weighted Ammo Rarity Tiers (`AmmoWeights`):** each caliber uses weighted rarity tables so regular `Assault` PMCs run realistic mid/high ammo instead of spamming ultra-rare AP (`M995`, `SSA AP`, `MAI AP`, `Igolnik`, `BS`, `M61/M993`, `PBP`), while `LonePro` keeps rare access to top AP rounds.

## Archetypes

| Archetype | Squad Size | Maps | Identity |
|---|---:|---|---|
| **Assault** | 2–4 | All maps | Strict faction realism: **BEAR** runs RF rifles + authentic Russian LMGs (`PKM`, `PKP`, `RPK-16`, `RPD`, `RPDN`), RF armor/helmets, `GSSh-01`, dark balaclavas; **USEC** runs NATO rifles/SMGs, NATO plate carriers, helmets, and active headsets. Always carries at least 1 painkiller + structured med kit. |
| **Recon** | 1–2 | Open maps only (0% on Factory, Labs, Labyrinth) | Lightweight DMRs and bolt-actions + sidearm/SMG, high suppressor & optic chance, low bulk. |
| **Stranded** | 1–3 | All maps | Mixed cross-faction worn gear, mid-tier kits, improvised sustain. |
| **LonePro** | 1 (solo) | All maps | High-threat solo operator with suppressed custom rifles/DMRs, weighted top-tier AP ammo, stims, and guaranteed full medical + water/food kit. |

## Waves & Map Caps
- `MapBotCapOverrides`: balanced `BotMaxPvE` / `MaxBotCap` per map (e.g., Factory `16`, Customs `28`, Woods `32`, Shoreline `30`, Interchange/Reserve/Lighthouse `29`) to keep raids active without mid-raid frame drops.
- `CustomPmcWavesByMap`: custom staggered Factory war waves (`6` waves).
- `AdditionalPmcWavesByMap`: staggered mid-raid PMC reinforcement waves across open maps so raid-start CPU load stays smooth.

## Visual Editor
Inspect and tweak archetype pools locally using the bundled offline visualizer:
```bash
python3 tools/pmc-visualizer/server.py
```
(Uses `docs/spt-catalog/catalog.json`, `docs/spt-catalog/extra.json`, and `tools/pmc-visualizer/icons/`.)
