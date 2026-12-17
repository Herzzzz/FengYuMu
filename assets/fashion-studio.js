"use strict";

const $ = id => document.getElementById(id);
const slots = {
    hat: "帽子", hair: "发型", face: "脸型", top: "上衣", bottom: "裤裙", overall: "套服",
    shoes: "鞋子", gloves: "手套", cape: "披风", weapon: "武器", shield: "盾牌",
    faceAccessory: "脸饰", eyeAccessory: "眼饰", earrings: "耳环"
};
const skinNames = ["浅肤", "暖棕", "深棕", "暖白", "淡紫", "冷白", "粉白", "雪白", "陶土", "绿色"];
const poses = {
    stand1: "单手站立", stand2: "双手站立", walk1: "单手走路", walk2: "双手走路",
    jump: "跳跃", sit: "坐下", heal: "治疗", swingO1: "单手挥击", swingT1: "双手挥击",
    stabO1: "单手突刺", stabT1: "双手突刺", shoot1: "射箭", shoot2: "弩射",
    swingOF: "单手快速挥击", swingTF: "双手快速挥击", stabOF: "单手快速突刺",
    swingPF: "长柄挥击", shootF: "快速射击"
};
const skills = {
    savage: "六连斩", avenger: "复仇者", assaulter: "落叶斩", burster2: "龙连击",
    magic1: "魔法施放", shoot6: "四连射", rushO: "突进"
};
// Durations are in milliseconds. Each row selects a frame from a base character action.
const sequences = {
    savage: [["stabO1", 0, 120], ["swingOF", 3, 120], ["proneStab", 0, 120], ["swingO1", 2, 120],
        ["swingO2", 0, 120], ["stabOF", 2, 120], ["alert", 1, 120], ["swingO3", 2, 120]],
    avenger: [["swingO3", 0, 720], ["swingO3", 1, 60], ["swingO3", 2, 120]],
    assaulter: [["swingO1", 0, 600], ["swingOF", 3, 300]],
    burster2: [["stabT1", 0, 300], ["stabT1", 1, 300], ["stabT1", 2, 150], ["stabTF", 1, 150], ["stabT2", 2, 150]],
    magic1: [["shootF", 1, 900], ["swingO3", 1, 200], ["swingO3", 2, 200]],
    shoot6: [["shootF", 0, 480], ["shootF", 1, 160], ["shootF", 2, 260]],
    rushO: [["stabOF", 0, 100], ["stabOF", 2, 300]],
    rushT: [["stabT1", 0, 100], ["stabT1", 2, 300]]
};
const expressions = { normal: "默认表情", smile: "微笑", cry: "哭泣", angry: "生气",
    troubled: "烦恼", bewildered: "疑惑", hit: "受击", stunned: "晕眩" };
const hairColors = ["黑", "红", "橙", "黄", "绿", "蓝", "紫", "棕"];
const eyeColors = ["黑", "蓝", "红", "绿", "金", "青", "紫", "粉", "白"];
const source = "/source";
const catalogKey = "fashion.catalog.v1";
const wardrobeKey = "fashion.wardrobe.v1";
const baseItem = id => ({ id, hue: 0, saturation: 0, brightness: 0 });
const homeLook = () => ({
    skin: 2000, pose: "stand1", expression: "normal",
    items: { hair: baseItem(30830), face: baseItem(20001), top: baseItem(1047224), bottom: baseItem(1067237) }
});
const copy = value => JSON.parse(JSON.stringify(value));
const clamp = (value, min, max) => Math.max(min, Math.min(max, Number(value) || 0));
const itemPath = /^\/maple\/characters\/items\/[0-9]+-[a-f0-9]+\.json$/;
const atlasPath = /^\/maple\/characters\/atlases\/[a-f0-9]+\.png$/;
const pageSize = 8;

