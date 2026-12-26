# PMC Archetypes (`pmc_archetypes.json`)

- **Привязка к уровню отключена** (`DisableLevelBasedEquipmentScaling: true`): экипировка, плиты и патроны зависят только от архетипа и фракции.
- **Спавн без ценного лута** (`DisablePmcSpawnLoot: true`): на старте рейда у ЧВК только снаряга, БК, гранаты, структурированная медицина и вода/еда.
- **Опциональный блок WTT** (`EnableOptionalWttPools: true`): модовые пушки и снаряга (`WTT-Armory`, `WTT-ContentBackport`) подхватываются автоматически при наличии в базе SPT и валидируются на старте сервера.

## Распределение архетипов по картам (веса)

| Карта | Штурмовики | Разведка | Брошенные контрактники | Вольные профи |
|---|---:|---:|---:|---:|
| `factory4_day` | 45% | 0% | 30% | 25% |
| `factory4_night` | 45% | 0% | 25% | 30% |
| `laboratory` | 55% | 0% | 15% | 30% |
| `labyrinth` | 50% | 0% | 20% | 30% |
| `bigmap` | 35% | 15% | 30% | 20% |
| `woods` | 25% | 35% | 20% | 20% |
| `shoreline` | 30% | 25% | 25% | 20% |
| `lighthouse` | 30% | 30% | 20% | 20% |
| `interchange` | 40% | 10% | 30% | 20% |
| `rezervbase` | 40% | 20% | 20% | 20% |
| `tarkovstreets` | 35% | 15% | 30% | 20% |
| `sandbox` | 25% | 15% | 45% | 15% |
| `sandbox_high` | 35% | 20% | 25% | 20% |

## Штурмовики (`Assault`)

- **Отряд:** 2-4 чел. | **Карты:** *
- **Шансы:** глушитель `35%`, оптика `70%`, броня/плитник `100%`, шлем `100%`, наушники `100%`, запаска `55%`
- **БК, медицина и провизия:** маг. `4-6`, гранаты `3-5`, аптечка `1-1`, жгут `1-1`, бинт `1-1`, шина `1-1`, обезбол `1-1`, стимы `0-1`, вода `1-1`, еда `0-1`

### Фракция: `BEAR` (строго своя снаряга)

