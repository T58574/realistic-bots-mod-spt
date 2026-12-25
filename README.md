# Realistic Bots Mod for SPT 4.1.x

Realistic bot rebalance for Single Player Tarkov (`SPT 4.1.x`, `.NET 10`).

The mod is split into two independent layers to avoid breaking other AI mods:
- **Stage 1 (`src/RealisticBots.Server`, v0.3.0)**: server-side mod that tunes bot HP (`BodyParts`), `Energy`/`Hydration`, `BotReload` skill normalization, finite bot ammo (`BotConfig.SecureContainerAmmoStackCount = 0`), disabling random patrol item drops (`DisableRandomItemDrop = true`), and baseline `difficulty` limits (`VisibleDistance`, `VisibleAngle`, `HearingSense`, `ScatteringPerMeter`, `AccuratySpeed`, `FirstContactAddSec`, `LookThroughGrass`).
- **Stage 2 (`src/RealisticBots.Client`, v0.8.0, requires `BigBrain`)**: BepInEx client plugin (`netstandard2.1` + Harmony + `DrakiaXYZ-BigBrain` `CustomLayer`/`CustomLogic`, priority `76`, `40` verified EFT 4.1.7 brains) that cleanly owns bot locomotion during survival & morale states without preempting grenade evasion (`80`), exfiltration (`79`), or jam clearing (`78`). Includes Kollontay aura removal, spawn effects, sound-type + wall-occlusion + dynamic headgear (`FaceShield`/`EDeafStrength`/`Earpiece`) perception, `SetUnderFire` suppression morale, helmet-hit contusion, player-vulnerability push (reload/heal/dry-click/jam), tactical squad cover-fire pairing, stealth/solo-aware `BotVoiceMap`, cover-graph squad-spaced fleeing, safe `RetreatHeal`, real crouch `Surrender`, smart dry weapon rotation & ruined-armor upgrades (`BotWeaponScavenger`), calm tactical mag repacking, crippled/blacked-leg painkiller & corpse med scavenging (`BotMedSurvivalHelper`), and dry/crippled raid extraction (`BotExfilHelper`).

## Как это не конфликтует с другими модами
- Загружается на `OnLoadOrder.PostLoad + 100`.
- По умолчанию включён режим **`CapOnly: true`**: мод только ограничивает значения сверху (`Math.Min`), поэтому если другой мод сделал бота слабее, мы не откатываем это обратно.
- Переопределения `difficulty` (дальность, угол обзора, слух, разброс, скорость реакции) отключаются одним флагом `EnableDifficultyTweaks: false`.
- **Важно про SAIN:** серверный мод задаёт базовые таблицы, но в рейде часть параметров зрения/слуха/реакции может перекрываться настройками **SAIN** (`F6`). Тонкая настройка в рейде будет доведена на Этапе 2.
- **Важно про дебафы:** серверная база SPT хранит только `BodyParts`, `Energy`, `Hydration` и `Temperature`. Переломы, кровотечения, контузия, тремор, берсерк и аура Коллонтая реализуются только на клиенте (Этап 2).

## Профили HP (Этап 1, `config.json`)
| Группа | Всего HP | Голова / Грудь | Еда / Вода |
|---|---:|---:|---:|
| Дикие (`assault`) | 320 | 30 / 65 | 40–65 |
| Дикие-снайперы (`marksman`) | 360 | 30 / 75 | 55–80 |
| Проклятые (`cursedassault`, `crazyassaultevent`) | 360 | 35 / 75 | 40–65 |
| ЧВК (`pmcbear`, `pmcusec`, `bear`, `usec`) | 440 | 35 / 85 | 75–100 |
| Рейдеры (`pmcbot`) | 400 | 35 / 80 | 60–80 |
| Отступники (`exusec`) | 440 | 35 / 85 | 85–100 |
| Бладхаунды (`arenafighterevent`) | 420 | 35 / 85 | 75–100 |
| Решала (`bossbully`) | 340 | 30 / 70 | 65–85 |
| Свита Решалы (`followerbully`) | 400 | 35 / 80 | 65–85 |
| Штурман и свита (`bosskojaniy`, `followerkojaniy`) | 440 | 35 / 85 | 80–100 |
| Глухарь, Килла, Коллонтай, Гуны | 500 | 35 / 95 | 85–100 (Глухарь/Коллонтай: 90–100) |
| Свита Глухаря (`followergluhar*`) | 440 | 35 / 85 | 80–100 |
| Партизан, Тагилла, Санитар, Кабан, свита Кабана/Санитара/Коллонтая | 400 | 35 / 80 | 55–80 (Тагилла: 50–75, Кабан: 60–85) |
| Зрячий и свита (`bosszryachiy`, `followerzryachiy`) | 400 | 35 / 80 | 60–85 |
| Сектанты (`sectantwarrior`, `oni`, `predvestnik`, `prizrak`) | 380 | 35 / 75 | 50–75 |
| Жрец (`sectantpriest`) | 400 | 35 / 80 | 60–80 |

Ивент-роли и служебные боты (`shooterbtr`, `ravangezryachiyevent`, `gifter`, `spirit*`, `peacemaker`, `skier`, `infected*`, `tagillahelperagro`) по умолчанию добавлены в `ExcludedRoles`.