function read(key) {
    try { return JSON.parse(localStorage.getItem(key)); } catch { return null; }
}
function makeCharacter() { return { name: "", look: homeLook(), reference: null }; }
function normalizeLook(look) {
    if (!look || !look.items) return homeLook();
    const items = {};
    for (const slot of Object.keys(slots)) {
        const item = look.items[slot];
        if (item && Number.isSafeInteger(item.id) && item.id > 0) {
            items[slot] = {
                id: item.id, hue: clamp(item.hue, 0, 360),
                saturation: clamp(item.saturation, -100, 100),
                brightness: clamp(item.brightness, -100, 100)
            };
        }
    }
    if (items.overall) { delete items.top; delete items.bottom; }
    return {
        skin: Math.trunc(clamp(look.skin, 2000, 2009)),
        pose: Object.hasOwn(poses, look.pose) || Object.hasOwn(skills, look.pose) ? look.pose : "stand1",
        expression: Object.hasOwn(expressions, look.expression) ? look.expression : "normal", items
    };
}
const stored = read(wardrobeKey);
let active = Math.trunc(clamp(stored?.active, 0, 2));
const wardrobe = Array.from({ length: 3 }, (_, n) => {
    const role = stored?.roles?.[n];
    if (!role) return makeCharacter();
    return { name: String(role.name ?? "").slice(0, 30), look: normalizeLook(role.look),
        reference: role.reference ? normalizeLook(role.reference) : null };
});
const role = () => wardrobe[active];
const look = () => role().look;
let snapshot = read(catalogKey);
let byId = new Map();
let recentIds = new Set();
let ordered = [];
let grouped = [];
let page = 0;
let selected = "";
let playing = true;
let hostVisible = true;
let preview = null;
let generation = 0;
let raf = 0;
let startTime = 0;
let heldAt = 0;
let lastPaint = "";
let saveTimer = 0;
const pendingAssets = new Map();

function save() {
    clearTimeout(saveTimer);
    saveTimer = 0;
    try {
        localStorage.setItem(wardrobeKey, JSON.stringify({ active, roles: wardrobe }));
        $("saveStatus").hidden = true;
    } catch { notify("角色写入失败，请检查试衣间目录是否可写"); }
}
function queueSave() {
    clearTimeout(saveTimer);
    saveTimer = setTimeout(save, 150);
}
function notify(message) {
    $("saveStatus").hidden = false;
    $("saveStatus").textContent = message;
}
function button(text, click, pressed) {
    const control = document.createElement("button");
    control.textContent = text;
    control.addEventListener("click", click);
    if (pressed !== undefined) control.setAttribute("aria-pressed", String(pressed));
    return control;
}
function options(id, entries) {
    $(id).replaceChildren(...entries.map(([value, label]) => new Option(label, value)));
}
function slotView() {
    $("slots").replaceChildren(...wardrobe.map((character, index) =>
        button(character.name || "角色 " + (index + 1), () => {
            if (index === active) return;
            active = index;
            selected = "";
            save();
            refreshLook();
        }, index === active)));
}

function validSnapshot(value) {
    return value?.index && typeof value.index.version === "string" &&
        Array.isArray(value.index.zmap) && value.index.zmap.includes("body") &&
        typeof value.index.smap === "object" && value.index.smap !== null &&
        itemPath.test(value.index.items?.[2000]) && itemPath.test(value.index.items?.[12000]) &&
        Array.isArray(value.items) && value.items.length > 100 && typeof value.syncedAt === "string";
}
function family(item) {
    if (item.slot === "hair") return item.id - item.id % 10;
    if (item.slot === "face") return item.id - Math.floor(item.id / 100) % 10 * 100;
    return item.id;
}
function variants(item) {
    const base = family(item);
    const palette = item.slot === "hair" ? hairColors : eyeColors;
    return palette.flatMap((label, n) => {
        const id = base + (item.slot === "hair" ? n : 100 * n);
        const match = byId.get(id);
        return match?.slot === item.slot ? [[id, label]] : [];
    });
}
function loadCatalog(value) {
    snapshot = validSnapshot(value) ? value : null;
    byId = new Map((snapshot?.items || []).map(item => [item.id, item]));
    recentIds = new Set(Array.isArray(snapshot?.newIds) ? snapshot.newIds.filter(id => byId.has(id)) : []);
    ordered = [...byId.values()].sort((a, b) => Number(recentIds.has(b.id)) - Number(recentIds.has(a.id)));
    const seen = new Set();
    grouped = ordered.filter(item => {
        const key = item.slot + ":" + family(item);
        if (seen.has(key)) return false;
        seen.add(key);
        return true;
    });
}