| Слот | Пул |
|---|---|
| **Основное (база)** | AK-12, AK-74M, AK-74N, AK-105, AK-103, AK-104, AKM, AKMN, AS VAL, SR-3M, 9A-91, ASh-12, RPK-16, SR-2M, PP-19-01 |
| **Основное (WTT опц.)** | AN-94, AEK-971, AEK-973, A-545, AK-107, NL545 GP, NL545 DI, AS VAL MOD.4 |
| **Вторичное / Пистолеты** | SR-1MP, PL-15, MP-443 Grach, APS |
| **Бронеразгрузки (база)** | Bagariy кл.5/25яч, CPC MOD.1 кл.5/23яч, A18 Skanda кл.4/25яч, TV-110 кл.4/23яч, SP PC V2 кл.4/20яч, SP PC V2 кл.4/20яч, ANA M1 кл.4/20яч, ANA M2 кл.4/18яч, SD mod.2 кл.6/14яч |
| **Бронеразгрузки (WTT опц.)** | 6B45 кл.6/19яч, 6B45 кл.5/16яч, Gladiator-S кл.5/22яч, SP PC V2 кл.6/20яч, SP PC V2 кл.4/20яч, ANA M2 кл.4/18яч |
| **Бронежилеты (база)** | 6B43 кл.6, Zhuk EMR кл.6, Redut-T5 кл.6, Defender-2 кл.5, Korund-VM кл.5, Korund-VM кл.5, Redut-M кл.5, Redut-M кл.5, Gzhel-K кл.5, 6B13 EMR кл.4, 6B13 FL кл.4, 6B23-2 MF кл.4 |
| **Бронежилеты (WTT опц.)** | 6B45 кл.6, Gladiator-S кл.6, Defender-2 кл.5, Redut-M кл.5 |
| **Разгрузки (под броник)** | Poyas combo/25яч, Alpha/20яч, Alpha/20яч, Zhuk/20яч, Zhuk/20яч, MK3 TV-104/20яч, MK3 TV-104/20яч, CR MK2 (A)/18яч, BSS-MK1/16яч |
| **Шлемы (база)** | Altyn кл.5, Rys-T кл.5, Vulkan-5 кл.5, Vulkan-5 кл.5, LShZ-2DTM кл.4, ZSh-1-2M кл.4, ZSh-1-2M кл.4, Maska-1SCh кл.4, 6B47 кл.3, 6B47 EMR кл.3, LShZ кл.3, Tor-2 кл.3 |
| **Шлемы (WTT опц.)** | Altyn кл.5, Titan Aramid кл.4, Titan Aramid кл.4 |
| **Кепки / Панамы** | - |
| **Наушники** | GSSh-01 |
| **Балаклавы** | CF, CF, Oak, Surpat, Tiger, Momex, Smoke, Balaclava |
| **Рюкзаки** | 6Sh118/48яч, Attack 2/35яч, T30/30яч, T30/30яч, Beta 2/30яч, T20/25яч, RK-PT-25/25яч, Berkut/20яч |
| **Гранаты** | F-1, RGD-5, RGO, RGN, VOG-25, Zarya |
| **Аптечки / Жгуты / Бинты / Шины** | Salewa, IFAK, CALOK-B, Esmarch, Bandage, Alu splint, Splint |
| **Обезбол / Стимы** | Ibuprofen, Morphine, Analgin, Propital, Zagustin |
| **Вода / Еда** | Water, EWR, Pineapple, Aquamari, Iskra, Tarker, Slickers, Alyonka |
| **Одежда (верх / низ)** | FSB Fast Response (`bear_upper_fsbfastresponse`), BEAR OPS MGS (`bear_top_ops_windshirt`), bear_upper_SpNa (`bear_upper_SpNa`), bear_upper_g99 (`bear_upper_g99`), top_bear_voin (`top_bear_voin`), bear_upper_zaslon (`bear_upper_zaslon`), BEAR Black Lynx (`bear_upper_blacklynx`) / FSB Urban Tact (`bear_lower_fsburban`), BEAR URON (`bear_lower_ops_windshirt`), bear_lower_spna (`bear_lower_spna`), bear_lower_g99 (`bear_lower_g99`), bear_lower_voin (`bear_lower_voin`), bear_lower_combat (`bear_lower_combat`), BEAR Gorka SSO (`bear_lower_gorkasso`) |
| **Патроны** | `545x39`: BP, 7N40, BT, PP; `762x39`: BP, PP, PS; `9x39`: SP-6, PAB-9, SPP; `762x54R`: BT, PS, LPS; `127x55`: PS12B, PS12; `9x21`: 7N42, BT, 7U4; `9x19PARA`: PBP, AP 6.3, Pst; `9x18PM`: PBM, PstM; `12g`: AP-20, Flechette |

### Фракция: `USEC` (строго своя снаряга)

