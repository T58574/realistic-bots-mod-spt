# Stage 2 Design: Client Plugin (`RealisticBots.Client`, BepInEx)

This document maps out the client-side BepInEx plugin (`netstandard2.1` + Harmony + `DrakiaXYZ-BigBrain`) and how it solves in-raid behaviors that server JSON tables cannot control.

> Implementation status is tracked in [JOURNAL.md](JOURNAL.md) and [CHANGELOG.md](../CHANGELOG.md). As of `v0.5.0`, Sections 1, 2, and the `BigBrain` morale/flee/corpse-seek/heal/surrender layer are implemented; dynamic visor-state vision and ambient roaming remain open.

## 1. Realistic Status Effects on Bots (Spawn & Combat) — *Implemented (`v0.1.0`–`v0.2.0`)*
In Escape from Tarkov, `ActiveHealthController` simulates effects (`Fracture`, `LightBleeding`, `HeavyBleeding`, `Contusion`, `Tremor`, `Pain`, `FreshWound`, `Berserk`, `Painkiller`, `PanicAttack`) inside the raid. Server-side `database/bots/types/*.json` only stores `BodyParts`, `Energy`, `Hydration`, and `Temperature`.

### Safe-by-default rules
- **No guaranteed bleeds on spawn**: bots that spawn bleeding die quietly in cover before the player encounters them. Only apply bleeds with a low optional chance or trigger them on first combat damage.
- **No guaranteed leg fracture + heavy overweight on scavs**: combining both creates immobile "AFK statues".
- **Randomized pools per role** configured through BepInEx `ConfigurationManager` (or JSON config next to the DLL):
  - `assault`: high chance of `Pain` / `Tremor` / `Contusion` / `FreshWound`; low chance of arm `Fracture` or `LightBleeding`; rare `Berserk` on low HP.
  - `marksman`: `Contusion`, `Tremor`, mild overweight / fatigue.
  - `pmc`: `FreshWound`, occasional `Painkiller` / `Berserk` trigger under fire.
  - `pmcbot` (raiders): `FreshWound`, `Contusion`, `Tremor`, `Berserk` trigger.
  - `exusec` (rogues): rare `Contusion` or `FreshWound`.
  - `bossbully`: panic/retreat trigger when hurt or outnumbered.
  - `bosstagilla`: `FreshWound`, `Contusion`, `Tremor`, `Berserk` trigger (replacing panic).
  - `bosssanitar` & guards: `Tremor`, stim/painkiller effects.
  - `bosspartisan`: `Tremor`, overweight/fatigue simulation.
  - `sectant*`: `Contusion`, `Tremor`, `FreshWound`, low-chance bleeds.

## 2. Removing Kollontay's Panic & Weapon-Jam Aura — *Implemented (`v0.1.0`)*
Kollontay's baton triggers a forced proximity panic effect that jams closed-bolt weapons via `ActiveHealthController.AddMisfireEffect` (verified to have only 2 callers: `BossKolontay.OnEnemyHitted` and `BossKolontayBaseFightLayer.EndOneMeleeAttack`).
- Blocked via Harmony `Prefix` in `DisableKollontayMisfirePatch.cs`.
- Gated behind BepInEx config toggle (`DisableKollontayAura = true`).

## 3. Helmet & Visor Vision Limits (Killa, Tagilla, Zryachiy) — *Partially Implemented*
Server `Core.VisibleDistance`, `Core.VisibleAngle`, `Look.MiddleDist`, `Look.VisibleDisnaceWithLight`, and `Look.FarDistance` provide a baseline (`v0.1.0`), but client AI mods (such as SAIN) can override vision/hearing dynamically.
- **Open:** add a client-side dynamic check that reduces vision cone only while Killa/Tagilla actually wear a lowered/intact face shield or welding mask.
- **Option B (replace SAIN gradually):** see Section 4.

## 4. Gradual Alternative to SAIN (Architecture Proposal)
Rewriting all of SAIN is a multi-month project, because SAIN replaces tactical cover selection, squad comms, grenade reactions, recoil, hearing, and personality presets. Instead, if the goal is *"aggressive player, believable bots that do not shoot through walls or swarm like zombies"*, build **three small focused Harmony modules** on top of vanilla AI + `BigBrain` + `Waypoints`:

1. **Fair Vision & Hearing Cap (small, high impact):** clamp hearing radius for doors/footsteps through walls, slow down reaction acquisition time, and strip foliage X-ray.
2. **Morale / Panic / Berserk State (unique to this mod):** scavs and Reshala retreat or take cover when hit or hearing close PMC fire; Tagilla/raiders/PMCs occasionally trigger `Berserk` rush.
3. **Lightweight Ambient Roam (optional):** periodically push idle non-combat bots to nearby patrol/loot points so the map feels alive without needing a heavy AI framework.

*(If testing without SAIN, also check `Ai Limit` — setting active bot cap to `6` freezes most bots on large maps.)*
