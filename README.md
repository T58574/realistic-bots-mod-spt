<p align="center">
  <img src="img/main-ico.png" width="220" alt="Realistic Bots for SPT" />
</p>

# Realistic Bots for SPT

Standalone Tarkov AI overhaul that does not require SAIN. It also detects and defers to APBS, Gravity, ORBIT, Fika, Questing Bots, SAIN, and WTT when they are installed.

- SPT `5.0.x` (`main` branch): `v2.4.0`
- SPT `4.1.x` (`spt-4.1` branch): `v1.2.0` / `v1.1.0`

## What it changes

| Area | Behavior |
|---|---|
| Health and ammo | Grounded HP pools (`320` scavs, `440` PMCs, `500` elite bosses, `600` Tagilla) with `30-35 HP` heads (`40` on Tagilla). Hidden infinite container ammo is removed; dry bots switch to sidearms, loot loaded weapons, repack mags in cover, extract, or melee-rush up close. |
| Vision and hearing | Naked-eye bots lose range in darkness and unlit interiors while NVG and thermal PMCs keep sight. Dense bushes block vision beyond CQB. Aiming at an unaware bot's back does not alert it. Flashlights dazzle bots and blind NVGs up to `38m`. Vertical footstep hearing drops from `116m` to `14m`. |
| Combat and chatter | BEAR and USEC PMCs fight each other, push map POIs, flush cover with grenades, flank into crossfire, run full-auto in CQB, cover healing squadmates, pop stims/medkits, and jam on worn (`<93%`) or overheated guns. Melee bots and bosses rush under `Berserk`. Bots mumble on patrol, call out combat events, and answer nearby `F1` lines. |
| Performance (AI Limiter) | Built-in role-aware AI Limiter sleeps distant bots while keeping active firefights, bosses, scoped targets, and small maps awake (`+33 FPS` measured on Customs). |
| Tagilla and boss spawns | Tagilla gets `600 HP` (`40 HP` head), Class 5-6 dark armor presets, heavy-caliber weapons, guaranteed medkits, and a `16%` chance to wear Killa's helmet. `boss_archetypes.json` includes an optional off-by-default switch for custom or `100%` boss spawn chances. |
| Mod compatibility | Auto-detects APBS, Gravity, ORBIT, Fika (Beta), Questing Bots, SAIN, and WTT on startup or raid load. |

## Install

1. Install `DrakiaXYZ-BigBrain` (required) and `DrakiaXYZ-Waypoints` (recommended).
2. Extract the release zip matching your SPT version into the SPT root folder.
3. Adjust live client settings in game with `F12` -> `RealisticBots.Client`.

## Documentation

- Players: [Feature guide and compatibility](docs/FORGE_DESCRIPTION.md) · [Changelog](CHANGELOG.md)
- Developers: [Architecture, build, and engineering log](docs/DEV.md)

## License

MIT