| Слот | Пул |
|---|---|
| **Основное (база)** | M4A1, HK 416A5, Mk 16, Mk 16, Mk 17, Mk 17, X-17, MCX .300 BLK, MDR, MDR, AUG A3, G36, SA58, SPEAR 6.8, Model 1, MP7A2, P90, MPX, Vector .45ACP |
| **Основное (WTT опц.)** | HK 416A5, Tavor X95, Carmel, MSBS Grot, F2000, Masada, Ak5C, HK417, M249, EVOLYS, EVO 3 |
| **Вторичное / Пистолеты** | M9A3, P226R, Glock 19X, Glock 17, USP .45, M45A1, FN 5-7 FDE |
| **Бронеразгрузки (база)** | Osprey MK4A (P) кл.5/24яч, Osprey MK4A (A) кл.4/25яч, AVS кл.4/23яч, AVS кл.4/23яч, TacTec кл.5/18яч, TacTec кл.5/18яч, RBAV-AF кл.4/19яч, Strandhogg кл.4/17яч, Banshee кл.4/16яч, TT MKIII кл.5/15яч, MMAC кл.4/14яч |
| **Бронеразгрузки (WTT опц.)** | LV-119 кл.5/28яч, LV-119 кл.5/25яч, Siege-R кл.5/25яч, JPC кл.5/24яч, FCPC V5 кл.5/14яч, Strandhogg кл.4/17яч |
| **Бронежилеты (база)** | THOR IC кл.6, Slick кл.6, Slick кл.6, Hexgrid кл.6, Gen4 Full кл.5, Gen4 Assault кл.5, Gen4 HMK кл.5, HPC кл.5, HPC кл.5, Trooper кл.4, OTV кл.4, OTV кл.4 |
| **Бронежилеты (WTT опц.)** | - |
| **Разгрузки (под броник)** | MPPV/24яч, BlackRock/20яч, BlackRock/20яч, LBCR/18яч, LBCR/18яч, Thunderbolt/16яч, Commando/16яч, D3CRX/16яч |
| **Шлемы (база)** | FAST MT кл.4, FAST MT кл.4, EXFIL кл.4, EXFIL кл.4, AirFrame кл.4, ULACH кл.4, ULACH кл.4, ACHHC кл.4, FLUX кл.4, STRIKE кл.4, BAC Bastion кл.4, DA Bastion кл.4, TC-2001 кл.4, TC 800 кл.4 |
| **Шлемы (WTT опц.)** | EXFIL кл.4, AirFrame M-LOK кл.4, ACHHC кл.4 |
| **Кепки / Панамы** | - |
| **Наушники** | ComTac II, ComTac IV, ComTac V, ComTac VI, Sordin, Liberator, XCEL, Tactical Sport, Razor, M32, RAC |
| **Балаклавы** | CF, CF, MCTP, DPM D, Tiger, Momex, Smoke, Shemagh, Shemagh |
| **Рюкзаки** | RUSH 100/45яч, Blackjack 50/42яч, SATL/36яч, G2 Gunslinger II/35яч, Paratus/35яч, Trooper 35/35яч, Tri-Zip/30яч, F5 Switchblade/30яч, Dragon Egg MKII/25яч, LBT-1476A/25яч |
| **Гранаты** | M67, V40, M7290, M18 |
| **Аптечки / Жгуты / Бинты / Шины** | AFAK, IFAK, Salewa, CAT, CALOK-B, Bandage, Alu splint |
| **Обезбол / Стимы** | Ibuprofen, Morphine, Propital, Zagustin |
| **Вода / Еда** | Water, EWR, Aquamari, MaxEnergy, MRE, Tarker, Slickers |
| **Одежда (верх / низ)** | USEC Aggressor TAC (`usec_upper_aggressor`), USEC PCS MultiCam (`usec_upper_pcsmulticam`), USEC BOSS Delta (`usec_upper_velocity`), usec_upper_velocity_multicam (`usec_upper_velocity_multicam`), usec_upper_CryeAC_Alpha_Green (`usec_upper_CryeAC_Alpha_Green`), usec_upper_tier3 (`usec_upper_tier3`), usec_upper_commando (`usec_upper_commando`), usec_upper_acu (`usec_upper_acu`) / usec_lower_CryeAC_Alpha_Green (`usec_lower_CryeAC_Alpha_Green`), USEC TACRES (`usec_lower_tacres`), USEC Defender (`usec_lower_velocity`), usec_lower_tier3 (`usec_lower_tier3`), usec_lower_commando (`usec_lower_commando`), usec_lower_UrbanResponder (`usec_lower_UrbanResponder`) |
| **Патроны** | `556x45NATO`: M855A1, M856A1, SOST; `762x51`: M61, M80, M62; `762x35`: AP, CBJ, M62; `68x51`: Hybrid, FMJ; `46x30`: AP SX, FMJ SX; `57x28`: SS190, L191; `1143x23ACP`: AP, FMJ; `9x19PARA`: PBP, AP 6.3, M882; `12g`: AP-20, Flechette |