async function download(path, format) {
    const response = await fetch(source + path, { cache: "no-store" });
    if (!response.ok) throw Error("数据源暂不可用");
    return format === "json" ? response.json() : response.text();
}
function parseCatalogModule(module, index) {
    // Read static catalogue data only. A changed upstream format must leave the old snapshot usable.
    const literals = module.matchAll(/JSON\.parse\(\x60((?:\\.|[^\x60\\])*)\x60\)/gs);
    for (const [, literal] of literals) {
        if (!literal.startsWith('[{"id":') || !literal.includes('"slot":"hat"') ||
            !literal.includes('"slot":"face"') || literal.includes("$" + "{")) continue;
        const json = literal.replace(/\\([\\\x60$])/g, (_, character) => character);
        const rows = JSON.parse(json);
        const result = new Map();
        for (const row of rows) {
            if (!Number.isSafeInteger(row.id) || !Object.hasOwn(slots, row.slot) ||
                typeof row.name !== "string" || !itemPath.test(index.items?.[row.id])) continue;
            result.set(row.id, { id: row.id, slot: row.slot, name: row.name, dyeable: row.dyeable === true });
        }
        if (result.size >= 100) return [...result.values()];
    }
    throw Error("目录格式已变更");
}
async function fetchCatalog() {
    const [indexResponse, home] = await Promise.all([
        download("/maple/characters/index.json", "json"), download("/en", "text")
    ]);
    const index = indexResponse.data;
    const entry = home.match(/\/assets\/index-[\w-]+\.js\b/)?.[0];
    if (!entry || !index || indexResponse.code !== 0) throw Error("资源索引不可用");
    const entryScript = await download(entry, "text");
    const module = entryScript.match(/\bdomain-[\w-]+\.js\b/)?.[0];
    if (!module) throw Error("目录入口已变更");
    const items = parseCatalogModule(await download("/assets/" + module, "text"), index);
    const result = { index, items, syncedAt: new Date().toISOString() };
    if (!validSnapshot(result)) throw Error("资源索引不完整");
    return result;
}
function describeUpdate(old, next) {
    if (!old) return { newIds: [], message: "已载入 " + next.items.length + " 个可试穿款式" };
    const before = new Map(old.items.map(item => [item.id, item]));
    const newIds = [];
    let dyes = 0, sheets = 0, edited = 0;
    for (const item of next.items) {
        const previous = before.get(item.id);
        if (!previous) { newIds.push(item.id); continue; }
        if (previous.dyeable !== item.dyeable) dyes++;
        if (previous.name !== item.name || previous.slot !== item.slot) edited++;
        if (old.index.items[item.id] !== next.index.items[item.id]) sheets++;
        before.delete(item.id);
    }
    const changed = newIds.length > 0 || dyes || sheets || edited || before.size > 0 ||
        old.index.version !== next.index.version;
    if (!changed) {
        return { newIds: old.newIds || [], message: "已检查，当前为最新目录" };
    }
    let message = "新增 " + newIds.length + " · 染色资格变更 " + dyes + " · 贴图更新 " + sheets;
    if (edited) message += " · 资料修订 " + edited;
    if (before.size) message += " · 移出目录 " + before.size;
    return { newIds, message };
}
async function sync() {
    $("sync").disabled = true;
    $("syncStatus").textContent = "正在检查目录与染色属性…";
    try {
        const next = await fetchCatalog();
        // Prepare currently worn sprites before moving the catalogue to a new snapshot.
        const ids = new Set(wardrobe.flatMap(character => lookIds(character.look)));
        const changed = [...ids].filter(id => next.index.items[id] &&
            next.index.items[id] !== snapshot?.index.items[id]);
        await Promise.all(changed.map(id => loadAsset(next.index, id)));
        const { newIds, message } = describeUpdate(snapshot, next);
        next.newIds = newIds;
        localStorage.setItem(catalogKey, JSON.stringify(next));
        loadCatalog(next);
        $("syncStatus").textContent = message + " · " + checkedAt(next);
        page = 0;
        renderCatalog();
        refreshLook();
    } catch (error) {
        $("syncStatus").textContent = "更新失败：" + error.message +
            (snapshot ? " · 上次成功 " + checkedAt(snapshot) : " · 点击「更新时装」重试");
    } finally { $("sync").disabled = false; }
}
function checkedAt(value) { return new Date(value.syncedAt).toLocaleString("zh-CN", { hour12: false }); }