У Киллы/Тагиллы (и их агро-версий) в `RoleOverrides` дополнительно ограничены `MaxVisibleDistance` и `MaxVisibleAngle` под маски/забрала. У Зрячего и свиты ограничены дальность, угол, слух, минимальный разброс и задержка первого контакта. Всем боссам (через `NormalizeReloadSkill`) сбрасывается завышенный навык `BotReload`.

## Сборка
Требуется **.NET 10 SDK**.

Сборка под установленный сервер SPT 4.1.x (рекомендуется, чтобы точно совпала версия `SPTarkov.Server.Core.dll`):
```powershell
dotnet build src/RealisticBots.Server/RealisticBots.Server.csproj -c Release -p:SptRuntimeDir="<path-to-SPT-runtime>"
```

Запуск юнит-тестов:
```powershell
dotnet restore tests/RealisticBots.Server.Tests/RealisticBots.Server.Tests.csproj -p:SptRuntimeDir="<path-to-SPT-runtime>" --source https://api.nuget.org/v3/index.json
dotnet test tests/RealisticBots.Server.Tests/RealisticBots.Server.Tests.csproj -c Release -p:SptRuntimeDir="<path-to-SPT-runtime>" --no-restore
```

Сборка без локальной копии SPT (fallback на NuGet `4.1.2`):
```bash
dotnet build src/RealisticBots.Server/RealisticBots.Server.csproj -c Release
```

## Документация проекта
- [docs/JOURNAL.md](docs/JOURNAL.md) — актуальное состояние, согласованные решения, уроки из инцидентов, совместимость и открытые вопросы.
- [CHANGELOG.md](CHANGELOG.md) — полная история изменений (`v0.1.0` → `v0.5.0`) и список следующих доработок.
- [docs/STAGE2_DESIGN.md](docs/STAGE2_DESIGN.md) — архитектура клиентского плагина и поэтапной альтернативы SAIN.

## Диагностика: «боты стоят AFK», «видят сквозь стены», зависимости
- **AFK-боты:** проверь конфиг `Ai Limit` (`com.dvize.ailimit.cfg`). Значение `[Bot Limit (At Distance)] = 6` замораживает всех ботов сверх 6 активных на карте; `Delay frames before recheck bots = 300` добавляет до 5 секунд задержки пробуждения при 60 FPS.
- **Реакция на звук сквозь стены:** в `SAIN` (`F6`) и его `CoreOverrides.json` двери слышны на `40 м` (выбивание на `70 м`). Ослабь **Hearing** и **Vision** в меню `SAIN` или рассмотри постепенную замену из [docs/STAGE2_DESIGN.md](docs/STAGE2_DESIGN.md).
- **Отключение SAIN и зависимости:** моды `Black Division` и `MoreBotsAPI` жёстко требуют `me.sol.sain`; если отключить только `SAIN`, валидатор SPT не загрузит вообще ни один серверный мод.
- **Рекомендуемая настройка `Looting Bots`:** в серверном `Skwizzy.LootingBots/Config/config.json` выставь `"PmcSpawnWithLoot": false` (иначе при `true` + пороге `PMC: Min loot value threshold = 15000` ЧВК сразу после спавна выкидывают спавн-лут на пол в `CleanupInventoryAsync`). В клиенте выставь `Enable corpse looting = All` и `Use weight restriction = true`.

## Новые флаги в `config.json` (v0.2.0)
- `EnableFiniteAmmo: true` и `SecureContainerAmmoStackCount: 0` — убирает скрытые `20` стаков патронов из `SecuredContainer` ботов, чтобы они воевали только реальными магазинами и россыпью в карманах/разгрузке.
- `DryRun: true` — считает и логирует изменения без записи в базу.
- `DebugLogging: true` — печатает предупреждения (дубли ролей, выход за границы) и сводку по каждой роли (`HP до -> после`).
- `MaxMiddleDistance` / `MaxVisibleDistanceWithLight` — по умолчанию ограничиваются значением `MaxVisibleDistance`, чтобы фонарик не давал боссу в маске обзор на 200 м.

Сборка клиентского плагина (Этап 2, BepInEx):
```powershell
dotnet build src/RealisticBots.Client/RealisticBots.Client.csproj -c Release -p:SptPath="<path-to-SPT-install>"
```

## Установка
- Сервер: скопируй содержимое `src/RealisticBots.Server/bin/Release/RealisticBots.Server/` (`RealisticBots.Server.dll` и `config.json`) в `<SPT>/user/mods/RealisticBots.Server/`.
- Клиент: скопируй `src/RealisticBots.Client/bin/Release/RealisticBots.Client/RealisticBots.Client.dll` в `<SPT>/BepInEx/plugins/RealisticBots.Client/`.

Любые значения HP, энергии, воды, лимитов сложности и списков ролей можно менять в `config.json` без пересборки.

## Roadmap: Stage 2 (`RealisticBots.Client`, BepInEx)
- Рандомные статусные эффекты на спавне и в бою с безопасными шансами (чтобы дикие не умирали от кровотечения до встречи с игроком и не замирали на точке от переломов).
- Триггеры панической атаки (дикие, Решала) и берсерка (дикие/ЧВК/рейдеры/Тагилла).
- Отключение ауры паники и клинов оружия от дубинки Коллонтая.
- Коррекция зрения в масках Киллы/Тагиллы и балансировка Зрячего поверх SAIN.

## License
MIT