## Разведка (`Recon`)

- **Отряд:** 1-2 чел. | **Карты:** bigmap, woods, shoreline, lighthouse, interchange, rezervbase, tarkovstreets, sandbox, sandbox_high (кроме factory4_day, factory4_night, laboratory, labyrinth)
- **Шансы:** глушитель `85%`, оптика `100%`, броня/плитник `85%`, шлем `45%`, наушники `100%`, запаска `90%`
- **БК, медицина и провизия:** маг. `3-4`, гранаты `1-2`, аптечка `1-1`, жгут `1-1`, бинт `1-1`, шина `1-1`, обезбол `1-1`, стимы `0-1`, вода `1-1`, еда `1-1`

### Фракция: `ANY` (смешанная снаряга)

| Слот | Пул |
|---|---|
| **Основное (база)** | SR-25, M1A, SVDS, RFB, VSS Vintorez, DVL-10, T-5000M, SV-98, M700 |
| **Основное (WTT опц.)** | SR-25, SVD, SVD, HK417, SV-98M |
| **Вторичное / Пистолеты** | MP7A1, MP7A2, MP9-N, SR-2M, PP-91-01 Kedr-B, MP5K-N, FN 5-7, SR-1MP, PL-15, PB, Glock 17, USP .45, M9A3 |
| **Бронеразгрузки (база)** | MMAC кл.4/14яч, Strandhogg кл.4/17яч, ANA M2 кл.4/18яч, TV-115 кл.3/13яч, MBSS кл.3/12яч, Banshee кл.4/16яч |
| **Бронеразгрузки (WTT опц.)** | JPC кл.5/24яч, FCPC V5 кл.5/14яч, TV-115 кл.3/13яч |
| **Бронежилеты (база)** | Trooper кл.4, THOR CRV кл.4, Kirasa-N кл.3, DRD кл.3, Kora-Kulon EMR кл.3 |
| **Бронежилеты (WTT опц.)** | - |
| **Разгрузки (под броник)** | CR MK2 (R)/18яч, 6Sh112 S-S/12яч, D3CRX/16яч, Thunderbolt/16яч, Khamelion/12яч, Micro Rig/8яч, M4 RSCR/6яч |
| **Шлемы (база)** | Caiman кл.3, Caiman кл.3, HJELM кл.3, LShZ кл.3, Tor-2 кл.3, FAST MT кл.4 |
| **Шлемы (WTT опц.)** | - |
| **Кепки / Панамы** | Boonie, Door Kicker, Chimera, LLCS, Fleece, BEAR, USEC |
| **Наушники** | ComTac VI, ComTac V, ComTac IV, Liberator, XCEL, Sordin, TEP-300, ComTac II |
| **Балаклавы** | CF, CF, MCTP, DPM D, Tiger, Momex, Smoke, Shemagh, Shemagh |
| **Рюкзаки** | Day Pack/20яч, Berkut/20яч, Pillbox/20яч, Takedown/24яч, RK-PT-25/25яч, T20/25яч, COMM 3/14яч |
| **Гранаты** | M18, RDG-2B, M7290, Zarya, RGD-5, M67 |
| **Аптечки / Жгуты / Бинты / Шины** | IFAK, AFAK, Salewa, CAT, CALOK-B, Bandage, Alu splint |
| **Обезбол / Стимы** | Ibuprofen, Vaseline, SJ6, Propital |
| **Вода / Еда** | Water, Aquamari, EWR, MRE, Iskra, Tarker, Slickers |
| **Одежда BEAR** | BEAR Ghost Marksman (`bear_upper_ghostmarksman`), top_bear_sumrak (`top_bear_sumrak`), BEAR Summer Field (`bear_upper_summerfield`), bear_upper_tiger (`bear_upper_tiger`) / bear_lower_sumrak (`bear_lower_sumrak`), bear_lower_srvv_surpat (`bear_lower_srvv_surpat`), BEAR Summerfield (`bear_lower_summerfield`), BEAR Gorka SSO (`bear_lower_gorkasso`) |
| **Одежда USEC** | USEC Woodland Infiltrator (`usec_upper_infiltrator`), usec_upper_chameleon_softshell (`usec_upper_chameleon_softshell`), usec_upper_carinthia_softshell (`usec_upper_carinthia_softshell`), USEC PCS MultiCam (`usec_upper_pcsmulticam`) / usec_lower_DeepRecon (`usec_lower_DeepRecon`), USEC Woodland Infiltrator (`usec_lower_infiltrator`), usec_lower_chameleon_softshell (`usec_lower_chameleon_softshell`), USEC Taclife Terrain (`usec_lower_taclifeterrain`) |
| **Патроны** | `762x54R`: SNB, BT, PS; `762x51`: M61, M80, M62; `86x70`: FMJ, AP; `9x39`: BP, SP-6, SPP; `46x30`: AP SX, FMJ SX; `57x28`: SS190, L191; `9x21`: 7N42, BT; `9x19PARA`: PBP, AP 6.3; `1143x23ACP`: AP, FMJ; `9x18PM`: PBM, PstM |

