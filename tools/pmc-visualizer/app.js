(() => {
  const MAP_NAMES = {
    factory4_day: "Завод (День)",
    factory4_night: "Завод (Ночь)",
    laboratory: "Лаборатория",
    labyrinth: "Лабиринт",
    bigmap: "Таможня",
    woods: "Лес",
    shoreline: "Берег",
    lighthouse: "Маяк",
    interchange: "Развязка",
    rezervbase: "Резерв",
    tarkovstreets: "Улицы Таркова",
    sandbox: "Эпицентр",
    sandbox_high: "Эпицентр (Высокий)"
  };

  // Helmets that physically block earpieces in EFT (High deafness / closed ear shell)
  const EAR_BLOCKING_HELMETS = new Set([
    "5aa7e276e5b5b000171d0647", // Altyn
    "6a82d9800e3db08b8b0af0eb", // Altyn WTT
    "5f60c74e3b85f6263c145586", // Rys-T
    "5ca20ee186f774799474abc2", // Vulkan-5
    "68a987a1609a5cb2120ebd2f", // Vulkan-5 Camo
    "5d6d3716a4b9361bc8618872", // LShZ-2DTM
    "5aa7e454e5b5b0214e506fa2", // ZSh-1-2M Olive
    "5aa7e4a4e5b5b000137b76f2", // ZSh-1-2M Black
    "5c091a4e0db834001d5addc8", // Maska-1SCh
    "5645bc214bdc2d363b8b4571", // Kiver-M
    "5aa7d193e5b5b000171d063f"  // SFERA-S
  ]);

  const SLOT_TITLES = {
    PrimaryWeapons: "Основное оружие",
    Sidearms: "Вторичное / Пистолет",
    Headwear: "Шлем / Головной убор",
    Headsets: "Активные наушники",
    FaceCovers: "Балаклава / Маска",
    ArmorVests: "Бронежилет",
    RigSlot: "Разгрузка / Плитник",
    Backpacks: "Рюкзак",
    Clothing: "Одежда (Верх и Низ)",
    Ammo: "Патроны по калибрам",
    Grenades: "Гранаты",
    Medkits: "Аптечки и медицина",
    Provisions: "Вода и еда (провизия)"
  };

  const state = {
    config: null,
    catalog: null,
    extra: null,
    itemsById: new Map(),
    clothingById: new Map(),
    catalogByCategory: {},
    selectedMap: "bigmap",
    selectedArchetypeMode: "AUTO",
    selectedFactionMode: "AUTO",
    includeWtt: true,
    squad: [],
    activeFighterIdx: 0,
    selectedSlot: "PrimaryWeapons",
    inspectorTab: "active", // active | catalog | chances
    searchQuery: "",
    sourceFilter: "ALL",
    dirty: false
  };

  const $ = (sel) => document.querySelector(sel);
  const $$ = (sel) => Array.from(document.querySelectorAll(sel));

  function randInt(min, max) {
    return Math.floor(Math.random() * (max - min + 1)) + min;
  }

  function pickRandom(arr) {
    if (!arr || arr.length === 0) return null;
    return arr[Math.floor(Math.random() * arr.length)];
  }

  function rollPercent(pct) {
    return Math.random() * 100 < (pct || 0);
  }

  function itemImageUrls(item) {
    if (!item || item.source !== "base") return [];
    const id = item.id;
    return [
      `/api/icon/${id}/512`,
      `/api/icon/${id}/grid-image`,
      `/api/icon/${id}/icon`
    ];
  }

  function makeImgElement(item, fallbackLabel) {
    const urls = itemImageUrls(item);
    if (urls.length === 0) {
      const box = document.createElement("div");
      box.className = "wtt-placeholder";
      box.innerHTML = `<strong>${escapeHtml(item ? item.short_en : fallbackLabel)}</strong><span>${escapeHtml(item ? item.source : "Мод")} · 3D-ассет в Unity bundle</span>`;
      return box;
    }
    const img = document.createElement("img");
    img.alt = item.short_en || item.id;
    img.loading = "lazy";
    let idx = 0;
    img.src = urls[0];
    img.onerror = () => {
      idx += 1;
      if (idx < urls.length) {
        img.src = urls[idx];
      } else {
        const box = document.createElement("div");
        box.className = "wtt-placeholder";
        box.innerHTML = `<strong>${escapeHtml(item.short_en)}</strong><span>Иконка недоступна</span>`;
        img.replaceWith(box);
      }
    };
    return img;
  }

  function escapeHtml(s) {
    return String(s ?? "")
      .replace(/&/g, "&amp;")
      .replace(/</g, "&lt;")
      .replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;");
  }

  function showToast(msg) {
    const el = $("#toast");
    el.textContent = msg;
    el.hidden = false;
    clearTimeout(showToast._t);
    showToast._t = setTimeout(() => { el.hidden = true; }, 3200);
  }

  function setDirty(isDirty) {
    state.dirty = isDirty;
    const badge = $("#dirtyBadge");
    if (isDirty) {
      badge.textContent = "Есть несохранённые правки";
      badge.className = "badge badge-dirty";
    } else {
      badge.textContent = "Синхронизировано";
      badge.className = "badge badge-ok";
    }
  }

  function buildIndexes() {
    state.itemsById.clear();
    state.clothingById.clear();

    const allWeapons = [];
    for (const [wcat, list] of Object.entries(state.catalog.weapons)) {
      for (const item of list) {
        const rec = { ...item, _kind: "weapon", _weaponClass: wcat };
        state.itemsById.set(item.id, rec);
        allWeapons.push(rec);
      }
    }

    const gearKeys = [
      "armored_rigs", "unarmored_rigs", "armor_vests",
      "helmets", "headwear_non_armor", "headsets", "backpacks"
    ];
    for (const k of gearKeys) {
      for (const item of state.catalog[k]) {
        state.itemsById.set(item.id, { ...item, _kind: k });
      }
    }

    for (const item of state.extra.facecovers) {
      state.itemsById.set(item.id, { ...item, source: "base", _kind: "facecovers" });
    }
    for (const item of state.extra.headwear_non_armor) {
      if (!state.itemsById.has(item.id)) {
        state.itemsById.set(item.id, { ...item, source: "base", _kind: "headwear_non_armor" });
      }
    }
    for (const item of state.extra.meds) {
      state.itemsById.set(item.id, { ...item, source: "base", _kind: "meds" });
    }
    for (const item of state.extra.grenades) {
      state.itemsById.set(item.id, { ...item, source: "base", _kind: "grenades" });
    }
    for (const item of (state.extra.food || [])) {
      state.itemsById.set(item.id, { ...item, source: "base", _kind: "food" });
    }
    for (const item of (state.extra.drinks || [])) {
      state.itemsById.set(item.id, { ...item, source: "base", _kind: "drinks" });
    }
    for (const [cal, list] of Object.entries(state.extra.ammo)) {
      for (const item of list) {
        state.itemsById.set(item.id, { ...item, caliber: cal, source: "base", _kind: "ammo" });
      }
    }

    for (const [slot, list] of Object.entries(state.extra.clothing)) {
      for (const item of list) {
        state.clothingById.set(item.id, { ...item, _slot: slot });
      }
    }

    state.catalogByCategory = {
      PrimaryWeapons: allWeapons.filter((w) => w._weaponClass !== "Pistol" && w._weaponClass !== "Revolver" && w._weaponClass !== "GrenadeLauncher"),
      Sidearms: allWeapons.filter((w) => w._weaponClass === "Pistol" || w._weaponClass === "Revolver" || w._weaponClass === "SMG"),
      ArmoredRigs: state.catalog.armored_rigs.map((x) => state.itemsById.get(x.id)),
      UnarmoredRigs: state.catalog.unarmored_rigs.map((x) => state.itemsById.get(x.id)),
      ArmorVests: state.catalog.armor_vests.map((x) => state.itemsById.get(x.id)),
      Helmets: state.catalog.helmets.map((x) => state.itemsById.get(x.id)),
      NonArmorHeadwear: state.extra.headwear_non_armor.map((x) => state.itemsById.get(x.id)),
      Headsets: state.catalog.headsets.map((x) => state.itemsById.get(x.id)),
      FaceCovers: state.extra.facecovers.map((x) => state.itemsById.get(x.id)),
      Backpacks: state.catalog.backpacks.map((x) => state.itemsById.get(x.id)),
      Grenades: state.extra.grenades.map((x) => state.itemsById.get(x.id)),
      Medkits: state.extra.meds.map((x) => state.itemsById.get(x.id)),
      Provisions: [...(state.extra.drinks || []), ...(state.extra.food || [])].map((x) => state.itemsById.get(x.id))
    };
  }

  function getFactionBlock(archetypeKey, faction) {
    const arch = state.config.Archetypes[archetypeKey];
    if (arch.Factions[faction]) return { key: faction, block: arch.Factions[faction] };
    return { key: "ANY", block: arch.Factions.ANY };
  }

  function getPoolWithOptional(block, baseKey, wttKey) {
    const base = Array.isArray(block[baseKey]) ? block[baseKey] : [];
    const wtt = (state.includeWtt && wttKey && Array.isArray(block[wttKey])) ? block[wttKey] : [];
    return [...base, ...wtt];
  }

  function rollArchetypeForMap(mapId) {
    if (state.selectedArchetypeMode !== "AUTO") {
      return { key: state.selectedArchetypeMode, reason: `Выбран вручную (${state.selectedArchetypeMode})` };
    }
    const weights = state.config.ArchetypeSpawnWeightsByMap[mapId] || { Assault: 35, Recon: 15, Stranded: 30, LonePro: 20 };
    const entries = Object.entries(weights).filter(([, w]) => w > 0);
    const total = entries.reduce((acc, [, w]) => acc + w, 0);
    let r = Math.random() * total;
    for (const [k, w] of entries) {
      r -= w;
      if (r <= 0) {
        return { key: k, reason: `Карта ${MAP_NAMES[mapId] || mapId}: вес ${w}/${total} (${Math.round(w / total * 100)}%)` };
      }
    }
    return { key: entries[0][0], reason: "Fallback" };
  }

  function generateFighter(archetypeKey, faction, roleInSquad, mapRollReason) {
    const arch = state.config.Archetypes[archetypeKey];
    const { key: facKey, block } = getFactionBlock(archetypeKey, faction);
    const log = [];
    log.push(`<strong>Архетип:</strong> ${arch.DisplayName} (${mapRollReason})`);
    log.push(`<strong>Фракция:</strong> ${faction} → пул <code>${facKey}</code>${block.StrictFactionGear ? " (строго своя снаряга)" : " (смешанная)"}`);

    // 1. Primary weapon + ammo + attachments
    const primaryPool = getPoolWithOptional(block, "PrimaryWeapons", "OptionalWttPrimaryWeapons");
    const primaryId = pickRandom(primaryPool);
    const primary = primaryId ? state.itemsById.get(primaryId) : null;
    const hasSuppressor = rollPercent(arch.SuppressorChancePercent);
    const hasOptic = rollPercent(arch.OpticChancePercent);
    const hasTactical = rollPercent(arch.TacticalDeviceChancePercent);

    let primaryAmmo = null;
    if (primary && block.Ammo && block.Ammo[primary.caliber]) {
      const ammoId = pickRandom(block.Ammo[primary.caliber]);
      primaryAmmo = state.itemsById.get(ammoId) || null;
    } else if (primary && state.extra.ammo[primary.caliber]) {
      primaryAmmo = state.extra.ammo[primary.caliber][0] || null;
    }
    log.push(`<strong>Оружие:</strong> ${primary ? primary.short_en : "—"} (${primary?.caliber?.replace("Caliber", "") || "?"}) · патрон ${primaryAmmo ? primaryAmmo.short_en : "штатный"} · глушитель ${hasSuppressor ? "ДА" : "нет"} (${arch.SuppressorChancePercent}%)`);

    // 2. Sidearm / Secondary SMG
    let sidearm = null;
    let sidearmIsSmg = false;
    if (rollPercent(arch.SidearmChancePercent)) {
      if (block.SecondarySmgs && block.SecondarySmgs.length > 0 && rollPercent(arch.SecondarySmgInsteadOfPistolChancePercent)) {
        sidearm = state.itemsById.get(pickRandom(block.SecondarySmgs));
        sidearmIsSmg = true;
      } else {
        const sp = getPoolWithOptional(block, "Sidearms", "OptionalWttSidearms");
        sidearm = state.itemsById.get(pickRandom(sp));
      }
    }

    // 3. Armor Vest vs Armored Rig vs Unarmored Rig
    let armorVest = null;
    let rig = null;
    let rigMode = "unarmored"; // armored | unarmored
    const wearsProtection = rollPercent(arch.ArmorOrArmoredRigChancePercent);
    if (wearsProtection) {
      const useArmoredRig = rollPercent(arch.ArmoredRigVsVestRatioPercent);
      if (useArmoredRig) {
        const arPool = getPoolWithOptional(block, "ArmoredRigs", "OptionalWttArmoredRigs");
        rig = state.itemsById.get(pickRandom(arPool));
        rigMode = "armored";
        log.push(`<strong>Защита:</strong> бронеразгрузка (${arch.ArmoredRigVsVestRatioPercent}% шанс) → ${rig ? rig.short_en : "—"} (кл.${rig?.armor_class || "?"}, ${rig?.cells || 0} яч.)`);
      } else {
        const avPool = getPoolWithOptional(block, "ArmorVests", "OptionalWttArmorVests");
        const urPool = getPoolWithOptional(block, "UnarmoredRigs", "OptionalWttUnarmoredRigs");
        armorVest = state.itemsById.get(pickRandom(avPool));
        rig = state.itemsById.get(pickRandom(urPool));
        rigMode = "unarmored";
        log.push(`<strong>Защита:</strong> броник + разгрузка → ${armorVest?.short_en || "—"} (кл.${armorVest?.armor_class || "?"}) + ${rig?.short_en || "—"} (${rig?.cells || 0} яч.)`);
      }
    } else {
      const urPool = getPoolWithOptional(block, "UnarmoredRigs", "OptionalWttUnarmoredRigs");
      rig = state.itemsById.get(pickRandom(urPool));
      log.push(`<strong>Защита:</strong> без брони (шанс ${100 - arch.ArmorOrArmoredRigChancePercent}%) → только разгрузка ${rig?.short_en || "—"}`);
    }

    // 4. Headwear (Helmet vs Non-Armor Boonie/Cap)
    let headwear = null;
    let headwearKind = "none";
    const hRoll = Math.random() * 100;
    const hPct = arch.HelmetChancePercent || 0;
    const nonArmPct = arch.NonArmorHeadwearChancePercent || 0;
    if (hRoll < hPct) {
      const hPool = getPoolWithOptional(block, "Helmets", "OptionalWttHelmets");
      headwear = state.itemsById.get(pickRandom(hPool));
      headwearKind = "helmet";
    } else if (block.NonArmorHeadwear && block.NonArmorHeadwear.length > 0 && hRoll < hPct + nonArmPct) {
      headwear = state.itemsById.get(pickRandom(block.NonArmorHeadwear));
      headwearKind = "cap";
    }

    // 5. Headset (respect EFT closed-helmet ear blocking!)
    let headset = null;
    let headsetBlockedByHelmet = false;
    if (headwear && EAR_BLOCKING_HELMETS.has(headwear.id)) {
      headsetBlockedByHelmet = true;
      log.push(`<strong>Наушники:</strong> заблокированы шлемом ${headwear.short_en} (как в EFT)`);
    } else if (rollPercent(arch.HeadsetChancePercent)) {
      const hsPool = getPoolWithOptional(block, "Headsets", "OptionalWttHeadsets");
      headset = state.itemsById.get(pickRandom(hsPool));
      log.push(`<strong>Наушники:</strong> ${headset ? headset.short_en : "—"} (${arch.HeadsetChancePercent}%)`);
    }

    // 6. FaceCover & Backpack
    const faceCover = rollPercent(arch.FaceCoverChancePercent) ? state.itemsById.get(pickRandom(block.FaceCovers)) : null;
    const backpack = rollPercent(arch.BackpackChancePercent)
      ? state.itemsById.get(pickRandom(getPoolWithOptional(block, "Backpacks", "OptionalWttBackpacks")))
      : null;

    // 7. Clothing (faction-matched)
    const bodyPool = block.ClothingBody || (faction === "BEAR" ? block.ClothingBodyBear : block.ClothingBodyUsec) || [];
    const feetPool = block.ClothingFeet || (faction === "BEAR" ? block.ClothingFeetBear : block.ClothingFeetUsec) || [];
    const clothingBody = state.clothingById.get(pickRandom(bodyPool)) || null;
    const clothingFeet = state.clothingById.get(pickRandom(feetPool)) || null;

    // 8. Mags, Grenades, Meds, Drugs, Stims
    const gen = arch.Generation;
    const primaryMags = randInt(gen.PrimaryMagazines.Min, gen.PrimaryMagazines.Max);
    const secondaryMags = sidearm ? randInt(gen.SecondaryMagazines.Min, gen.SecondaryMagazines.Max) : 0;

    const grenadeCount = randInt(gen.Grenades.Min, gen.Grenades.Max);
    const grenades = [];
    for (let i = 0; i < grenadeCount; i += 1) {
      const g = state.itemsById.get(pickRandom(block.Grenades));
      if (g) grenades.push(g);
    }

    const meds = [];
    const rollPool = (poolKey, genKey) => {
      const mm = gen[genKey];
      const pool = block[poolKey];
      if (!mm || !pool || pool.length === 0) return [];
      const n = randInt(mm.Min, mm.Max);
      const out = [];
      for (let i = 0; i < n; i += 1) {
        const it = state.itemsById.get(pickRandom(pool));
        if (it) out.push(it);
      }
      return out;
    };
    meds.push(
      ...rollPool("Medkits", "Medkits"),
      ...rollPool("Tourniquets", "Tourniquets"),
      ...rollPool("Bandages", "Bandages"),
      ...rollPool("Splints", "Splints"),
      ...rollPool("Drugs", "Drugs"),
      ...rollPool("Stims", "Stims")
    );
    const provisions = [
      ...rollPool("Drinks", "Drinks"),
      ...rollPool("Food", "Food")
    ];

    log.push(`<strong>БК и медицина:</strong> ${primaryMags} зап. маг., ${grenades.length} гран., ${meds.length} мед., ${provisions.length} еда/вода (лут в карманах отключён, уровень не влияет)`);

    return {
      archetypeKey,
      archetypeName: arch.DisplayName,
      faction,
      factionPoolKey: facKey,
      roleInSquad,
      primary,
      primaryAmmo,
      hasSuppressor,
      hasOptic,
      hasTactical,
      primaryMags,
      sidearm,
      sidearmIsSmg,
      secondaryMags,
      armorVest,
      rig,
      rigMode,
      headwear,
      headwearKind,
      headset,
      headsetBlockedByHelmet,
      faceCover,
      backpack,
      clothingBody,
      clothingFeet,
      grenades,
      meds,
      provisions,
      log
    };
  }

  function generateSquad() {
    const rolled = rollArchetypeForMap(state.selectedMap);
    const arch = state.config.Archetypes[rolled.key];
    const faction = state.selectedFactionMode === "AUTO"
      ? (Math.random() < 0.5 ? "BEAR" : "USEC")
      : state.selectedFactionMode;
    const size = randInt(arch.SquadSizeMin, arch.SquadSizeMax);

    const squad = [];
    for (let i = 0; i < size; i += 1) {
      const roleLabel = size === 1 ? "Одиночка" : (i === 0 ? "Лидер" : `Боец ${i + 1}`);
      squad.push(generateFighter(rolled.key, faction, roleLabel, rolled.reason));
    }
    state.squad = squad;
    state.activeFighterIdx = 0;
    renderAll();
  }

  function rerollCurrentFighter() {
    const cur = state.squad[state.activeFighterIdx];
    if (!cur) return generateSquad();
    state.squad[state.activeFighterIdx] = generateFighter(
      cur.archetypeKey,
      cur.faction,
      cur.roleInSquad,
      "Перегенерация бойца в группе"
    );
    renderAll();
  }

  function renderMapControls() {
    const sel = $("#selectMap");
    sel.innerHTML = "";
    for (const mapId of Object.keys(state.config.ArchetypeSpawnWeightsByMap)) {
      const opt = document.createElement("option");
      opt.value = mapId;
      opt.textContent = `${MAP_NAMES[mapId] || mapId} (${mapId})`;
      if (mapId === state.selectedMap) opt.selected = true;
      sel.appendChild(opt);
    }

    const weights = state.config.ArchetypeSpawnWeightsByMap[state.selectedMap] || {};
    const total = Object.values(weights).reduce((a, b) => a + b, 0) || 1;
    const wrap = $("#mapWeights");
    wrap.innerHTML = "";
    for (const [k, w] of Object.entries(weights)) {
      const pct = Math.round((w / total) * 100);
      const name = state.config.Archetypes[k]?.DisplayName || k;
      const row = document.createElement("div");
      row.className = `weight-row ${w === 0 ? "is-zero" : ""}`;
      row.innerHTML = `
        <span>${escapeHtml(name)}</span>
        <span style="text-align:right;font-variant-numeric:tabular-nums">${w === 0 ? "0% (запрет)" : pct + "%"}</span>
        <div class="weight-bar-bg"><div class="weight-bar-fill" style="width:${pct}%"></div></div>
      `;
      wrap.appendChild(row);
    }
  }

  function renderSlot(slotName, contentHtml, visualEl, tags, footTitle, footSub) {
    const el = document.querySelector(`.eft-slot[data-slot="${slotName}"]`);
    if (!el) return;
    el.classList.toggle("selected", state.selectedSlot === slotName);
    el.innerHTML = "";

    const head = document.createElement("div");
    head.className = "slot-head";
    head.innerHTML = `<span class="slot-label">${escapeHtml(SLOT_TITLES[slotName] || slotName)}</span>`;
    const tagWrap = document.createElement("div");
    tagWrap.className = "slot-tags";
    for (const t of tags) {
      const sp = document.createElement("span");
      sp.className = `slot-tag ${t.cls || ""}`;
      sp.textContent = t.text;
      tagWrap.appendChild(sp);
    }
    head.appendChild(tagWrap);
    el.appendChild(head);

    const vis = document.createElement("div");
    vis.className = "slot-visual";
    if (visualEl) {
      vis.appendChild(visualEl);
    } else if (contentHtml) {
      vis.innerHTML = contentHtml;
    }
    el.appendChild(vis);

    const foot = document.createElement("div");
    foot.className = "slot-foot";
    foot.innerHTML = `
      <span class="slot-name" title="${escapeHtml(footTitle)}">${escapeHtml(footTitle)}</span>
      <span class="slot-sub">${escapeHtml(footSub || "")}</span>
    `;
    el.appendChild(foot);
  }

  function renderFighterSheet() {
    const f = state.squad[state.activeFighterIdx];
    if (!f) return;

    // Squad tabs
    const tabs = $("#squadTabs");
    tabs.innerHTML = "";
    state.squad.forEach((member, idx) => {
      const btn = document.createElement("button");
      btn.type = "button";
      btn.className = `squad-tab ${idx === state.activeFighterIdx ? "active" : ""}`;
      btn.innerHTML = `<span>${escapeHtml(member.roleInSquad)}</span><span class="slot-tag">${escapeHtml(member.primary?.short_en || "—")}</span>`;
      btn.onclick = () => {
        state.activeFighterIdx = idx;
        renderAll();
      };
      tabs.appendChild(btn);
    });
    $("#squadMeta").textContent = `Размер отряда: ${state.squad.length} · Карта: ${MAP_NAMES[state.selectedMap] || state.selectedMap}`;

    // Banner
    const armorCls = f.rigMode === "armored"
      ? (f.rig?.armor_class || 0)
      : (f.armorVest?.armor_class || 0);
    const totalCells = (f.rig?.cells || 0) + (f.backpack?.cells || 0);
    $("#fighterBanner").innerHTML = `
      <div class="fighter-id">
        <span class="badge ${f.faction === "BEAR" ? "badge-bear" : "badge-usec"}">${f.faction}</span>
        <span class="fighter-title">${escapeHtml(f.archetypeName)}</span>
        <span class="badge">${escapeHtml(f.roleInSquad)}</span>
      </div>
      <div class="fighter-stats">
        <span>Броня: <b>кл.${armorCls}</b></span>
        <span>Шлем: <b>${f.headwearKind === "helmet" ? "кл." + (f.headwear?.armor_class || 0) : "нет"}</b></span>
        <span>Место: <b>${totalCells} яч.</b></span>
        <span>Магазины: <b>${f.primaryMags}</b></span>
        <span>Гранаты: <b>${f.grenades.length}</b></span>
      </div>
    `;

    // Headwear
    const hwTags = [];
    if (f.headwear) {
      if (f.headwearKind === "helmet") hwTags.push({ text: `кл.${f.headwear.armor_class}`, cls: "tag-accent" });
      if (f.headwear.source !== "base") hwTags.push({ text: "WTT", cls: "tag-wtt" });
    }
    renderSlot(
      "Headwear",
      f.headwear ? null : `<div class="slot-empty">Без головного убора</div>`,
      f.headwear ? makeImgElement(f.headwear, "Шлем") : null,
      hwTags,
      f.headwear ? f.headwear.short_en : "Пусто",
      f.headwear ? (f.headwearKind === "helmet" ? f.headwear.deaf || "Шлем" : "Кепка/Панама") : ""
    );

    // Headset
    const hsTags = [];
    if (f.headset && f.headset.source !== "base") hsTags.push({ text: "WTT", cls: "tag-wtt" });
    if (f.headsetBlockedByHelmet) hsTags.push({ text: "Блок шлемом", cls: "tag-warn" });
    renderSlot(
      "Headsets",
      f.headset ? null : `<div class="slot-empty">${f.headsetBlockedByHelmet ? "Закрытый шлем блокирует уши" : "Без наушников"}</div>`,
      f.headset ? makeImgElement(f.headset, "Наушники") : null,
      hsTags,
      f.headset ? f.headset.short_en : "Нет",
      f.headset ? "Активки" : ""
    );

    // FaceCover
    renderSlot(
      "FaceCovers",
      f.faceCover ? null : `<div class="slot-empty">Открытое лицо</div>`,
      f.faceCover ? makeImgElement(f.faceCover, "Маска") : null,
      f.faceCover ? [{ text: "Ткань (кл.0)" }] : [],
      f.faceCover ? f.faceCover.short_en : "Нет",
      f.faceCover ? "Балаклава" : ""
    );

    // Clothing
    const clothHtml = `
      <div class="clothing-visual">
        <div class="clothing-piece">
          <small>Верх (${f.faction})</small>
          <strong>${escapeHtml(f.clothingBody ? f.clothingBody.name_en : "Штатный")}</strong>
        </div>
        <div class="clothing-piece">
          <small>Низ (${f.faction})</small>
          <strong>${escapeHtml(f.clothingFeet ? f.clothingFeet.name_en : "Штатный")}</strong>
        </div>
      </div>
    `;
    renderSlot("Clothing", clothHtml, null, [{ text: f.faction, cls: "tag-accent" }], "Форма отряда", "Appearance");

    // Armor Vest
    if (f.rigMode === "armored") {
      renderSlot(
        "ArmorVests",
        `<div class="slot-empty">Занято бронеразгрузкой<br/><b>${escapeHtml(f.rig?.short_en || "")}</b></div>`,
        null,
        [{ text: "Плитник" }],
        "Встроенная броня",
        "Слот закрыт"
      );
    } else {
      const avTags = [];
      if (f.armorVest) {
        avTags.push({ text: `кл.${f.armorVest.armor_class}`, cls: "tag-accent" });
        if (f.armorVest.source !== "base") avTags.push({ text: "WTT", cls: "tag-wtt" });
      }
      renderSlot(
        "ArmorVests",
        f.armorVest ? null : `<div class="slot-empty">Без бронежилета</div>`,
        f.armorVest ? makeImgElement(f.armorVest, "Броник") : null,
        avTags,
        f.armorVest ? f.armorVest.short_en : "Нет",
        f.armorVest ? `${f.armorVest.plate_slots || 0} зон плит` : ""
      );
    }

    // Rig (Armored or Unarmored)
    const rigTags = [];
    if (f.rig) {
      if (f.rigMode === "armored") rigTags.push({ text: `Броне кл.${f.rig.armor_class}`, cls: "tag-accent" });
      rigTags.push({ text: `${f.rig.cells || 0} яч.` });
      if (f.rig.source !== "base") rigTags.push({ text: "WTT", cls: "tag-wtt" });
    }
    renderSlot(
      "RigSlot",
      f.rig ? null : `<div class="slot-empty">Нет разгрузки</div>`,
      f.rig ? makeImgElement(f.rig, "Разгрузка") : null,
      rigTags,
      f.rig ? f.rig.short_en : "Нет",
      f.rigMode === "armored" ? "Бронеразгрузка" : "Обычная разгрузка"
    );

    // Backpack
    const bpTags = [];
    if (f.backpack) {
      bpTags.push({ text: `${f.backpack.cells || 0} яч.`, cls: "tag-accent" });
      if (f.backpack.source !== "base") bpTags.push({ text: "WTT", cls: "tag-wtt" });
    }
    renderSlot(
      "Backpacks",
      f.backpack ? null : `<div class="slot-empty">Без рюкзака</div>`,
      f.backpack ? makeImgElement(f.backpack, "Рюкзак") : null,
      bpTags,
      f.backpack ? f.backpack.short_en : "Нет",
      f.backpack ? f.backpack.name_ru : ""
    );

    // Primary Weapon
    const pwTags = [];
    if (f.primary) {
      pwTags.push({ text: (f.primary.caliber || "").replace("Caliber", ""), cls: "tag-accent" });
      if (f.hasSuppressor) pwTags.push({ text: "Глушитель" });
      if (f.hasOptic) pwTags.push({ text: "Оптика" });
      if (f.hasTactical) pwTags.push({ text: "ЛЦУ/Фонарь" });
      if (f.primary.source !== "base") pwTags.push({ text: "WTT", cls: "tag-wtt" });
    }
    renderSlot(
      "PrimaryWeapons",
      f.primary ? null : `<div class="slot-empty">Нет оружия</div>`,
      f.primary ? makeImgElement(f.primary, "Ствол") : null,
      pwTags,
      f.primary ? `${f.primary.short_en} (${f.primary.name_ru})` : "Нет",
      f.primaryAmmo ? `Патрон: ${f.primaryAmmo.short_en} (проб.${f.primaryAmmo.pen})` : ""
    );

    // Sidearm
    const saTags = [];
    if (f.sidearm) {
      saTags.push({ text: f.sidearmIsSmg ? "ПП-запаска" : "Пистолет", cls: "tag-accent" });
      saTags.push({ text: (f.sidearm.caliber || "").replace("Caliber", "") });
      if (f.sidearm.source !== "base") saTags.push({ text: "WTT", cls: "tag-wtt" });
    }
    renderSlot(
      "Sidearms",
      f.sidearm ? null : `<div class="slot-empty">Без вторичного оружия</div>`,
      f.sidearm ? makeImgElement(f.sidearm, "Запаска") : null,
      saTags,
      f.sidearm ? f.sidearm.short_en : "Нет",
      f.sidearm ? `${f.secondaryMags} зап. маг.` : ""
    );

    // Consumables cards
    renderConsumables(f);

    // Roll log
    const logEl = $("#rollLog");
    logEl.innerHTML = f.log.map((line) => `<li>${line}</li>`).join("");
  }

  function makeMiniChip(item, countText) {
    const chip = document.createElement("div");
    chip.className = "mini-item";
    if (item && item.source === "base") {
      const img = document.createElement("img");
      img.src = `/api/icon/${item.id}/icon`;
      img.alt = item.short_en;
      img.onerror = () => img.remove();
      chip.appendChild(img);
    }
    const label = document.createElement("span");
    label.innerHTML = `${escapeHtml(item ? item.short_en : "—")}${countText ? ` <b>${escapeHtml(countText)}</b>` : ""}`;
    chip.appendChild(label);
    return chip;
  }

  function renderConsumables(f) {
    // Ammo
    const cAmmo = $("#cardAmmo");
    cAmmo.classList.toggle("selected", state.selectedSlot === "Ammo");
    cAmmo.innerHTML = `<div class="consumable-head"><span>Патроны и магазины</span><b>${f.primaryMags} осн. маг. ${f.secondaryMags ? `+ ${f.secondaryMags} зап.` : ""}</b></div>`;
    const aRow = document.createElement("div");
    aRow.className = "mini-items";
    if (f.primaryAmmo) {
      aRow.appendChild(makeMiniChip(f.primaryAmmo, `проб.${f.primaryAmmo.pen} / ур.${f.primaryAmmo.dmg}`));
    }
    cAmmo.appendChild(aRow);

    // Grenades
    const cGren = $("#cardGrenades");
    cGren.classList.toggle("selected", state.selectedSlot === "Grenades");
    cGren.innerHTML = `<div class="consumable-head"><span>Гранаты</span><b>${f.grenades.length} шт.</b></div>`;
    const gRow = document.createElement("div");
    gRow.className = "mini-items";
    if (f.grenades.length === 0) {
      gRow.innerHTML = `<span class="hint" style="margin:0">Без гранат</span>`;
    } else {
      const grouped = groupById(f.grenades);
      for (const { item, count } of grouped) {
        gRow.appendChild(makeMiniChip(item, `×${count}`));
      }
    }
    cGren.appendChild(gRow);

    // Meds
    const cMed = $("#cardMeds");
    cMed.classList.toggle("selected", state.selectedSlot === "Medkits");
    cMed.innerHTML = `<div class="consumable-head"><span>Аптечка, жгут, бинт, шина, обезбол, стимы</span><b>${f.meds.length} шт.</b></div>`;
    const mRow = document.createElement("div");
    mRow.className = "mini-items";
    for (const { item, count } of groupById(f.meds)) {
      mRow.appendChild(makeMiniChip(item, count > 1 ? `×${count}` : ""));
    }
    cMed.appendChild(mRow);

    // Provisions (Food & Drinks)
    const cProv = $("#cardProvisions");
    if (cProv) {
      cProv.classList.toggle("selected", state.selectedSlot === "Provisions");
      cProv.innerHTML = `<div class="consumable-head"><span>Вода и еда (без постороннего лута)</span><b>${(f.provisions || []).length} шт.</b></div>`;
      const pRow = document.createElement("div");
      pRow.className = "mini-items";
      if (!f.provisions || f.provisions.length === 0) {
        pRow.innerHTML = `<span class="hint" style="margin:0">Без провизии</span>`;
      } else {
        for (const { item, count } of groupById(f.provisions)) {
          pRow.appendChild(makeMiniChip(item, count > 1 ? `×${count}` : ""));
        }
      }
      cProv.appendChild(pRow);
    }
  }

  function groupById(list) {
    const map = new Map();
    for (const item of list) {
      const cur = map.get(item.id);
      if (cur) cur.count += 1;
      else map.set(item.id, { item, count: 1 });
    }
    return Array.from(map.values());
  }

  // Resolve exact editable arrays for the currently selected slot
  function resolveEditablePool(f) {
    const arch = state.config.Archetypes[f.archetypeKey];
    const block = arch.Factions[f.factionPoolKey];
    const slot = state.selectedSlot;

    if (slot === "PrimaryWeapons") {
      return { baseKey: "PrimaryWeapons", wttKey: "OptionalWttPrimaryWeapons", catalogKey: "PrimaryWeapons", block, arch };
    }
    if (slot === "Sidearms") {
      return { baseKey: "Sidearms", wttKey: "OptionalWttSidearms", catalogKey: "Sidearms", block, arch };
    }
    if (slot === "ArmorVests") {
      return { baseKey: "ArmorVests", wttKey: "OptionalWttArmorVests", catalogKey: "ArmorVests", block, arch };
    }
    if (slot === "RigSlot") {
      if (f.rigMode === "armored") {
        return { baseKey: "ArmoredRigs", wttKey: "OptionalWttArmoredRigs", catalogKey: "ArmoredRigs", block, arch };
      }
      return { baseKey: "UnarmoredRigs", wttKey: "OptionalWttUnarmoredRigs", catalogKey: "UnarmoredRigs", block, arch };
    }
    if (slot === "Headwear") {
      if (f.headwearKind === "cap" && Array.isArray(block.NonArmorHeadwear)) {
        return { baseKey: "NonArmorHeadwear", wttKey: null, catalogKey: "NonArmorHeadwear", block, arch };
      }
      return { baseKey: "Helmets", wttKey: "OptionalWttHelmets", catalogKey: "Helmets", block, arch };
    }
    if (slot === "Headsets") {
      return { baseKey: "Headsets", wttKey: "OptionalWttHeadsets", catalogKey: "Headsets", block, arch };
    }
    if (slot === "FaceCovers") {
      return { baseKey: "FaceCovers", wttKey: null, catalogKey: "FaceCovers", block, arch };
    }
    if (slot === "Backpacks") {
      return { baseKey: "Backpacks", wttKey: "OptionalWttBackpacks", catalogKey: "Backpacks", block, arch };
    }
    if (slot === "Grenades") {
      return { baseKey: "Grenades", wttKey: null, catalogKey: "Grenades", block, arch };
    }
    if (slot === "Medkits") {
      return { baseKey: "Medkits", wttKey: null, catalogKey: "Medkits", block, arch };
    }
    if (slot === "Provisions") {
      return { baseKey: "Food", wttKey: "Drinks", catalogKey: "Provisions", block, arch };
    }
    return { baseKey: null, wttKey: null, catalogKey: null, block, arch };
  }

  function renderInspector() {
    const f = state.squad[state.activeFighterIdx];
    if (!f) return;

    const slot = state.selectedSlot;
    const arch = state.config.Archetypes[f.archetypeKey];
    const block = arch.Factions[f.factionPoolKey];
    const resolved = resolveEditablePool(f);

    $("#inspectorTitle").textContent = SLOT_TITLES[slot] || slot;
    $("#inspectorSub").textContent = `${arch.DisplayName} · пул ${f.factionPoolKey}`;

    $("#tabActivePool").classList.toggle("active", state.inspectorTab === "active");
    $("#tabAllCatalog").classList.toggle("active", state.inspectorTab === "catalog");
    $("#tabChances").classList.toggle("active", state.inspectorTab === "chances");

    const showSearch = state.inspectorTab !== "chances" && slot !== "Clothing" && slot !== "Ammo";
    $("#inspectorSearchWrap").style.display = showSearch ? "grid" : "none";

    const body = $("#inspectorBody");
    body.innerHTML = "";

    if (state.inspectorTab === "chances") {
      $("#inspectorCount").textContent = "Настройки";
      renderChancesEditor(body, arch);
      return;
    }

    if (slot === "Clothing") {
      renderClothingInspector(body, f, block);
      return;
    }

    if (slot === "Ammo") {
      renderAmmoInspector(body, f, block);
      return;
    }

    const baseArr = Array.isArray(block[resolved.baseKey]) ? block[resolved.baseKey] : [];
    const wttArr = (resolved.wttKey && Array.isArray(block[resolved.wttKey])) ? block[resolved.wttKey] : [];
    const activeSet = new Set([...baseArr, ...wttArr]);
    $("#inspectorCount").textContent = `${baseArr.length} база` + (wttArr.length ? ` + ${wttArr.length} WTT` : "");

    const q = state.searchQuery.trim().toLowerCase();
    const listToShow = state.inspectorTab === "active"
      ? [...baseArr, ...wttArr].map((id) => state.itemsById.get(id)).filter(Boolean)
      : (state.catalogByCategory[resolved.catalogKey] || []);

    const filtered = listToShow.filter((item) => {
      if (state.sourceFilter === "base" && item.source !== "base") return false;
      if (state.sourceFilter === "WTT" && item.source === "base") return false;
      if (!q) return true;
      const hay = `${item.short_en} ${item.name_en} ${item.name_ru || ""} ${item.caliber || ""} кл.${item.armor_class || ""}`.toLowerCase();
      return hay.includes(q);
    });

    if (filtered.length === 0) {
      body.innerHTML = `<div class="slot-empty">Ничего не найдено по фильтру</div>`;
      return;
    }

    const equippedIds = new Set([
      f.primary?.id, f.sidearm?.id, f.armorVest?.id, f.rig?.id,
      f.headwear?.id, f.headset?.id, f.faceCover?.id, f.backpack?.id
    ].filter(Boolean));

    for (const item of filtered) {
      const inPool = activeSet.has(item.id);
      const row = document.createElement("div");
      row.className = `pool-item ${equippedIds.has(item.id) ? "is-equipped" : ""}`;

      const thumb = document.createElement("div");
      thumb.className = "pool-thumb";
      if (item.source === "base") {
        const img = document.createElement("img");
        img.src = `/api/icon/${item.id}/icon`;
        img.loading = "lazy";
        img.alt = item.short_en;
        img.onerror = () => { thumb.innerHTML = `<span class="pool-thumb-wtt">IMG</span>`; };
        thumb.appendChild(img);
      } else {
        thumb.innerHTML = `<span class="pool-thumb-wtt">WTT</span>`;
      }

      const metaParts = [];
      if (item.caliber) metaParts.push(item.caliber.replace("Caliber", ""));
      if (item.armor_class) metaParts.push(`кл.${item.armor_class}`);
      if (item.cells) metaParts.push(`${item.cells} яч.`);
      if (item.source !== "base") metaParts.push(item.source);

      const info = document.createElement("div");
      info.className = "pool-info";
      info.innerHTML = `
        <div class="pool-name" title="${escapeHtml(item.name_ru || item.name_en)}">${escapeHtml(item.short_en)}</div>
        <div class="pool-meta">${escapeHtml(metaParts.join(" · ") || item.name_ru || item.name_en)}</div>
      `;

      const btn = document.createElement("button");
      btn.type = "button";
      btn.className = `pool-btn ${inPool ? "in-pool" : "add-pool"}`;
      btn.textContent = inPool ? "Убрать" : "Добавить";
      btn.onclick = () => {
        const isWtt = item.source !== "base" && resolved.wttKey;
        const targetKey = isWtt ? resolved.wttKey : resolved.baseKey;
        if (!Array.isArray(block[targetKey])) block[targetKey] = [];
        const arr = block[targetKey];
        const idx = arr.indexOf(item.id);
        if (idx >= 0) {
          arr.splice(idx, 1);
          showToast(`Удалено из ${arch.DisplayName}: ${item.short_en}`);
        } else {
          arr.push(item.id);
          showToast(`Добавлено в ${arch.DisplayName}: ${item.short_en}`);
        }
        setDirty(true);
        renderInspector();
      };

      row.appendChild(thumb);
      row.appendChild(info);
      row.appendChild(btn);
      body.appendChild(row);
    }
  }

  function renderClothingInspector(body, f, block) {
    const bodyKey = block.ClothingBody ? "ClothingBody" : (f.faction === "BEAR" ? "ClothingBodyBear" : "ClothingBodyUsec");
    const feetKey = block.ClothingFeet ? "ClothingFeet" : (f.faction === "BEAR" ? "ClothingFeetBear" : "ClothingFeetUsec");
    const catalogBody = state.extra.clothing[f.faction === "BEAR" ? "bear_body" : "usec_body"];
    const catalogFeet = state.extra.clothing[f.faction === "BEAR" ? "bear_feet" : "usec_feet"];

    const activeBody = new Set(block[bodyKey] || []);
    const activeFeet = new Set(block[feetKey] || []);
    $("#inspectorCount").textContent = `${activeBody.size} верх / ${activeFeet.size} низ`;

    const sections = [
      { title: `Верх (${f.faction})`, key: bodyKey, catalog: catalogBody, active: activeBody, eqId: f.clothingBody?.id },
      { title: `Низ (${f.faction})`, key: feetKey, catalog: catalogFeet, active: activeFeet, eqId: f.clothingFeet?.id }
    ];

    for (const sec of sections) {
      const h = document.createElement("h3");
      h.style.cssText = "margin:8px 0 4px;font-size:13px;color:var(--accent-sand)";
      h.textContent = sec.title;
      body.appendChild(h);

      const items = state.inspectorTab === "active"
        ? sec.catalog.filter((c) => sec.active.has(c.id))
        : sec.catalog;

      for (const c of items) {
        const inPool = sec.active.has(c.id);
        const row = document.createElement("div");
        row.className = `pool-item ${sec.eqId === c.id ? "is-equipped" : ""}`;
        row.innerHTML = `
          <div class="pool-thumb"><span class="pool-thumb-wtt" style="color:var(--ink-secondary)">${f.faction}</span></div>
          <div class="pool-info">
            <div class="pool-name">${escapeHtml(c.name_en)}</div>
            <div class="pool-meta">${escapeHtml(c.raw)}</div>
          </div>
        `;
        const btn = document.createElement("button");
        btn.type = "button";
        btn.className = `pool-btn ${inPool ? "in-pool" : "add-pool"}`;
        btn.textContent = inPool ? "Убрать" : "Добавить";
        btn.onclick = () => {
          const arr = block[sec.key];
          const idx = arr.indexOf(c.id);
          if (idx >= 0) arr.splice(idx, 1);
          else arr.push(c.id);
          setDirty(true);
          renderInspector();
        };
        row.appendChild(btn);
        body.appendChild(row);
      }
    }
  }

  function renderAmmoInspector(body, f, block) {
    const ammoMap = block.Ammo || {};
    const cals = Object.keys(ammoMap);
    $("#inspectorCount").textContent = `${cals.length} калибров`;

    for (const cal of cals) {
      const h = document.createElement("h3");
      h.style.cssText = "margin:8px 0 4px;font-size:13px;color:var(--accent-sand)";
      h.textContent = cal.replace("Caliber", "");
      body.appendChild(h);

      const activeSet = new Set(ammoMap[cal] || []);
      const list = state.inspectorTab === "active"
        ? (ammoMap[cal] || []).map((id) => state.itemsById.get(id)).filter(Boolean)
        : (state.extra.ammo[cal] || []).filter((a) => !String(a.name_en).includes("Shrapnel"));

      for (const a of list) {
        const inPool = activeSet.has(a.id);
        const row = document.createElement("div");
        row.className = `pool-item ${f.primaryAmmo?.id === a.id ? "is-equipped" : ""}`;
        row.innerHTML = `
          <div class="pool-thumb"><img src="/api/icon/${a.id}/icon" alt="" onerror="this.remove()" /></div>
          <div class="pool-info">
            <div class="pool-name">${escapeHtml(a.short_en)}</div>
            <div class="pool-meta">Пробитие ${a.pen} · Урон ${a.dmg}${a.tracer ? " · трассер" : ""}</div>
          </div>
        `;
        const btn = document.createElement("button");
        btn.type = "button";
        btn.className = `pool-btn ${inPool ? "in-pool" : "add-pool"}`;
        btn.textContent = inPool ? "Убрать" : "Добавить";
        btn.onclick = () => {
          const arr = ammoMap[cal];
          const idx = arr.indexOf(a.id);
          if (idx >= 0) arr.splice(idx, 1);
          else arr.push(a.id);
          setDirty(true);
          renderInspector();
        };
        row.appendChild(btn);
        body.appendChild(row);
      }
    }
  }

  function renderChancesEditor(body, arch) {
    const wrap = document.createElement("div");
    wrap.className = "chance-grid";

    const sliders = [
      ["SuppressorChancePercent", "Шанс глушителя"],
      ["OpticChancePercent", "Шанс оптики"],
      ["TacticalDeviceChancePercent", "Шанс ЛЦУ/фонаря"],
      ["ArmorOrArmoredRigChancePercent", "Шанс носить броню"],
      ["ArmoredRigVsVestRatioPercent", "Бронеразгрузка vs Броник"],
      ["HelmetChancePercent", "Шанс шлема"],
      ["HeadsetChancePercent", "Шанс наушников"],
      ["FaceCoverChancePercent", "Шанс балаклавы"],
      ["BackpackChancePercent", "Шанс рюкзака"],
      ["SidearmChancePercent", "Шанс запаски"]
    ];

    for (const [key, label] of sliders) {
      const val = arch[key] ?? 0;
      const row = document.createElement("div");
      row.className = "chance-row";
      row.innerHTML = `
        <div class="chance-row-top"><span>${label}</span><b>${val}%</b></div>
        <input type="range" min="0" max="100" step="5" value="${val}" />
      `;
      const input = row.querySelector("input");
      const out = row.querySelector("b");
      input.oninput = () => {
        arch[key] = Number(input.value);
        out.textContent = `${arch[key]}%`;
        setDirty(true);
      };
      wrap.appendChild(row);
    }

    const genFields = [
      ["PrimaryMagazines", "Осн. магазины (мин/макс)"],
      ["SecondaryMagazines", "Зап. магазины (мин/макс)"],
      ["Grenades", "Гранаты (мин/макс)"],
      ["Medkits", "Аптечки (мин/макс)"],
      ["Tourniquets", "Жгуты/гемостатики (мин/макс)"],
      ["Bandages", "Бинты (мин/макс)"],
      ["Splints", "Шины (мин/макс)"],
      ["Drugs", "Обезбол (мин/макс)"],
      ["Stims", "Стимы (мин/макс)"],
      ["Drinks", "Вода/напитки (мин/макс)"],
      ["Food", "Еда/пайки (мин/макс)"]
    ];
    for (const [key, label] of genFields) {
      const g = arch.Generation[key];
      const row = document.createElement("div");
      row.className = "minmax-row";
      row.innerHTML = `
        <span>${label}</span>
        <input type="number" min="0" max="12" value="${g.Min}" title="Мин" />
        <input type="number" min="0" max="12" value="${g.Max}" title="Макс" />
      `;
      const [inMin, inMax] = row.querySelectorAll("input");
      inMin.onchange = () => { g.Min = Math.max(0, Number(inMin.value)); setDirty(true); };
      inMax.onchange = () => { g.Max = Math.max(g.Min, Number(inMax.value)); setDirty(true); };
      wrap.appendChild(row);
    }

    body.appendChild(wrap);
  }

  function runSimulation() {
    const counts = { Assault: 0, Recon: 0, Stranded: 0, LonePro: 0 };
    const fighters = { Assault: 0, Recon: 0, Stranded: 0, LonePro: 0 };
    const prevMode = state.selectedArchetypeMode;
    state.selectedArchetypeMode = "AUTO";
    for (let i = 0; i < 100; i += 1) {
      const r = rollArchetypeForMap(state.selectedMap);
      const arch = state.config.Archetypes[r.key];
      counts[r.key] += 1;
      fighters[r.key] += randInt(arch.SquadSizeMin, arch.SquadSizeMax);
    }
    state.selectedArchetypeMode = prevMode;

    const totalFighters = Object.values(fighters).reduce((a, b) => a + b, 0);
    const out = $("#simResults");
    out.innerHTML = Object.entries(counts)
      .map(([k, c]) => {
        const name = state.config.Archetypes[k].DisplayName;
        return `<div class="sim-row"><span>${escapeHtml(name)}</span><b>${c} гр. (${fighters[k]} чел.)</b></div>`;
      })
      .join("") + `<div class="sim-row" style="border-top:1px solid var(--border-subtle)"><span>Всего бойцов</span><b>${totalFighters}</b></div>`;
  }

  function renderAll() {
    renderMapControls();
    renderFighterSheet();
    renderInspector();
  }

  async function loadData() {
    const res = await fetch("/api/data");
    const data = await res.json();
    if (data.error) throw new Error(data.error);
    state.config = data.archetypes;
    state.catalog = data.catalog;
    state.extra = data.extra;
    buildIndexes();
    setDirty(false);
    generateSquad();
  }

  async function saveConfig() {
    try {
      const res = await fetch("/api/save", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(state.config)
      });
      const data = await res.json();
      if (!res.ok || data.error) throw new Error(data.error || "Ошибка сохранения");
      setDirty(false);
      showToast(`Сохранено в ${data.path}`);
    } catch (err) {
      showToast(`Ошибка: ${err.message}`);
    }
  }

  function exportJson() {
    const blob = new Blob([JSON.stringify(state.config, null, 2) + "\n"], { type: "application/json" });
    const a = document.createElement("a");
    a.href = URL.createObjectURL(blob);
    a.download = "pmc_archetypes.json";
    a.click();
    URL.revokeObjectURL(a.href);
  }

  function wireEvents() {
    $("#selectMap").onchange = (e) => {
      state.selectedMap = e.target.value;
      generateSquad();
    };
    $("#selectArchetype").onchange = (e) => {
      state.selectedArchetypeMode = e.target.value;
      generateSquad();
    };
    $$("#factionGroup button").forEach((btn) => {
      btn.onclick = () => {
        $$("#factionGroup button").forEach((b) => b.classList.remove("active"));
        btn.classList.add("active");
        state.selectedFactionMode = btn.dataset.faction;
        generateSquad();
      };
    });
    $("#toggleWtt").onchange = (e) => {
      state.includeWtt = e.target.checked;
      generateSquad();
    };
    $("#btnRollSquad").onclick = generateSquad;
    $("#btnRollOne").onclick = rerollCurrentFighter;
    $("#btnSimulate").onclick = runSimulation;
    $("#btnSave").onclick = saveConfig;
    $("#btnExport").onclick = exportJson;
    $("#btnReset").onclick = () => {
      loadData().then(() => showToast("Конфиг перечитан с диска"));
    };

    $$(".eft-slot, .consumable-card").forEach((el) => {
      el.onclick = () => {
        state.selectedSlot = el.dataset.slot;
        renderFighterSheet();
        renderInspector();
      };
    });

    $("#tabActivePool").onclick = () => { state.inspectorTab = "active"; renderInspector(); };
    $("#tabAllCatalog").onclick = () => { state.inspectorTab = "catalog"; renderInspector(); };
    $("#tabChances").onclick = () => { state.inspectorTab = "chances"; renderInspector(); };
    $("#inspectorSearch").oninput = (e) => { state.searchQuery = e.target.value; renderInspector(); };
    $("#inspectorSourceFilter").onchange = (e) => { state.sourceFilter = e.target.value; renderInspector(); };
  }

  wireEvents();
  loadData().catch((err) => {
    showToast(`Не удалось загрузить данные: ${err.message}`);
  });
})();
