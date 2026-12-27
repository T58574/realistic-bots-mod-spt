<p align="center">
  <img src="img/main-ico.png" width="220" alt="Realistic Bots for SPT" />
</p>

# Realistic Bots for SPT

Makes Tarkov's AI feel like real humans instead of X-ray bullet sponges — **standalone without needing SAIN**, while automatically getting along with **APBS**, **Gravity**, **ORBIT**, **Fika**, **Questing Bots**, **SAIN**, and **WTT**.

- **SPT `5.0.x`** (`main` branch): latest **`v2.3.0`**
- **SPT `4.1.x`** (`spt-4.1` branch): dedicated backport (`v1.2.0` / `v1.1.0`)

## Highlights
- **Fair HP & real finite ammo** — no more 1000+ HP bullet-sponge heads or infinite hidden ammo. Bots run dry, swap to sidearms, loot corpses for guns/meds, repack mags in cover, extract, or charge with melee when cornered.
- **Human eyes & ears** — dark rooms and night actually blind naked-eye bots (while NVG PMCs see), dense bushes hide you, no 180° sixth-sense when you aim at their back, weapon flashlights dazzle and white-out NVGs, and worn AI guns jam.
- **Alive raids & chatter** — BEAR/USEC PMCs fight each other, flank, cover wounded teammates, use tourniquets/bandages/medkits, mumble on patrol, trash-talk in gunfights, and even answer back if you hit `F1` nearby.
- **Overhauled Tagilla + optional 100% boss spawns** — Tagilla is now a proper 600 HP Factory juggernaut in dark Class 5–6 armor with heavy calibers (and a rare chance to wear his brother Killa's helmet). Optional 1-line toggle for 100% boss spawns across maps.
- **Zero-config mod compatibility** — auto-detects APBS, Gravity, ORBIT, Fika (Beta), Questing Bots, SAIN, and WTT.

## Quick Install
1. Install **DrakiaXYZ-BigBrain** (required) and **DrakiaXYZ-Waypoints** (recommended).
2. Download the release zip matching your SPT version and extract it into your SPT root folder.
3. Launch the game and tweak anything live with **`F12` → `RealisticBots.Client`**.

## Documentation
- **For Players:** [Full Feature Guide, Compatibility & Tips](docs/FORGE_DESCRIPTION.md) · [Changelog](CHANGELOG.md)
- **For Developers:** [Architecture, Build, Config Specs & Engineering Log](docs/DEV.md)

## License
MIT