## Брошенные контрактники (`Stranded`)

- **Отряд:** 1-2 чел. | **Карты:** *
- **Шансы:** глушитель `15%`, оптика `45%`, броня/плитник `80%`, шлем `50%`, наушники `55%`, запаска `40%`
- **БК, медицина и провизия:** маг. `2-3`, гранаты `0-1`, аптечка `1-1`, жгут `0-1`, бинт `1-1`, шина `0-1`, обезбол `0-1`, стимы `0-0`, вода `0-1`, еда `0-1`

### Фракция: `ANY` (смешанная снаряга)

| Слот | Пул |
|---|---|
| **Основное (база)** | ADAR 2-15, OP-SKS, SKS, VPO-136 Vepr-KM, VPO-101 Vepr-Hunter, VPO-209, SVT-40, AK-74, AKS-74U, AKMS, AK-101, AUG A1, PP-19-01, MP5, UMP 45, UZI, PP-91 Kedr, MP-153, MP-155, M870, 590A1, Saiga-12K, M3 Super 90 |
| **Основное (WTT опц.)** | M16A1, M16A2, Auto-5 |
| **Вторичное / Пистолеты** | PM, TT, MP-443 Grach, P226R, M1911A1, Glock 17 |
| **Бронеразгрузки (база)** | 6B3TM-01 кл.4/12яч, 6B5-15 кл.4/10яч, 6B5-16 кл.3/10яч, TV-115 кл.3/13яч, MBSS кл.3/12яч, ANA M2 кл.4/18яч, MMAC кл.4/14яч |
| **Бронеразгрузки (WTT опц.)** | - |
| **Бронежилеты (база)** | PACA кл.2, Module-3M кл.2, 6B2 кл.2, Kirasa-N кл.3, Kora-Kulon кл.3, 6B23-1 EMR кл.3, Zhuk кл.3, MF-UN кл.3, DRD кл.3, 6B13 FL кл.4 |
| **Бронежилеты (WTT опц.)** | - |
| **Разгрузки (под броник)** | Tarzan/14яч, Umka/16яч, Triton/16яч, CSA/10яч, Type 56 Chicom/10яч, TV-106 + TV-109/10яч, Bank Robber/8яч, BlackRock/20яч, Zhuk/20яч |
| **Шлемы (база)** | SSh-68 кл.3, 6B47 кл.3, 6B47 EMR кл.3, Kiver-M кл.3, UNTAR кл.3, LShZ кл.3, TC-2001 кл.4 |
| **Шлемы (WTT опц.)** | - |
| **Кепки / Панамы** | Beanie, Fleece, Cap, BEAR, USEC, Ushanka, Bandana |
| **Наушники** | GSSh-01, M32, Razor, Tactical Sport |
| **Балаклавы** | CF, CF, Oak, Surpat, Tiger, Momex, Smoke, Balaclava, Shemagh, Shemagh, Half-mask |
| **Рюкзаки** | Pilgrim/35яч, Tri-Zip/30яч, Beta 2/30яч, T20/25яч, Berkut/20яч, ScavBP/20яч, MBSS/16яч, Duffle/12яч |
| **Гранаты** | RGD-5, VOG-17, M67 |
| **Аптечки / Жгуты / Бинты / Шины** | Car, AI-2, Salewa, Esmarch, Bandage, Bandage, Splint |
| **Обезбол / Стимы** | Analgin, Vaseline |
| **Вода / Еда** | Water, Kvass, Apple, TarCola, Tushonka, Crackers, Emelya, Sausage, Slickers |
| **Одежда BEAR** | BEAR contractor t-shirt (`bear_upper_contractortshirt`), bear_upper_telnik (`bear_upper_telnik`), bear_tshirt_termo (`bear_tshirt_termo`), BEAR Summer Field (`bear_upper_summerfield`), bear_top_borey (`bear_top_borey`) / bear_lower_oldschool (`bear_lower_oldschool`), BEAR Gorka Kobra (`bear_lower_gorkakobra`), BEAR Summerfield (`bear_lower_summerfield`), bear_lower_Windshirt_tan (`bear_lower_Windshirt_tan`) |
| **Одежда USEC** | usec_upper_hoody (`usec_upper_hoody`), USEC Softshell Flexion (`usec_upper_flexion`), USEC PCU Ironsight (`usec_upper_pcuironsight`), usec_top_beltstaff (`usec_top_beltstaff`) / USEC Ranger Jeans (`usec_lower_jeansranger`), USEC Gen.2 Khyber (`usec_lower_gen2khyber`), usec_lower_beltstaff (`usec_lower_beltstaff`), USEC Taclife Terrain (`usec_lower_taclifeterrain`) |
| **Патроны** | `545x39`: PP, PS, BT; `762x39`: PS, T-45M1, FMJ; `556x45NATO`: M855, SOST, FMJ; `762x51`: BCP FMJ, TCW SP, M80; `762x54R`: LPS, T-46M, FMJ; `366TKM`: EKO, FMJ, AP-M; `9x19PARA`: Pst, M882, AP 6.3; `1143x23ACP`: FMJ, Lasermatch; `762x25TT`: Pst, PT; `9x18PM`: PstM, BZhT; `12g`: Piranha, Flechette, FTX, Poleva-6u |

