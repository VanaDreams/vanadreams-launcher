local ctx = require('vg.context');
local chat = require('vg.i18n').Chat(chat);
--[[
    vanagear: gear used from the slot (Warp Ring, Empress Band, Capacity Ring, Dim. Rings).

    /vg warp puts the ring on, holds the slot for as long as the server makes you wear it before
    it can be used (item_usable useDelay), uses it, holds it through the activation, and then
    gives the slot back to the sets. The same as Ferrin's BST profile does, for any usable piece
    the player carries. Which word calls which piece comes from vg\lists.lua or the first word
    of the piece's name.
]]--

local lists = require('vg.lists');
local vdata = require('vg.data');

local use = {};

local active = nil;   -- { label, piece and slot or set, phase, at, command, kind }
local result = nil;   -- whether the last item command was sent

use.Busy = function() return active ~= nil; end
use.Result = function() return result; end
use.Cancel = function() active = nil; result = false; end

-- word -> piece, for every usable piece the player carries
use.Words = function()
    local words = {};
    for _, p in ipairs(ctx.vana.Pieces) do
        if (p.Server.use ~= nil) then
            local word = lists.UseWords[p.Name] or string.lower(string.match(p.Name, '^[%w\']+') or p.Name);
            word = string.gsub(word, '[^%w]', '');
            if (words[word] == nil) then
                words[word] = p;
            end
        end
    end
    return words;
end

local function slotFor(piece)
    local bits = piece.Server.slot;
    if (bit.band(bits, 0x4000) ~= 0) then return 'Ring2'; end
    if (bit.band(bits, 0x2000) ~= 0) then return 'Ring1'; end
    if (bit.band(bits, 0x1000) ~= 0) then return 'Ear2'; end
    if (bit.band(bits, 0x0800) ~= 0) then return 'Ear1'; end
    for i = 16, 1, -1 do
        if (bit.band(bits, vdata.SlotBit[i]) ~= 0) then
            return ctx.data.Constants.EquipSlotNames[i];
        end
    end
    return nil;
end

-- Read the client's confirmed equipment location. gData.GetEquipment() also
-- includes the equip sender's short-lived, optimistic packet cache.
local function confirmed(piece, slot, stack)
    local slotIndex = ctx.data.GetEquipSlot(slot);
    if (slotIndex == 0) then return false; end
    local inventory = AshitaCore:GetMemoryManager():GetInventory();
    local equipped = inventory:GetEquippedItem(slotIndex - 1);
    if (equipped == nil) or (equipped.Index == nil) then return false; end
    local index = bit.band(equipped.Index, 0x00FF);
    local bag = bit.rshift(bit.band(equipped.Index, 0xFF00), 8);
    -- Identical consumable stacks are interchangeable. Rings need the exact copy.
    if (index == 0) or ((not stack) and ((index ~= piece.Index) or (bag ~= piece.Bag))) then return false; end
    local item = inventory:GetContainerItem(bag, index);
    return item ~= nil and item.Id == piece.Id and item.Count > 0;
end

use.Start = function(word)
    local words = use.Words();
    local piece = words[word];
    if (piece == nil) then
        return false;
    end
    if (active ~= nil) then
        print(chat.header('vanagear') .. chat.message(active.label .. ' is still going.'));
        return true;
    end
    result = false;
    local slot = slotFor(piece);
    if (slot == nil) then
        print(chat.header('vanagear') .. chat.message(piece.Name .. ' has no usable equipment slot.'));
        return true;
    end
    ctx.func.ForceEquip(slot, piece.Equip);
    result = nil;
    active = { label = piece.Name, piece = piece, slot = slot, phase = 'equip', deadline = os.clock() + 8,
        command = '/item "' .. piece.Name .. '" <me>', kind = 'Item' };
    print(chat.header('vanagear') .. chat.message('Equipping ' .. piece.Name .. ', then waiting for its use delay.'));
    return true;
end

-- ---------------------------------------------------------------- Beastmaster jugs and pet food

local function say(text)
    print(chat.header('vanagear') .. chat.message(text));
end

-- Jugs are the ammo only Beastmaster can equip; pet food is the ammo named Pet Food, Pet Fd.,
-- Pet Roborant or Pet Poultice.
local function isJug(p)
    return (p.Server.slot == 8) and (p.Server.jobs == 256) and (p.Server.skill == 0);
end

local function isFood(p)
    return (p.Server.slot == 8) and (string.find(string.lower(p.Name), '^pet ') ~= nil);
end

local function bare(s)
    return (string.gsub(string.lower(s or ''), '[^%w]', ''));
end