function outfitName(slot, item) { return byId.get(item.id)?.name || slots[slot] + " #" + item.id; }
function choose(item) {
    const worn = look().items;
    if (item.slot === "overall") { delete worn.top; delete worn.bottom; }
    if (item.slot === "top" || item.slot === "bottom") delete worn.overall;
    if (worn[item.slot]?.id !== item.id) worn[item.slot] = baseItem(item.id);
    selected = item.slot;
    save();
    renderOutfit();
    preparePreview();
}
function renderCatalog() {
    const query = $("search").value.trim().toLocaleLowerCase();
    const category = $("category").value;
    const rows = query ? ordered : grouped;
    const matching = rows.filter(item => (!category || item.slot === category) &&
        (!$("dyeOnly").checked || item.dyeable) &&
        (!query || item.name.toLocaleLowerCase().includes(query) || String(item.id).includes(query)));
    const pages = Math.max(1, Math.ceil(matching.length / pageSize));
    page = Math.min(page, pages - 1);
    $("count").textContent = snapshot ? matching.length + " 款" : "";
    $("pageLabel").textContent = matching.length ? (page + 1) + " / " + pages : "—";
    $("prev").disabled = page === 0;
    $("next").disabled = page + 1 >= pages;
    const controls = matching.slice(page * pageSize, (page + 1) * pageSize).map(item => {
        const row = button("", () => choose(item));
        row.className = "entry";
        row.title = item.name + " · #" + item.id;
        const icon = new Image();
        icon.src = source + "/maple/characters/icons/" + item.id + ".png";
        icon.alt = "";
        icon.addEventListener("error", () => icon.style.visibility = "hidden");
        const label = document.createElement("span");
        label.textContent = item.name;
        row.append(icon, label);
        if (recentIds.has(item.id)) {
            const flag = document.createElement("span");
            flag.className = "new-item";
            flag.textContent = "新";
            flag.title = "本次目录更新新增";
            row.append(flag);
        }
        if (item.dyeable) {
            const flag = document.createElement("span");
            flag.className = "dyeable";
            flag.textContent = "可染";
            row.append(flag);
        }
        return row;
    });
    $("entries").replaceChildren(...controls);
    if (!controls.length) $("entries").textContent = snapshot ? "没有匹配的时装" : "目录加载后即可试穿";
}
function renderOutfit() {
    $("outfit").replaceChildren(...Object.entries(look().items).map(([slot, item]) => {
        const control = button(slots[slot] + " · " + outfitName(slot, item), () => {
            selected = slot;
            renderOutfit();
        }, selected === slot);
        control.title = outfitName(slot, item);
        return control;
    }));
    const editor = $("editor");
    editor.replaceChildren();
    const item = look().items[selected];
    if (!item) return;
    const info = byId.get(item.id);
    const header = document.createElement("div");
    header.className = "section-title";
    const label = document.createElement("strong");
    label.textContent = outfitName(selected, item);
    const actions = document.createElement("span");
    const remove = button("脱下", () => {
        delete look().items[selected];
        selected = "";
        save();
        renderOutfit();
        preparePreview();
    });
    header.append(label, actions);
    actions.append(remove);
    editor.append(header);
    if (info?.slot === "hair" || info?.slot === "face") {
        const swatches = new Option(info.slot === "hair" ? "发色" : "瞳色", "", true, true);
        swatches.disabled = true;
        const colors = document.createElement("select");
        colors.setAttribute("aria-label", swatches.text);
        colors.append(swatches, ...variants(info).map(([id, name]) => new Option(name, id)));
        if ([...colors.options].some(option => Number(option.value) === item.id)) colors.value = item.id;
        colors.addEventListener("change", () => choose(byId.get(Number(colors.value))));
        header.append(colors);
    }
    if (!info?.dyeable) return;
    const sliders = [
        ["hue", "色相", 0, 360, "°"], ["saturation", "饱和度", -100, 100, "%"],
        ["brightness", "明度", -100, 100, "%"]
    ];
    const setOriginal = button("原色", () => {
        const next = { id: item.id, hue: 0, saturation: 0, brightness: 0 };
        Object.assign(item, next);
        save();
        renderOutfit();
        redraw();
    });
    actions.prepend(setOriginal);
    for (const [key, name, min, max, unit] of sliders) {
        const row = document.createElement("label");
        row.className = "slider";
        const title = document.createElement("span");
        title.textContent = name;
        const slider = document.createElement("input");
        Object.assign(slider, { type: "range", min, max, value: item[key] });
        const value = document.createElement("output");
        const showValue = () => { value.textContent = item[key] + unit; };
        showValue();
        slider.addEventListener("input", () => {
            item[key] = Number(slider.value);
            showValue();
            redraw();
            queueSave();
        });
        slider.addEventListener("change", save);
        row.append(title, slider, value);
        editor.append(row);
    }
}
function refreshLook() {
    slotView();
    $("name").value = role().name;
    $("restore").disabled = !role().reference;
    $("skin").value = look().skin;
    $("pose").value = look().pose;
    $("expression").value = look().expression;
    renderOutfit();
    preparePreview();
}

