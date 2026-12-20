local ctx = require('vg.context');
local gsnames = require('vg.gsnames');
-- Combine generated and player-defined sets, retaining the profile's live table references.
local chat = require('vg.i18n').Chat(chat);
local files = require('vg.profile_files');
local copy, run = files.Copy, files.Run;
local profile = {};

local function isSlot(key)
    for _, s in ipairs(ctx.data.Constants.EquipSlotNames) do
        if (s == key) then return true; end
    end
    return false;
end

-- The built set a name of yours means: Engaged -> Tp_Default, any case. A _Priority set stays its own: its
-- slots are lists by level that the profile's gFunc.EvaluateLevels turns into a set of single pieces.
local function keyFor(name, built)
    local key = gsnames.Aliases[string.lower(name)] or name;
    for k in pairs(built) do
        if (string.lower(k) == string.lower(key)) then return k; end
    end
    return key;
end

--[[
    Your sets over built: set name -> set, the names your sets use as well as the built ones; own[key] is
    the slots you gave; names[key] is the name the set has in your file. withBuilt false (the underlay off,
    /vg underlay off): your sets only.
]]--
-- Old profiles can still contain generated weapons/ammo until the next rebuild. Remove only
-- those generated choices, without editing the player's sets or changing trust gear.
profile.PlayerBuilt = function(built)
    local out = {};
    for name, set in pairs(built or {}) do
        if (type(set) == 'table') then
            out[name] = copy(set);
            out[name].Main = nil;
            out[name].Sub = nil;
            out[name].Range = nil;
            out[name].Ammo = nil;
        end
    end
    return out;
end

