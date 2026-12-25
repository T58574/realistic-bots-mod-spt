# Changelog

All notable changes to `RealisticBots` are documented in this file.

## Unreleased / Next Iteration
- Tune `RealisticBotsMoraleLayer` priority and transitions after live `v0.5.0` raid testing (`DebugLogging = true`).
- Evaluate dynamic visor-state vision penalties for Killa/Tagilla (equipped/lowered vs raised/broken).
- Evaluate lightweight ambient patrol/roam behavior when running without SAIN.
- Collect concrete feedback on `SeekCorpse` -> `Looting Bots` handoff, `RetreatHeal`, and `Surrender` in raids.

## v0.5.0 (Client) - 2026-12-25
### Changed
- Migrated fleeing, retreating to heal, dry corpse-seeking, and cornered surrender into a native `DrakiaXYZ-BigBrain` layer (`RealisticBotsMoraleLayer` + `RealisticBotsMoraleLogic`, priority `88`, `34` bot brains).
- Added hard BepInEx dependency on `xyz.drakia.bigbrain`.
- Stripped direct `Mover.GoToPoint` calls out of `UpdateManual` so the mod no longer fights vanilla AI or `Looting Bots`.
- Removed duplicate `EnablePostCombatScavenge` behavior (left to `Looting Bots`'s native `BigBrain` layer).

## v0.4.1 (Client) - 2026-12-25
### Fixed
- Eliminated in-raid CPU/GC hot loops: increased bot tick interval from `0.5s` to `1.5s`, cached `HasAnyAmmoLeft` for `2s`, re-scanned inventory only on dry/reload/selector events, capped `NavMesh.SamplePosition` probes from `9` to `3`, and added `8s` dry-handler / `4s` repath cooldowns.
- Increased voice cooldowns (`FirstContact`, `LostVisual`, `Reloading`) to reduce repetitive chatter.
- Disabled `EnablePostCombatScavenge` by default to prevent conflicts with `Looting Bots`.

## v0.4.0 (Client) - 2026-12-25
### Fixed
- Fixed silent `StackOverflowException` crash caused by calling `BotWeaponInfo.CheckHaveAmmoForReload()` (which calls `BotReloadMagazine.CanReload` -> `GetMagazineForReload` -> infinite recursion). Replaced with a pure direct equipment/inventory scan plus `[ThreadStatic]` re-entrancy guard.

### Added
- 7 dynamic combat scenarios (each toggleable in BepInEx `F12` under `Scenarios`):
  1. Wounded tactical retreat and `FirstAid` self-heal (`<60%` HP).
  2. Squad morale reactions on boss/ally death (`BotsGroup.RemoveAlly`: panic/tremor vs berserk).
  3. Cornered unarmed scav surrender/cower when no escape space exists.
  4. Post-combat scavenging toward nearby fresh corpses.
  5. Grenade/explosion shock (`DoContusion`, `Tremor`, shout, retreat).
  6. Nearby aggressive enemy push (`Berserk` + shout) when an enemy runs completely dry.
  7. Dry bot seeks nearest corpse to rearm (via `Looting Bots`), then returns to combat once ammo is detected again.
- Expanded `BotVoiceMap` with loot, heal, ally-down, boss-down, grenade shock, surrender, push-dry, and back-in-fight phrases.

## v0.3.0 (Client) - 2026-12-25
### Added
- Active NavMesh fleeing controller (`BotFleeController`) using the real threat position for `SetPanicPoint`.
- `BotNoAmmoSelectorPatch` preserving sidearm switching while ammo remains in another firearm slot, stopping endless empty weapon cycling, and triggering melee rush + `Berserk` for Tagilla/Killa/Kolontay when completely dry.
- Contextual `BotVoiceMap` (`EPhraseTrigger` pools with per-bot cooldowns).
- HP-ratio-aware hit panic and wounded PMC retreat.

## v0.2.0 (Server + Client) - 2026-12-25
### Added
- **Server:** finite bot ammo via `BotConfig.SecureContainerAmmoStackCount = 0` (`EnableFiniteAmmo` toggle in `config.json`), removing SPT's `20` hidden ammo stacks inside bots' `SecuredContainer`.
- **Client:** native `ActiveHealthController.Tremor` on spawn, `BotMoralePatch` (`BotMemory.GetHit` panic/tremor/berserk with cooldown), `BotOutOfAmmoPatch` + `BotReloadStressPatch`, and `BotFairHearingPatch` (`BotHearingSensor.IsSoundHeard` scaling, default `0.65x`).

## v0.1.0 (Server + Client) - 2026-12-25
### Added
- **Server (`net10.0`, SPT `4.1.x`):** `BotPatchEngine`, `config.json` covering all `57` SPT `4.1.7` bot roles (`44` managed across `16` groups, `13` excluded), `CapOnly` clamping, `DryRun`, config validation warnings, `Energy`/`Hydration` tuning, `BotReload` skill normalization, baseline `Core`/`Aiming`/`Look` difficulty limits (including `MiddleDist`, `VisibleDisnaceWithLight`, `LookThroughGrass`), and `7` xUnit tests.
- **Client (`netstandard2.1`, BepInEx 5.4):** `DisableKollontayMisfirePatch` (`ActiveHealthController.AddMisfireEffect`), `BotSpawnEffectsPatch` (`Pain`, `Contusion`, arm `Fracture`, optional `LightBleed`, PMC `PainKiller`) using `ConditionalWeakTable`.