function lookIds(value) {
    return [value.skin, value.skin + 10000, ...Object.values(value.items).map(item => item.id)];
}
function loadImage(path) {
    return new Promise((resolve, reject) => {
        const image = new Image();
        image.onload = () => resolve(image);
        image.onerror = () => reject(Error("贴图加载失败"));
        image.src = source + path;
    });
}
function loadAsset(index, id) {
    const path = index.items[id];
    if (!itemPath.test(path)) return Promise.reject(Error("缺少贴图 #" + id));
    if (pendingAssets.has(path)) return pendingAssets.get(path);
    const pending = (async () => {
        const envelope = await download(path, "json");
        const item = envelope.data;
        if (envelope.code !== 0 || item?.id !== id || !atlasPath.test(item.atlas) ||
            !Array.isArray(item.textures) || !item.actions) throw Error("贴图结构无效 #" + id);
        const paths = [...new Set([item.atlas, ...Object.values(item.extraAtlases || {})])];
        if (!paths.every(path => atlasPath.test(path))) throw Error("贴图地址无效 #" + id);
        const sheets = new Map(await Promise.all(paths.map(async path => [path, await loadImage(path)])));
        return { ...item, sheets, crops: new Map() };
    })();
    pendingAssets.set(path, pending);
    pending.catch(() => pendingAssets.delete(path));
    if (pendingAssets.size > 100) pendingAssets.delete(pendingAssets.keys().next().value);
    return pending;
}
async function preparePreview() {
    const request = ++generation;
    preview = null;
    redraw();
    if (!snapshot) { $("renderStatus").textContent = "等待目录"; return; }
    const current = look();
    const { index } = snapshot;
    $("renderStatus").textContent = "正在加载角色…";
    const all = await Promise.allSettled(lookIds(current).map(id => loadAsset(index, id)));
    if (request !== generation) return;
    if (all[0].status !== "fulfilled" || all[1].status !== "fulfilled") {
        $("renderStatus").textContent = "角色贴图未取得 · 可尝试更新";
        return;
    }
    const assets = all.flatMap(result => result.status === "fulfilled" ? [result.value] : []);
    preview = { current, index, assets, depth: new Map(index.zmap.map((layer, order) => [layer, order])) };
    $("renderStatus").textContent = assets.length < all.length ? "部分时装暂无贴图" : "";
    resetMotion();
}