## Вольные профи (`LonePro`)

- **Отряд:** 1-1 чел. | **Карты:** *
- **Шансы:** глушитель `90%`, оптика `95%`, броня/плитник `100%`, шлем `90%`, наушники `100%`, запаска `70%`
- **БК, медицина и провизия:** маг. `4-5`, гранаты `2-3`, аптечка `1-2`, жгут `1-1`, бинт `1-1`, шина `1-1`, обезбол `1-1`, стимы `1-2`, вода `1-1`, еда `1-1`

### Фракция: `ANY` (смешанная снаряга)

| Слот | Пул |
|---|---|
| **Основное (база)** | AS VAL, VSS Vintorez, SR-3M, MCX .300 BLK, Mk47, RD-704, HK 416A5, M4A1, Model 1, MDR, X-17, SPEAR 6.8, AK-12, AK-545, SR-25, RSASS, G28, SVDS, MP7A2, P90, SR-2M, Vector .45ACP |
| **Основное (WTT опц.)** | AS VAL MOD.4, NL545 GP, AK-308, HK417, SR-25, KAC PDW, Masada, AN-94-K, A-545, EVO 3 |
| **Вторичное / Пистолеты** | FN 5-7 FDE, SR-1MP, PL-15, USP .45, Glock 19X, Glock 18C |
| **Бронеразгрузки (база)** | CPC MOD.1 кл.5/23яч, TacTec кл.5/18яч, TT MKIII кл.5/15яч, SD mod.2 кл.6/14яч, TT SK кл.6/8яч, AVS кл.4/23яч, Strandhogg кл.4/17яч, MMAC кл.4/14яч |
| **Бронеразгрузки (WTT опц.)** | LV-119 кл.5/28яч, JPC кл.5/24яч, FCPC V5 кл.5/14яч, Gladiator-S кл.5/22яч |
| **Бронежилеты (база)** | Slick кл.6, Slick кл.6, Hexgrid кл.6, HPC кл.5, Korund-VM кл.5, Trooper кл.4 |
| **Бронежилеты (WTT опц.)** | - |
| **Разгрузки (под броник)** | Thunderbolt/16яч, D3CRX/16яч, LBCR/18яч, CR MK2 (R)/18яч |
| **Шлемы (база)** | FAST MT кл.4, EXFIL кл.4, AirFrame кл.4, FLUX кл.4, BAC Bastion кл.4, DA Bastion кл.4, NeoSteel кл.4, ACHHC кл.4, Tor-2 кл.3 |
| **Шлемы (WTT опц.)** | AirFrame M-LOK кл.4, EXFIL кл.4, Titan Aramid кл.4 |
| **Кепки / Панамы** | - |
| **Наушники** | ComTac VI, ComTac V, ComTac IV, Liberator, XCEL, Sordin, TEP-300 |
| **Балаклавы** | CF, CF, Oak, MCTP, Tiger, Momex, Smoke |
| **Рюкзаки** | Day Pack/20яч, Dragon Egg MKII/25яч, T20/25яч, LBT-1476A/25яч, Takedown/24яч, F5 Switchblade/30яч, Tri-Zip/30яч |
| **Гранаты** | RGO, RGN, M67, V40, M7290 |
| **Аптечки / Жгуты / Бинты / Шины** | IFAK, AFAK, CALOK-B, CAT, Bandage, Alu splint |
| **Обезбол / Стимы** | Ibuprofen, Morphine, Vaseline, Propital, eTG-c, SJ6, Zagustin |
| **Вода / Еда** | Aquamari, Water, EWR, Hot Rod, MRE, Iskra, Tarker, Slickers |
| **Одежда BEAR** | BEAR Black Lynx (`bear_upper_blacklynx`), bear_upper_OPS_Windshirt_black (`bear_upper_OPS_Windshirt_black`), bear_upper_turtleneck_black (`bear_upper_turtleneck_black`), bear_upper_g99 (`bear_upper_g99`) / bear_lower_g99 (`bear_lower_g99`), bear_lower_triarius (`bear_lower_triarius`), bear_lower_tacliteTDU (`bear_lower_zaslon`), FSB Urban Tact (`bear_lower_fsburban`) |
| **Одежда USEC** | user_upper_NightPatrol (`user_upper_NightPatrol`), usec_upper_tier3 (`usec_upper_tier3`), usec_upper_CryeAC_Alpha_Green (`usec_upper_CryeAC_Alpha_Green`), USEC BOSS Delta (`usec_upper_velocity`) / usec_lower_tier3 (`usec_lower_tier3`), usec_lower_CryeAC_Alpha_Green (`usec_lower_CryeAC_Alpha_Green`), usec_lower_DeepRecon (`usec_lower_DeepRecon`), usec_lower_UrbanResponder (`usec_lower_UrbanResponder`) |
| **Патроны** | `545x39`: PPBS, BS, BP, 7N40; `762x39`: MAI AP, BP; `9x39`: BP, SP-6; `762x54R`: BS, SNB, BT; `556x45NATO`: SSA AP, M995, M855A1; `762x51`: M993, M80A1, M61; `762x35`: AP, CBJ; `68x51`: Hybrid; `46x30`: AP SX, FMJ SX; `57x28`: SS190; `9x21`: 7N42, BT; `9x19PARA`: PBP, AP 6.3; `1143x23ACP`: AP |