-- what the player carries of one kind, one entry per item name, lowest level first
local function carried(test)
    local list, seen = {}, {};
    for _, p in ipairs(ctx.vana.Pieces) do
        if (test(p)) and (not seen[p.Name]) then
            seen[p.Name] = true;
            list[#list + 1] = p;
        end
    end
    table.sort(list, function(a, b)
        if (a.Server.level ~= b.Server.level) then return a.Server.level < b.Server.level; end
        return a.Name < b.Name;
    end);
    return list;
end

use.Jugs = function() return carried(isJug); end
use.Foods = function() return carried(isFood); end

-- the carried piece whose name holds the word: an exact name first, then the start of a word
local function find(list, word)
    local w = bare(word);
    if (w == '') then return nil; end
    for _, p in ipairs(list) do
        if (bare(p.Name) == w) then return p; end
    end
    for _, p in ipairs(list) do
        if bare(p.Name):gsub('^petfood', ''):gsub('^petfd', '') == w then return p; end
    end
    local match;
    for _, p in ipairs(list) do
        local name = bare(p.Name);
        if string.find(name, w, 1, true) then
            if match then match = false; break; end
            match = p;
        end
    end
    return match or nil;
end

local function names(list)
    local out = {};
    for _, p in ipairs(list) do out[#out + 1] = p.Name; end
    return (#out > 0) and table.concat(out, ', ') or 'none';
end

local function ammoThen(piece, ability)
    if (ctx.vana.Who and piece.Server.level > ctx.vana.Who.Level) then
        say(piece.Name .. ' requires level ' .. piece.Server.level .. '.');
        return;
    end
    if (active ~= nil) then
        say(active.label .. ' is still going.');
        return;
    end
    ctx.func.ForceEquip('Ammo', piece.Equip);
    active = { label = piece.Name, piece = piece, slot = 'Ammo', phase = 'equip', deadline = os.clock() + 8,
        command = '/ja "' .. ability .. '" <me>', kind = 'Ability' };
    say(string.format('%s in, then %s.', piece.Name, ability));
end

-- /vg call [jug], /vg loyal [jug]. With no jug, the last one called, while you still carry it.
use.Call = function(ability, word)
    local jugs = use.Jugs();
    local piece;
    if (word ~= nil) and (word ~= '') then
        piece = find(jugs, word);
        if (piece == nil) then
            say(string.format('No unique jug matching "%s". You carry: %s.', word, names(jugs)));
            return;
        end
    else
        piece = find(jugs, ctx.vana.Prefs.Jug);
        if (piece == nil) then
            say('Which jug? /vg ' .. ((ability == 'Call Beast') and 'call' or 'loyal') .. ' <jug>. You carry: ' .. names(jugs) .. '.');
            return;
        end
    end
    if (ctx.vana.Prefs.Jug ~= piece.Name) then
        ctx.vana.Prefs.Jug = piece.Name;
        ctx.core.SavePrefs();
    end
    ammoThen(piece, ability);
end

-- /vg with <set> <command>: put the set on, send the command, keep the set on until the action is
-- done, then give the gear back. /vg with lizard /ja "Bestial Loyalty" <me>
local kinds = { ['/ja'] = 'Ability', ['/jobability'] = 'Ability', ['/pet'] = 'Ability', ['/ma'] = 'Spell',
    ['/magic'] = 'Spell', ['/ws'] = 'Weaponskill', ['/weaponskill'] = 'Weaponskill', ['/item'] = 'Item',
    ['/ra'] = 'Ranged', ['/range'] = 'Ranged' };

use.With = function(name, set, command)
    if (active ~= nil) then
        say(active.label .. ' is still going.');
        return;
    end
    ctx.func.ForceEquipSet(set);
    local first = string.lower(string.match(command, '^(%S+)') or '');
    active = { label = name, set = set, phase = 'wait', at = os.clock() + 1, command = command, kind = kinds[first] or 'Ability' };
    say(string.format('%s on, then %s', name, command));
end

-- Words for the pet foods that do something other than heal.
local foodWords = { debuff = { 'Pet Roborant', 'Pet Poultice' }, erase = { 'Pet Roborant', 'Pet Poultice' },
    cure = { 'Pet Roborant', 'Pet Poultice' }, roborant = { 'Pet Roborant' }, poultice = { 'Pet Poultice' } };

-- /vg reward [food]. With no food, the strongest biscuit you can use at your level.
use.Reward = function(word)
    local foods = use.Foods();
    local piece;
    local w = bare(word);
    if (w == '') then
        local level = ctx.vana.Who and ctx.vana.Who.Level or 99;
        for _, p in ipairs(foods) do
            if (string.find(bare(p.Name), '^petf')) and (p.Server.level <= level) then piece = p; end
        end
    elseif (foodWords[w] ~= nil) then
        for _, name in ipairs(foodWords[w]) do
            piece = piece or find(foods, name);
        end
    else
        piece = find(foods, word);
    end
    if (piece == nil) then
        say(string.format('No pet food%s. You carry: %s.', (w ~= '') and (' matching "' .. word .. '"') or '', names(foods)));
        return;
    end
    ammoThen(piece, 'Reward');
end

-- /vg wear <name>: one of your own sets, kept on over the built sets until /vg wear off. The set is
-- read out of the profile file by name each time, as LuAshitacast reads a set (vg\profile.lua);
-- the set handed in is used only when the profile has none by that name.
local worn = nil;   -- { name, set }

local function sourceSet()
    if (worn == nil) then return nil; end
    if (ctx.profile ~= nil) and (type(ctx.profile.Sets) == 'table') and (type(ctx.profile.Sets[worn.name]) == 'table') then
        return ctx.profile.Sets[worn.name];
    end
    return worn.set;
end

local function wornSet()
    local set = sourceSet();
    if not set or not worn.armourOnly then return set; end
    local armour = {};
    for k, v in pairs(set) do
        if k ~= 'Range' and k ~= 'Ammo' and k ~= 'Main' and k ~= 'Sub' then armour[k] = v; end
    end
    return armour;
end

use.Wear = function(name, set, armourOnly)
    worn = (set ~= nil) and { name = name, set = set, armourOnly = armourOnly } or nil;
    local now = wornSet();
    if (now ~= nil) then ctx.func.ForceEquipSet(now); end
end

-- The window's Wear it: the set put on once, read out of the profile file by name, as /vg equip does.
-- Nothing is held: your profile's rules take over at their next swap, so no set kept in vanagear's
-- memory fights the written lua (Lee, 24 Oct 2026: saving gear in memory to swap made it conflict with
-- the luas and glitch). /vg wear is the explicit hold, kept until /vg wear off.
use.WearOnce = function(name, set)
    local now = ((ctx.profile ~= nil) and (type(ctx.profile.Sets) == 'table') and (type(ctx.profile.Sets[name]) == 'table'))
        and ctx.profile.Sets[name] or set;
    if (now ~= nil) then ctx.func.ForceEquipSet(now); end
    return now ~= nil;
end

-- The window's Put the built set on me: the built set alone, without your picks, put on once. Read out
-- of the profile's built table (profile.Refresh); nothing held, as WearOnce.
use.WearBuilt = function(name)
    local now = (type(ctx.vana.Built) == 'table') and ctx.vana.Built[name] or nil;
    if (type(now) ~= 'table') then
        return false;
    end
    ctx.func.ForceEquipSet(now);
    return true;
end

use.Worn = function()
    return worn and worn.name;
end

-- Runs after the sets and the profile on every equip pass, so the slot stays held.
use.Tick = function(event)
    if (worn ~= nil) and ((event == nil) or (event == 'HandleDefault') or (event == 'HandleItem') or (event == 'HandleAbility')) then
        local now = wornSet();
        if (now ~= nil) then ctx.func.EquipSet(now); end
        if worn.armourOnly and event == 'HandleDefault' then
            -- Clear pending idle swaps without touching the rod or bait already equipped.
            ctx.func.Equip('Range', 'ignore');
            ctx.func.Equip('Ammo', 'ignore');
        end
    end
    local u = active;
    if (u == nil) then
        return;
    end
    local now = os.clock();
    local action = ctx.data.GetAction();
    if (u.phase == 'equip') then
        if (confirmed(u.piece, u.slot, u.kind == 'Ability')) then
            u.phase = 'wait';
            u.at = now + ((u.kind == 'Ability') and 0 or (u.piece.Server.use.delay + 0.5));
        elseif (now >= u.deadline) then
            result = false;
            active = nil;
            say(u.label .. ' did not equip; item use canceled.');
            return;
        end
    elseif (u.phase == 'wait') and (u.slot ~= nil) and (not confirmed(u.piece, u.slot, u.kind == 'Ability')) then
        -- The ring moved or was replaced during the use delay. Start the delay
        -- again only after the same physical item is confirmed in the slot.
        u.phase = 'equip';
        if (u.kind == 'Item') then u.deadline = now + 8; end
    elseif (u.phase == 'wait') then
        if (now >= u.at) then
            AshitaCore:GetChatManager():QueueCommand(1, u.command);
            if (u.kind == 'Item') and (u.slot ~= nil) then result = true; end
            u.phase = 'sent';
            u.at = now;
        end
    elseif (u.phase == 'sent') then
        if (action ~= nil) and (action.ActionType == u.kind) then
            u.phase = 'active';
        elseif ((u.kind == 'Ability') or (u.kind == 'Weaponskill')) and (now - u.at > 3) then
            -- a job ability can come and go between two passes; the slot was held long enough
            active = nil;
            return;
        elseif (now - u.at > 6) then
            active = nil;
            print(chat.header('vanagear') .. chat.message(u.label .. ' did not go (on its reuse timer?); gear given back.'));
            return;
        end
    elseif (u.phase == 'active') and (action == nil) then
        active = nil;
        print(chat.header('vanagear') .. chat.message(u.label .. ' done; gear given back.'));
        return;
    end
    if (u.set ~= nil) then
        ctx.func.EquipSet(u.set);
    else
        ctx.func.Equip(u.slot, u.piece.Equip);
    end
end

return use;