function action(asset, pose) {
    const key = asset.actionAliases?.[pose] || pose;
    const frames = asset.actions[key];
    const order = asset.frameOrder?.[key];
    return frames && order ? order.map(n => frames[n]).filter(Boolean) : frames;
}
function frameNumber(frames, elapsed) {
    const durations = frames.map(frame => Math.max(16, frame.delay || 100));
    let time = elapsed % durations.reduce((sum, delay) => sum + delay, 0);
    for (let n = 0; n < durations.length; n++) {
        if (time < durations[n]) return n;
        time -= durations[n];
    }
    return 0;
}
function visibility(assets, order) {
    const occupied = new Map();
    for (const layer of [...order].reverse()) {
        for (const asset of assets) {
            if (asset.islot?.includes(layer)) for (const slot of asset.vslot || []) occupied.set(slot, asset.id);
        }
    }
    return occupied;
}
function showPart(asset, part, occupied, smap) {
    let layers = (smap[part.z] || "").match(/.{1,2}/g) || [];
    if (part.z === "mailArm") layers = ["Ma"];
    if (part.z === "backHead") layers = ["Hd"];
    if (part.z === "pants" || part.z === "backPants") layers = ["Pn"];
    if (asset.islot?.includes("Cp") || part.z === "mailChest") layers = asset.vslot || [];
    if (asset.islot?.includes("Hd") && ["hairShade", "accessoryOverHair"].includes(part.z)) layers = ["Hd"];
    const clear = list => list.every(slot => !occupied.has(slot) || occupied.get(slot) === asset.id);
    return clear(asset.vslot || []) || clear(layers);
}
function timeline(model) {
    const { current, assets } = model;
    const body = assets[0];
    const weapon = assets.find(asset => asset.id === current.items.weapon?.id);
    const alternative = { stand1: "stand2", stand2: "stand1", walk1: "walk2", walk2: "walk1",
        swingO1: "swingT1", swingT1: "swingO1", stabO1: "stabT1", stabT1: "stabO1", shoot1: "shoot2", shoot2: "shoot1" };
    let pose = current.pose;
    let cycle;
    if (Object.hasOwn(skills, pose)) {
        if (pose === "rushO" && weapon && !action(weapon, "stabOF")?.[2] && action(weapon, "stabT1")?.[2]) pose = "rushT";
        cycle = sequences[pose].flatMap(([actionName, n, delay]) =>
            action(body, actionName)?.[n] ? [{ pose: actionName, n, delay }] : []);
        if (cycle.length) return cycle;
        pose = "stand1";
    }
    if (weapon && !action(weapon, pose)?.length && alternative[pose] && action(weapon, alternative[pose])?.length) pose = alternative[pose];
    if (!action(body, pose)?.length) pose = "stand1";
    const frames = action(body, pose) || [];
    const weaponFrames = weapon && action(weapon, pose);
    const count = weaponFrames?.length > 1 && !pose.endsWith("F") ?
        Math.min(weaponFrames.length, frames.length) : frames.length;
    cycle = frames.slice(0, count).map((frame, n) => ({ pose, delay: frame.delay, n }));
    if (pose.startsWith("stand")) cycle.push(...cycle.slice(1, -1).reverse());
    return cycle;
}
function compose(model, elapsed, cycle = timeline(model)) {
    const { current, index, assets, depth } = model;
    if (!cycle.length) return [];
    const { pose, n } = cycle[frameNumber(cycle, elapsed)];
    const bodyFrame = action(assets[0], pose)[n];
    const removeEar = assets.some(asset => asset.removeEar);
    const hideFace = assets.some(asset => asset.hideFace);
    const occupied = visibility(assets, index.zmap);
    const pending = [];
    for (const asset of assets) {
        const frames = action(asset, pose);
        if (!frames?.length) continue;
        if (asset.id === current.items.weapon?.id && frames.length > 1 && n >= frames.length &&
            (Object.hasOwn(skills, current.pose) || pose.endsWith("F"))) continue;
        const target = frames[n % frames.length];
        const tracks = asset.expressions?.[current.expression] || target.tracks;
        const skin = current.skin - 2000;
        const hasSkin = tracks.some(track => track.skin === skin);
        for (const track of tracks) {
            if (track.skin !== undefined && track.skin !== (hasSkin ? skin : 0)) continue;
            if (!track.frames?.length) continue;
            const part = track.frames[frameNumber(track.frames, elapsed)];
            if (removeEar && part.name === "humanEar" || hideFace && part.z === "face") continue;
            if (!bodyFrame.face && ["face", "accessoryFace", "accessoryEye"].includes(part.z)) continue;
            pending.push({ asset, part });
        }
    }

    // Every layer supplies joints in texture coordinates. Align the joints, then sort for painting.
    const joints = new Map([["navel", { x: 0, y: 0 }]]);
    const handPositions = [[-8, -2], [-10, 0], [-12, 3]];
    joints.set("handMove", { x: handPositions[n % 3][0], y: handPositions[n % 3][1] });
    const pieces = [];
    let previous;
    do {
        previous = pending.length;
        for (let p = 0; p < pending.length;) {
            const { asset, part } = pending[p];
            const coordinates = Object.entries(part.map || {});
            const match = coordinates.find(([name]) => joints.has(name));
            if (!match) { p++; continue; }
            const [joint, offset] = match;
            const pivot = joints.get(joint);
            const x = pivot.x - offset.x;
            const y = pivot.y - offset.y;
            for (const [name, local] of coordinates) {
                if (!joints.has(name)) joints.set(name, { x: x + local.x, y: y + local.y });
            }
            if (showPart(asset, part, occupied, index.smap)) {
                const order = part.effectZ === undefined ? (depth.get(part.z) ?? -1) :
                    part.effectZ >= 2 ? -200 - part.effectZ : index.zmap.length + 10 - part.effectZ;
                pieces.push({ asset, part, x: x - part.origin.x, y: y - part.origin.y, order });
            }
            pending.splice(p, 1);
        }
    } while (pending.length && pending.length < previous);
    return pieces.sort((a, b) => b.order - a.order);
}