profile.Merge = function(fileSets, built, withBuilt)
    local worn, own, names = {}, {}, {};
    if (withBuilt ~= false) then
        worn = profile.PlayerBuilt(built);
    end
    local aliased, exact = {}, {};
    for name, set in pairs(fileSets or {}) do
        if (type(name) == 'string') and (type(set) == 'table') then
            local key = keyFor(name, built or {});
            local list = (key ~= name) and aliased or exact;
            list[#list + 1] = { name = name, key = key, set = set };
        end
    end
    table.sort(aliased, function(a, b) return a.name < b.name; end);
    table.sort(exact, function(a, b) return a.name < b.name; end);
    for _, list in ipairs({ aliased, exact }) do
        for _, entry in ipairs(list) do
            local target = worn[entry.key] or {};
            own[entry.key] = own[entry.key] or {};
            for k, v in pairs(entry.set) do
                target[k] = v;
                if (isSlot(k)) then own[entry.key][k] = true; end
            end
            worn[entry.key] = target;
            if (names[entry.key] == nil) or (entry.key == entry.name) then names[entry.key] = entry.name; end
        end
    end
    -- your names for a set (Engaged, WS) wear the same set as the built name
    for _, entry in ipairs(aliased) do
        worn[entry.name] = worn[entry.key];
    end
    return worn, own, names;
end

-- Existing GEO templates dispatch Indi-Fury to IndiFury, not the shared Indi set.
-- Apply the player's Indi slot choices to the real spell sets at refresh time, without
-- rewriting their Lua or choosing a bell. A choice on the individual spell wins.
local indiSpells = {
    'IndiRegen', 'IndiPoison', 'IndiRefresh', 'IndiHaste', 'IndiSTR', 'IndiDEX', 'IndiVIT',
    'IndiAGI', 'IndiINT', 'IndiMND', 'IndiCHR', 'IndiFury', 'IndiBarrier', 'IndiAcumen',
    'IndiFend', 'IndiPrecision', 'IndiVoidance', 'IndiFocus', 'IndiAttunement', 'IndiWilt',
    'IndiFrailty', 'IndiFade', 'IndiMalaise', 'IndiSlip', 'IndiTorpor', 'IndiVex', 'IndiLanguor',
    'IndiSlow', 'IndiParalysis', 'IndiGravity',
};
local function inheritIndi(worn, own, fileSets)
    local inherited = {};
    local family = fileSets.Indi;
    if (type(family) ~= 'table') then return inherited; end
    for _, name in ipairs(indiSpells) do
        for slot, piece in pairs(family) do
            if (isSlot(slot)) and (not (own[name] and own[name][slot])) then
                worn[name] = worn[name] or {};
                worn[name][slot] = (type(piece) == 'table') and copy(piece) or piece;
                inherited[name] = inherited[name] or {};
                inherited[name][slot] = true;
            end
        end
    end
    return inherited;
end

-- Tag only generated slots, without adding private fields to the profile's item entries.
-- Weak keys let temporary combined sets be collected between refreshes.
profile.MarkSources = function(sets, own, built, inherited)
    ctx.vana.SetSources = setmetatable({}, { __mode = 'k' });
    for name, set in pairs(sets) do
        local source = ctx.vana.SetSources[set] or {};
        for slot, entry in pairs(set) do
            if (built[name] and built[name][slot] == entry) and
               (not (own[name] and own[name][slot])) and
               (not (inherited and inherited[name] and inherited[name][slot])) then
                source[slot] = entry;
            end
        end
        ctx.vana.SetSources[set] = source;
    end
end

-- The running profile's sets read out of its file again and merged: filled into the same tables the
-- profile's own handlers hold (profile.Sets) and the window reads (gVana.Sets), so both see the change.
profile.Refresh = function(api)
    if (ctx.profile == nil) or (not api.IsOurs(ctx.profile.FilePath)) then
        return false;
    end
    local p = run(ctx.profile.FilePath);
    if (p == nil) then
        print(chat.header('vanagear') .. chat.error('Your profile did not load: ' .. tostring(ctx.profile.FilePath)));
        return false;
    end
    local fileSets = (type(p.Sets) == 'table') and p.Sets or {};
    local built = api.PlayerBuilt((type(p.Built) == 'table') and p.Built or {});
    local worn, own, names = api.Merge(fileSets, built, ctx.core.Underlay());
    local inherited;
    if (ctx.profile.VgTemplate) and (ctx.profile.VgJob == 'GEO') then
        inherited = inheritIndi(worn, own, fileSets);
    end

    -- Main/Sub keep their existing weapons-off policy. Range/Ammo are ordinary per-set choices.
    -- Retain legacy WeaponPick.Range in prefs, but never enforce it across sets.
    local picks = {};
    if (not ctx.vana.Prefs.Weapons) then
        local chosen = (ctx.vana.Prefs.WeaponPick or {})[ctx.profile.VgJob or ''] or {};
        for name, set in pairs(worn) do
            for _, slot in ipairs({ 'Main', 'Sub' }) do
                set[slot] = chosen[slot];
                if (own[name] ~= nil) then own[name][slot] = nil; end
                if (chosen[slot] ~= nil) then picks[string.lower(chosen[slot])] = true; end
            end
        end
    end
    ctx.vana.WeaponPicks = picks;

    local target = (type(ctx.profile.Sets) == 'table') and ctx.profile.Sets or {};
    for k in pairs(target) do target[k] = nil; end
    for k, v in pairs(fileSets) do target[k] = v; end
    for k, v in pairs(worn) do target[k] = v; end
    ctx.profile.Sets = target;

    for k in pairs(ctx.vana.Sets) do ctx.vana.Sets[k] = nil; end
    for k, v in pairs(worn) do ctx.vana.Sets[k] = v; end
    ctx.vana.Built = built;
    ctx.vana.Own = own;
    ctx.vana.FileSets = fileSets;
    ctx.vana.FileNames = names;
    api.MarkSources(worn, own, built, inherited);
    ctx.vana.Commands = (type(p.Commands) == 'table') and p.Commands or nil;
    return true;
end

return profile;
