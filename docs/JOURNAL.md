# Project Journal: Realistic Bots Mod for SPT

- `last_updated`: `2026-12-25T13:57:00Z`
- `scope`: Server mod (`RealisticBots.Server`, SPT 4.1.x / `.NET 10`) and client plugin (`RealisticBots.Client`, BepInEx 5.4 / `netstandard2.1` / `BigBrain`)
- `owner`: `T58574`

## Current State
- `RealisticBots.Server` is at **`0.2.0`** (`net10.0`, tested against SPT `4.1.7` runtime, `7/7` xUnit tests passing, smoke-tested on real `SPT.Server.exe`).
- `RealisticBots.Client` is at **`0.5.0`** (`netstandard2.1`, Harmony + hard dependency on `xyz.drakia.bigbrain` `1.5.0`, built with `0` warnings / `0` errors).
- Core server features live:
  - Per-group and per-role `BodyParts` HP clamping (`CapOnly: true`), `Energy`/`Hydration` clamping, `BotReload` skill removal, baseline `Core`/`Aiming`/`Look` difficulty bounds (`VisibleDistance`, `VisibleAngle`, `HearingSense`, `ScatteringPerMeter`, `AccuratySpeed`, `FirstContactAddSec`, `FarDistance`, `MiddleDist`, `VisibleDisnaceWithLight`, `LookThroughGrass`), and finite bot ammo (`BotConfig.SecureContainerAmmoStackCount = 0`).
  - Covers all `57` bot roles found in SPT `4.1.7` (`44` managed across `16` groups, `13` excluded by default).
- Core client features live:
  - Kollontay misfire/panic aura blocker (`ActiveHealthController.AddMisfireEffect`).
  - Randomized spawn effects (`Pain`, `Contusion`, `Tremor`, arm `Fracture`, optional `LightBleed`, PMC `PainKiller`).
  - Fair hearing scaling (`BotHearingSensor.IsSoundHeard` power multiplier, default `0.65`).
  - `BigBrain` custom layer `RealisticBotsMorale` (priority `88`, `34` brains) owning `Flee`, `RetreatHeal`, `SeekCorpse`, and `Surrender` intents.
  - Contextual `BotVoiceMap` (`EPhraseTrigger` pools with cooldowns), combat morale (`BotMemory.GetHit`), reload stress tremor (`BotReload.Reload`), ally/boss death shock (`BotsGroup.RemoveAlly`), grenade/explosion shock, dry-enemy push, and sidearm-preserving dry weapon handling (`BotWeaponSelector.TryChangeWeaponCauseNoAmmo`, `BotReload.GetMagazineForReload`).
- In-raid tuning of `v0.5.0` is **in progress**; user played it and confirmed further iteration is needed.