function recolor(data, dye) {
    const rotation = dye.hue / 60;
    const saturation = 1 + dye.saturation / 100;
    const light = dye.brightness / 100;
    for (let i = 0; i < data.length; i += 4) {
        if (!data[i + 3]) continue;
        const r = data[i] / 255, g = data[i + 1] / 255, b = data[i + 2] / 255;
        const max = Math.max(r, g, b), min = Math.min(r, g, b);
        const delta = max - min;
        let h = !delta ? 0 : max === r ? (g - b) / delta : max === g ? 2 + (b - r) / delta : 4 + (r - g) / delta;
        h = (h + rotation + 6) % 6;
        const value = light < 0 ? max * (1 + light) : max + (1 - max) * light;
        const chroma = max ? value * Math.min(1, delta / max * saturation) : 0;
        const x = chroma * (1 - Math.abs(h % 2 - 1));
        const shift = value - chroma;
        const color = [[chroma, x, 0], [x, chroma, 0], [0, chroma, x], [0, x, chroma], [x, 0, chroma], [chroma, 0, x]][Math.floor(h)];
        data[i] = (color[0] + shift) * 255;
        data[i + 1] = (color[1] + shift) * 255;
        data[i + 2] = (color[2] + shift) * 255;
    }
}
function paintPart(ctx, piece, dye) {
    const { asset, part, x, y } = piece;
    const rect = asset.textures[part.texture];
    if (!rect) return;
    const [sx, sy, w, h] = rect;
    const sheet = asset.sheets.get(asset.extraAtlases?.[part.texture] || asset.atlas);
    if (!sheet) return;
    if (!dye || (!dye.hue && !dye.saturation && !dye.brightness) || part.group === "skin" ||
        part.effectZ !== undefined || /^effect/i.test(part.name)) {
        ctx.drawImage(sheet, sx, sy, w, h, x, y, w, h);
        return;
    }
    let crop = asset.crops.get(part.texture);
    const colors = [dye.hue, dye.saturation, dye.brightness].join(",");
    if (!crop) {
        const canvas = document.createElement("canvas");
        canvas.width = w; canvas.height = h;
        const context = canvas.getContext("2d", { willReadFrequently: true });
        context.drawImage(sheet, sx, sy, w, h, 0, 0, w, h);
        crop = { canvas, context, pixels: context.getImageData(0, 0, w, h), colors: "" };
        asset.crops.set(part.texture, crop);
    }
    if (crop.colors !== colors) {
        const tinted = new ImageData(new Uint8ClampedArray(crop.pixels.data), w, h);
        recolor(tinted.data, dye);
        crop.context.putImageData(tinted, 0, 0);
        crop.colors = colors;
    }
    ctx.drawImage(crop.canvas, x, y);
}
function animation(model) {
    if (model.motion?.pose === model.current.pose && model.motion.expression === model.current.expression)
        return model.motion;
    const cycle = timeline(model);
    let duration = 0;
    const bounds = { left: -23, top: -44, right: 23, bottom: 19 };
    for (const frame of cycle) {
        for (const { asset, part, x, y } of compose(model, duration, cycle)) {
            const rect = asset.textures[part.texture];
            if (!rect) continue;
            bounds.left = Math.min(bounds.left, x);
            bounds.top = Math.min(bounds.top, y);
            bounds.right = Math.max(bounds.right, x + rect[2]);
            bounds.bottom = Math.max(bounds.bottom, y + rect[3]);
        }
        duration += Math.max(16, frame.delay || 100);
    }
    model.motion = { pose: model.current.pose, expression: model.current.expression, cycle, duration, bounds };
    return model.motion;
}
function resetMotion() {
    heldAt = 0;
    startTime = performance.now();
    $("seek").value = 0;
    redraw();
}
function playback(active) {
    if (active === playing) return;
    if (active) startTime = performance.now() - heldAt;
    else heldAt = Math.max(0, performance.now() - startTime);
    playing = active;
    $("motion").setAttribute("aria-pressed", String(playing));
    $("motion").textContent = playing ? "暂停动作" : "播放动作";
    redraw();
}
function draw(now) {
    raf = 0;
    if (!hostVisible || document.hidden) return;
    const canvas = $("actor");
    const ctx = canvas.getContext("2d");
    const scale = window.devicePixelRatio || 1;
    const width = Math.round(canvas.clientWidth * scale);
    const height = Math.round(canvas.clientHeight * scale);
    if (!width || !height) return;
    if (canvas.width !== width || canvas.height !== height) {
        canvas.width = width;
        canvas.height = height;
        lastPaint = "";
    }
    const elapsed = playing ? Math.max(0, now - startTime) : heldAt;
    try {
        const info = preview && animation(preview);
        const pieces = info ? compose(preview, elapsed, info.cycle) : [];
        const box = info?.bounds || { left: -23, top: -44, right: 23, bottom: 19 };
        const fit = Math.min((width - 8) / (box.right - box.left), (height - 8) / (box.bottom - box.top));
        const zoom = Math.max(.25, Math.min(fit, Number($("zoom").value) * scale));
        if (info?.duration && playing) $("seek").value = Math.floor(1000 * (elapsed % info.duration) / info.duration);
        const dyes = new Map(Object.values(look().items).filter(item => byId.get(item.id)?.dyeable).map(item => [item.id, item]));
        const key = pieces.map(({ asset, part, x, y }) => {
            const dye = dyes.get(asset.id);
            return [asset.id, part.texture, x, y, dye?.hue, dye?.saturation, dye?.brightness].join(",");
        }).join("|") + ";" + zoom;
        if (key !== lastPaint) {
            ctx.setTransform(1, 0, 0, 1, 0, 0);
            ctx.clearRect(0, 0, width, height);
            ctx.imageSmoothingEnabled = false;
            const x = Math.round((width - (box.left + box.right) * zoom) / 2);
            const y = Math.round((height - (box.top + box.bottom) * zoom) / 2);
            ctx.setTransform(zoom, 0, 0, zoom, x, y);
            for (const piece of pieces) paintPart(ctx, piece, dyes.get(piece.asset.id));
            lastPaint = key;
        }
        if (playing && preview && !raf) raf = requestAnimationFrame(draw);
    } catch {
        $("renderStatus").textContent = "当前动作无法合成 · 可切换动作";
    }
}
function redraw() {
    lastPaint = "";
    if (!raf) raf = requestAnimationFrame(draw);
}

