local ctx = require('vg.context');
local ui = require('vg.window_ui');
local imgui, vd = ui.imgui, ui.vd;
local mine = require('vg.mine');
local core = require('vg.core');
local bags = require('vg.bags');
local use = require('vg.use');

local newSet = { '' };
local setNote = nil;
-- The set names in the order the list shows them: everything else, then the spell sets.
local function sortedNames()
    local names, spells = {}, {};
    for name in pairs(ctx.vana.Sets) do
        local ex = ctx.vana.Explain[name];
        if (ex ~= nil) and (ex.spell ~= nil) then spells[#spells + 1] = name; else names[#names + 1] = name; end
    end
    table.sort(names);
    table.sort(spells);
    return names, spells;
end

-- The pieces the player carries that can go in this slot now, one per name. The support job's
-- gear is offered too: on Vanadreams the player's own sets are where it gets worn.
local function choices(slot)
    local list, seen = {}, {};
    local excluded = { job = 0, level = 0, race = 0 };
    for _, p in ipairs(ctx.vana.Pieces) do
        local ok, why = bags.CanWear(p, slot, ctx.vana.Who, true);
        if (ok and not seen[p.Name]) then
            seen[p.Name] = true;
            list[#list + 1] = p.Name;
        elseif (excluded[why]) then
            excluded[why] = excluded[why] + 1;
        end
    end
    if (#list == 0) then imgui.TextDisabled('No eligible gear for this slot in the scanned bags.'); end
    if (excluded.job + excluded.level + excluded.race > 0) then
        imgui.TextDisabled(ui.locale.Format('Excluded pieces by job %d / level %d / race %d', excluded.job, excluded.level, excluded.race));
    end
    table.sort(list);
    return list;
end

local reasons = {
    failed = 'Build error. Check the chat log and retry /vg build.',
    held = 'No slots were available for this set. Check slot locks.',
    noGear = 'No eligible gear in the scanned bags for the slots this set uses.',
    noPick = 'Eligible gear was found, but the builder chose no pieces with these weights.',
};

local function hint()
    local name = mine.SetName(newSet[1]);
    if (name == '') then
        name = 'Tp_Default';
        if (ctx.vana.Sets[name]) then
            imgui.TextWrapped('Choose Engaged for melee gear. To stop idle Regen and Refresh swaps, choose Settings > Standing > Plain.');
            return;
        end
    end
    local reason = reasons[(ctx.vana.Skipped or {})[name:lower()]];
    if (ctx.vana.Sets[name]) then reason = 'Already available. Select it in the list.';
    elseif (core.PureLac() and ctx.vana.Built[name]) then reason = 'Built sets are hidden. Use /vg underlay on to include them.';
    elseif (not ctx.vana.Skipped) then reason = 'No build details yet. Run /vg build.';
    elseif (not reason) then reason = 'Outside the last build plan. Check job, level and learned spells, or save your own set.'; end
    imgui.TextWrapped(mine.Label(name) .. ' - ' .. ui.locale.Text(reason));
end

local function pieceName(entry)
    if (type(entry) == 'table') then return entry.Name; end
    return entry;
end

-- The right pane: every slot of the selected set, each one a list to pick a piece from.
local function renderSlots(name)
    if (not name) then
        imgui.TextWrapped('No active sets. Run /vg build or use New set to save what you wear.');
        return;
    end
    local ex = ctx.vana.Explain[name];
    local set = ctx.vana.Sets[name] or {};
    local own = ctx.vana.Own[name] or {};
    local built = ctx.vana.Built[name] or {};
    local yours = next(own) ~= nil;
    vd.Eyebrow(mine.Label(name) .. ((ex and ex.weaponskill) and ('  (' .. ex.weaponskill .. ')') or '')
        .. ((ex and ex.spell) and '  (goes on as you cast it)' or ''));
    imgui.SameLine();
    imgui.TextDisabled(yours and (ctx.vana.Built[name] and '  built, with your changes' or '  your own set') or '  built');
    -- lock the look to this set: the swaps still happen, nobody sees them
    local looked = { core.LookSet() == name };
    if (imgui.Checkbox('Lock my look to this set (the swaps stop showing)##vg_look_' .. name, looked)) then
        if (looked[1]) then
            if (core.SetLook(name)) then ui.note = ('Your look is locked to ' .. mine.Label(name) .. '. Untick, or /vg look off, to unlock.');
            else ui.note = ('Could not lock the look to ' .. mine.Label(name) .. '.'); end
        else
            core.SetLook(nil);
            ui.note = ('Look unlocked.');
        end
    end
    imgui.Separator();
    for slot = 1, 16 do
        local slotName = ctx.data.Constants.EquipSlotNames[slot];
        local entry = pieceName(set[slotName]);
        if (slotName == 'Range') then
            local legacy = ((ctx.vana.Prefs.WeaponPick or {})[ctx.vana.Who and ctx.vana.Who.JobName or ''] or {}).Range;
            if (legacy ~= nil) then
                imgui.TextWrapped('Previous every-set Range pick: ' .. legacy .. '. No longer forced; choose it below to save it in this set.');
            end
        end
        local ranks = ex and ex.ranks[slot];
        imgui.Text(string.format('%-6s', slotName));
        imgui.SameLine(80);
        if (slot <= 2) and (not ctx.vana.Prefs.Weapons) then
            -- one weapon per slot for the job, worn in every set; nothing else ever changes it
            local picked = ((ctx.vana.Prefs.WeaponPick or {})[ctx.vana.Who and ctx.vana.Who.JobName or ''] or {})[slotName];
            imgui.PushItemWidth(260);
            if (imgui.BeginCombo('##vg_slot_' .. slotName, picked or '(left alone)', ImGuiComboFlags_None)) then
                if (imgui.Selectable('Leave it alone##vg_wnone_' .. slotName, picked == nil)) then
                    core.SetWeaponPick(slotName, nil);
                end
                if (imgui.Selectable('Nothing (take it off)##vg_wrem_' .. slotName, picked == 'remove')) then
                    core.SetWeaponPick(slotName, 'remove');
                end
                for _, piece in ipairs(choices(slot)) do
                    if (imgui.Selectable(piece .. '##vg_wpick_' .. slotName, picked == piece)) then
                        core.SetWeaponPick(slotName, piece);
                    end
                end
                imgui.EndCombo();
            end
            imgui.PopItemWidth();
            imgui.SameLine();
            imgui.TextDisabled('every set');
        elseif (ctx.vana.Held[slot] ~= nil) and (not own[slotName]) then
            imgui.TextDisabled(ctx.vana.Held[slot]);
        else
            imgui.PushItemWidth(260);
            local preview = (entry or '(nothing)') .. (own[slotName] and '  *' or '');
            if (imgui.BeginCombo('##vg_slot_' .. slotName, preview, ImGuiComboFlags_None)) then
                local builtPiece = pieceName(built[slotName]);
                if (imgui.Selectable('Built: ' .. (builtPiece or 'nothing') .. '##vg_built_' .. slotName, not own[slotName])) then
                    mine.SetSlot(name, slotName, nil);
                end
                if (imgui.Selectable('Nothing (take it off)##vg_none_' .. slotName, own[slotName] and entry == 'remove')) then
                    mine.SetSlot(name, slotName, 'remove');
                end
                for _, piece in ipairs(choices(slot)) do
                    if (imgui.Selectable(piece .. '##vg_pick_' .. slotName, own[slotName] and entry == piece)) then
                        mine.SetSlot(name, slotName, piece);
                    end
                end
                imgui.EndCombo();
            end
            imgui.PopItemWidth();
            if (not own[slotName]) and (ranks ~= nil) and (ranks[1] ~= nil) then
                imgui.SameLine();
                vd.Status(string.format('+%.1f', ranks[1].gain), vd.Ok);
                if (imgui.IsItemHovered()) and (ranks[2] ~= nil) then
                    local lines = {};
                    for i = 2, math.min(4, #ranks) do
                        lines[#lines + 1] = string.format('%s  +%.1f', ranks[i].c.piece.Name, ranks[i].gain);
                    end
                    imgui.SetTooltip('Behind it:\n' .. table.concat(lines, '\n'));
                end
            end
        end
    end
    imgui.Separator();
    if (vd.Button('Put this set on me', nil, true)) then
        -- on once, from your profile; your profile's own swaps carry on from there
        use.WearOnce(name, set);
        setNote = 'Put ' .. name .. ' on. Your profile swaps as usual from here (/vg wear ' .. name .. ' keeps it on).';
    end
    if (ctx.vana.Built[name] ~= nil) then
        imgui.SameLine();
        if (vd.Button('Put the built set on me')) then
            use.WearBuilt(name);
            setNote = 'Put the built ' .. name .. ' on, without your picks. Your sets are as they were.';
        end
    end
    imgui.SameLine();
    if (vd.Button("Save what I'm wearing to this set")) then
        local ok = mine.SaveSet(name);
        setNote = ok and (name .. ' now holds what you wear.') or ui.locale.Format('Could not save %s to your profile.', name);
    end
    if (mine.CanUndo(name)) then
        imgui.SameLine();
        if (vd.Button('Undo my last change')) then
            mine.Undo(name);
            setNote = 'Your last change to ' .. name .. ' is taken back.';
        end
    end
    if (yours) then
        imgui.SameLine();
        if (vd.Button(ctx.vana.Built[name] and 'Clear my picks' or 'Delete this set')) then
            mine.RemoveSet(name);
            setNote = ctx.vana.Built[name] and ('Your picks in ' .. name .. ' are cleared; the built set fills it. Undo brings them back.') or (name .. ' deleted.');
        end
    end
    imgui.TextDisabled('* = your pick. Name a set after an ability, weaponskill or spell and it goes on for it.');
end

local function footer(window)
    imgui.Separator();
    imgui.PushItemWidth(160);
    if (imgui.InputText('##vg_new_set', newSet, 64)) then setNote = nil; end
    imgui.PopItemWidth();
    imgui.SameLine();
    if (vd.Button('New set', nil, true)) then
        local name = mine.SetName(newSet[1]);
        local selectSet = false;
        if (name == '') then
            setNote = 'Type a name first.';
        elseif (ctx.vana.Sets[name] ~= nil) and (not mine.Dressing) then
            selectSet = true;
            setNote = name .. ' is already a set: change its slots on the right.';
        else
            local ok, _, count = mine.SaveSet(name);
            if (ok) then
                selectSet = true;
                newSet[1] = '';
                setNote = string.format('%s saved from what you wear (%d pieces). Change any slot on the right.', name, count or 0);
            else
                setNote = ui.locale.Format('Could not save %s to your profile.', name);
            end
        end
        if (selectSet) then
            window.Selected = name;
            window.ShowSets, window.Mine, window.Command = true, false, nil;
        end
    end
    imgui.SameLine();
    if (vd.Button(mine.Dressing and 'Swap again' or 'Dress')) then
        mine.Dress(not mine.Dressing);
        setNote = mine.Dressing and 'Swapping paused: put gear on, type a name and press New set (or /vg save <name>).' or nil;
    end
    imgui.TextWrapped(setNote or 'Type a missing set name to see why. New set saves your worn gear.');
end

return { hint = hint, names = sortedNames, slots = renderSlots, footer = footer };