## Active Decisions
- `2026-12-25`: **Split Server vs Client layers** — HP/Energy/Hydration/BotReload/finite ammo/baseline difficulty live in `RealisticBots.Server`; live status effects, morale, fleeing, fair hearing, and Kollontay aura live in `RealisticBots.Client`. Reason: SPT `database/bots/types/*.json` `health` only contains `BodyParts`, `Energy`, `Hydration`, and `Temperature`. Source: `verified-earlier`. Verification: `SPT 4.1.7` bot JSON inspection.
- `2026-12-25`: **Keep `CapOnly: true` default on server** — clamp values downward (`Math.Min`) so bots weakened by other mods are never buffed back up. Reason: avoid silent overwrite conflicts with other server mods (e.g., SVM). Source: `verified-earlier`. Verification: `BotPatchEngineTests.CapOnly_NeverBuffsWeakerBots`.
- `2026-12-25`: **Head HP stays `<= 35` across all managed roles** — even `500 HP` elite bosses (Gluhar, Killa, Kollontay, Goons) keep `Head = 35` (`30` for scavs/marksmen/Reshala) so armor/helmets matter instead of bullet-sponge heads. Reason: user design requirement. Source: `verified-earlier`. Verification: `config.json` audit + live Factory raid test (BS round to Tagilla head = 1 shot).
- `2026-12-25`: **No guaranteed bleeds or leg fractures on spawn** — scav `LightBleedChance = 0.0`, only arm fractures allowed. Reason: spawn bleeds kill bots off-screen before contact; leg fractures plus overweight turn bots into immobile AFK targets. Source: `training-cold` (accepted design decision).
- `2026-12-25`: **Use `BotConfig.SecureContainerAmmoStackCount = 0` for finite bot ammo** — remove SPT's `20` hidden ammo stacks inside bots' `SecuredContainer` instead of patching `BotReload.AddAmmoToMag` (which legitimately packs real pocket/rig ammo). Source: `verified-earlier`. Verification: SPT `4.1.7` smoke test (`ReserveAmmo: 20->0 stacks`) + live raid confirmation (bots run dry and switch to sidearms).
- `2026-12-25`: **Integrate with `Looting Bots` instead of reimplementing looting** — drop `EnablePostCombatScavenge` duplicate loop in `v0.5.0`; let `Looting Bots` handle calm corpse/container looting via its own `BigBrain` layer while `RealisticBots` guides dry bots toward corpses (`SeekCorpse`) and detects rearming. Reason: avoid duplicating inventory transactions/appraiser and avoid fighting `BigBrain`. Source: `verified-earlier`.
- `2026-12-25`: **Use `DrakiaXYZ-BigBrain` (`CustomLayer` / `CustomLogic`) for all bot locomotion** — superseded `v0.3.0`/`v0.4.x` direct `Mover.GoToPoint` calls from `UpdateManual`. Reason: direct mover calls fight vanilla AI and `Looting Bots` brain layers every frame, causing twitching and CPU thrash. Source: `verified-earlier`. Verification: `v0.5.0` clean build against `DrakiaXYZ-BigBrain 1.5.0`.
- `2026-12-25`: **No SAIN hard dependency; test standalone first** — `SAIN` is optional/disabled in user's test setup (note: `Black Division` and `MoreBotsAPI` declare hard dependencies on `me.sol.sain`). Reason: isolate vanilla AI + `RealisticBots` behavior without SAIN overriding vision/hearing/aggro. Source: `verified-earlier`. Verification: SPT `4.1.7` `ModValidator` log inspection.

## Risks and Mitigations
- **Incident lesson (`2026-12-25`, `v0.3.0` silent crash):** `BotWeaponInfo.CheckHaveAmmoForReload()` calls `BotReloadMagazine.CanReload` -> `GetMagazineForReload` -> `BotOutOfAmmoPatch.Postfix` -> infinite recursion -> `StackOverflowException` (no Windows Event `1000`, no Unity stack trace). **Mitigation (`v0.4.0+`):** direct read-only inventory/equipment scan + `[ThreadStatic]` re-entrancy guard. Never call `BotReload` or `BotWeaponInfo` ammo checks inside reload/selector hooks. Verification: `Mono.Cecil` IL trace + fixed in `v0.4.0`.
- **Incident lesson (`2026-12-25`, `v0.4.0` CPU spike & twitchy AI):** calling `container.GetAllItems()` every `0.5s` per bot, `9` `NavMesh.SamplePosition` calls per repath, uncapped `TryChangeWeaponCauseNoAmmo`, and `Mover.GoToPoint(..., force: true)` from `UpdateManual` caused pathfinding thrash and high CPU load. **Mitigation (`v0.4.1`–`v0.5.0`):** `1.5s` light tick, `2s` cached ammo check (only re-scanned on dry state or reload/selector events), `8s` dry-handler cooldown, `3` `NavMesh` probes max, and `BigBrain` ownership of locomotion. Verification: code audit + clean build; live CPU profiling still needed in raid.
- **Unverified `v0.5.0` edge cases:** `SeekCorpse` hands off control when within `2m` of a corpse, which depends on `Looting Bots` actually having line-of-sight/corpse looting enabled and not hitting its scan cooldown. Also `BigBrain` priority `88` may preempt or conflict with vanilla grenade-evade or boss-specific layers — needs live verification across Factory/Customs/Streets.
- **Compatibility risk with `SAIN`:** if a user re-enables `SAIN`, its client-side vision/hearing/aggro overrides can mask server `difficulty` caps and `BotFairHearingPatch`.