options("skin", skinNames.map((name, index) => [2000 + index, name]));
for (const [label, entries] of [["常规动作", poses], ["技能预览", skills]]) {
    const group = document.createElement("optgroup");
    group.label = label;
    group.append(...Object.entries(entries).map(([value, title]) => new Option(title, value)));
    $("pose").append(group);
}
options("expression", Object.entries(expressions));
options("category", [["", "全部部位"], ...Object.entries(slots)]);
for (const key of ["skin", "pose", "expression"]) {
    $(key).addEventListener("change", () => {
        look()[key] = key === "skin" ? Number($(key).value) : $(key).value;
        save();
        if (key === "skin") preparePreview();
        else resetMotion();
    });
}
for (const key of ["search", "category", "dyeOnly"]) {
    $(key).addEventListener("input", () => { page = 0; renderCatalog(); });
}
$("prev").onclick = () => { page--; renderCatalog(); };
$("next").onclick = () => { page++; renderCatalog(); };
$("sync").onclick = sync;
$("zoom").oninput = redraw;
$("name").oninput = () => { role().name = $("name").value; slotView(); queueSave(); };
$("name").onchange = save;
$("motion").onclick = () => playback(!playing);
$("seek").oninput = () => {
    playback(false);
    heldAt = preview ? animation(preview).duration * Number($("seek").value) / 1000 : 0;
    redraw();
};
$("remember").onclick = () => {
    role().reference = copy(look());
    save();
    $("restore").disabled = false;
    if ($("saveStatus").hidden) notify("已记住当前搭配");
};
$("restore").onclick = () => {
    if (!role().reference) return;
    role().look = copy(role().reference);
    save();
    refreshLook();
};
window.chrome?.webview?.addEventListener("message", event => {
    if (typeof event.data !== "boolean") return;
    hostVisible = event.data;
    if (hostVisible) redraw();
    else if (saveTimer) save();
});
window.addEventListener("pagehide", () => { if (saveTimer) save(); });
document.addEventListener("visibilitychange", redraw);
new ResizeObserver(redraw).observe($("actor"));
loadCatalog(snapshot);
renderCatalog();
refreshLook();
if (snapshot) $("syncStatus").textContent = "上次更新 " + checkedAt(snapshot);
else sync();