## Config and Environment
- **SPT target:** `4.1.x` (verified on `4.1.7`), server runtime **`net10.0`**, `.NET 10 SDK` required for builds.
- **SPT 4.1 API conventions (verified):** `IModMetadata` (with `HasPrepatcher`, not `AbstractModMetadata`), `IOnLoad.OnLoadAsync(CancellationToken)`, `OnLoadOrder.PostLoad` (not `PostDBModLoader`), direct DI injection for `BotTable` and `BotConfig`.
- **Build parameters:** pass `-p:SptRuntimeDir=<path>` for server (links exact runtime `SPTarkov.*.dll` instead of older NuGet `4.1.2`) and `-p:SptPath=<path>` for client (`Assembly-CSharp.dll`, `BepInEx`, `DrakiaXYZ-BigBrain.dll`). Do not hardcode machine-specific paths.
- **Recommended companion mod settings observed during testing:**
  - `Ai Limit` (`com.dvize.ailimit.cfg`): default `Bot Limit (At Distance) = 6` and `Delay frames = 300` freezes most bots as AFK statues; disable for testing or raise cap to `16-20` and reduce delay to `60`.
  - `Looting Bots` (`me.skwizzy.lootingbots.cfg`): default `Enable corpse looting = Scav, Pmc, PlayerScav, Raider` excludes bosses/followers/cultists/bloodhounds; set to `All` if desired, enable `Use weight restriction = true`, and consider enabling line-of-sight checks.
  - `SAIN` (`CoreOverrides.json`): sets door hearing to `40m` / breach to `70m`, `CAN_SHOOT_TO_HEAD: true`. Disabling SAIN requires also disabling mods that depend on `me.sol.sain` (e.g., `Black Division`, `MoreBotsAPI`), or SPT `ModValidator` blocks loading all server mods.
- **Verified EFT `4.1.7` client API hooks:**
  - `ActiveHealthController.AddMisfireEffect` (only 2 callers: `BossKolontay.OnEnemyHitted`, `BossKolontayBaseFightLayer.EndOneMeleeAttack`).
  - `ActiveHealthController.Tremor`, `ActiveHealthController.Berserk`, `ActiveHealthController.Wound` are `NestedPublic` (usable directly via `AddEffect<T>`).
  - `BotOwner.PostActivate`, `BotOwner.UpdateManual`, `BotOwner.Memory` (`public EFT.BotMemory`), `BotReload._owner` (`public`), `BotWeaponSelector._owner` (`public`), `BotsGroup.RemoveAlly`, `BotsGroup.DeadBodiesController.BodiesByGroup`, `BotHearingSensor.IsSoundHeard`.

## Open Questions
- How should `v0.5.0` `BigBrain` layer priority (`88`) be tuned relative to vanilla grenade evade, boss combat, and `Looting Bots`? (Check exact layer priorities in `BigBrain` debug overlay.)
- What specific behaviors still feel "off" or buggy after the user's `v0.5.0` raid test? (Collect concrete map/bot/log notes via `DebugLogging = true`.)
- Should `Killa`/`Tagilla` vision cone limits dynamically check whether the closed visor/face shield is actually equipped and down vs raised/broken?
- Should we add a lightweight ambient patrol/roam `BigBrain` layer for playing without `SAIN` or `Questing Bots`?
- Should `RealisticBots.Server` version (`0.2.0`) and `RealisticBots.Client` version (`0.5.0`) stay independent or be unified on release tags?

## Hygiene Debt
- Add automated unit tests for pure `RealisticBots.Client` decision helpers (role classifiers, cooldown math, `BotVoiceMap` fallback) where Unity runtime isn't required.
- No CI workflow yet in GitHub repo (`.github/workflows`).
- Add `RealisticBots.sln` at repo root? Not needed until multi-project IDE workflow becomes painful; currently each `.csproj` builds cleanly standalone.
- Keep `README.md` synchronized with `CHANGELOG.md` when moving to `v0.6.0+`.

## Verification Log
- `2026-12-25`: Verified all `57` SPT `4.1.7` bot roles accounted for once in `config.json` (Python check + xUnit `BundledConfigJson_DeserializesWithoutDuplicates`).
- `2026-12-25`: `RealisticBots.Server v0.2.0` built (`0` warnings, `0` errors), `7/7` xUnit tests passed, real `SPT.Server.exe 4.1.7` smoke test printed `Stage 1/v0.2.0 APPLIED: 44 bot roles (HP: 40, Energy/Hydration: 44, Difficulty: 25, ReloadSkill: 15, ReserveAmmo: 20->0 stacks, CapOnly: True)`.
- `2026-12-25`: Verified in live raid that Tagilla dies in 1 BS headshot, reload/fire speed feels realistic, and bots run dry and switch to sidearms.
- `2026-12-25`: `RealisticBots.Client v0.5.0` built (`0` warnings, `0` errors) and deployed. User tested briefly and reported further system tuning is needed; no `DebugLogging` raid trace captured for `v0.5.0` yet.
