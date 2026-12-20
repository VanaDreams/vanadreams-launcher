local ctx = require('vg.context');
local locale = require('vg.i18n');
local bags = require('vg.bags');
-- Lua commands shared by the window and the job profile's profile.Scripts table.
-- A script receives vg and the arguments after its command word.
local scripts = {};
local use = require('vg.use');
local running = nil;
local api = {};

local function say(message)
    local chat = locale.Chat(_G.chat);
    print(chat.header('vanagear') .. chat.message(message));
end

api.wait = function(seconds)
    assert(type(seconds) == 'number' and seconds >= 0, 'wait needs a nonnegative number');
    coroutine.yield({ untilTime = os.clock() + seconds });
end

api.command = function(line)
    assert(type(line) == 'string', 'command needs a string');
    AshitaCore:GetChatManager():QueueCommand(1, line);
end

api.equip = function(slot, item)
    running.pending = running.pending or {};
    running.pending[slot] = item;
    ctx.func.ForceEquip(slot, item);
end

-- Equip any usable item by its /vg word, wait its equip delay, then use it.
-- Returns whether /item was sent. A script can decide what to do on failure.
api.use = function(word)
    if use.Busy() then say('Equipment action already running.'); return false; end
    if not use.Start(string.lower(word or '')) then say('No usable item for ' .. tostring(word)); return false; end
    if (not use.Busy()) then return false; end
    running.usingItem = true;
    while (use.Busy()) do coroutine.yield({}); end
    running.usingItem = false;
    return use.Result() == true;
end

local function resolve(name)
    if type(name) == 'table' then return name, name; end
    for _, sets in ipairs({ (ctx.profile and ctx.profile.Sets) or {}, ctx.vana.Sets or {} }) do
        for key, value in pairs(sets) do
            if type(key) == 'string' and key:lower() == name:lower() and type(value) == 'table' and next(value) then
                return value, key;
            end
        end
    end
    error('Missing or empty set ' .. name);
end

local function slotId(slot)
    local id = ctx.data.GetEquipSlot(slot);
    assert(id and id >= 1 and id <= 16, 'Unknown slot ' .. tostring(slot));
    return id;
end

-- Read actual inventory locations. The normal equipment display can include pending packets.
local function readSlot(id)
    local inv = AshitaCore:GetMemoryManager():GetInventory();
    local e = inv:GetEquippedItem(id - 1);
    assert(e and e.Index, 'Equipment unavailable');
    local bag, index = bit.band(bit.rshift(e.Index, 8), 255), bit.band(e.Index, 255);
    if index == 0 then return nil; end
    local item = inv:GetContainerItem(bag, index);
    if not item or item.Id == 0 or item.Id == 65535 or item.Count == 0 then return nil; end
    return item, bag;
end

local function matches(set)
    local checked = false;
    for slot, value in pairs(set) do
        local id = ctx.data.GetEquipSlot(slot);
        if id and id > 0 and id <= 16 then
            local wanted = ctx.equip.MakeItemTable(value);
            assert(wanted and wanted.Name, 'Expected a single item for ' .. slot);
            if wanted.Name ~= 'ignore' then
                checked = true;
                local item, bag = readSlot(id);
                if not item then
                    if wanted.Name ~= 'remove' then return false; end
                elseif not ctx.equip.CheckItemMatch(bag, item, wanted) then return false; end
            end
        end
    end
    assert(checked, 'No equipment slots to confirm');
    return true;
end

api.hasItem = function(name) return ctx.vana.Carries(name) end
api.hasPet = function() return ctx.data.GetPet() ~= nil end
api.hasBuff = function(name) return ctx.data.GetBuffCount(name) > 0 end
api.equipSet = function(name)
    local set = resolve(name);
    running.pending = {};
    for k,v in pairs(set) do running.pending[k] = v; end
    ctx.func.ForceEquipSet(set);
end
api.waitEquipped = function(name, timeout)
    local set = name and resolve(name) or assert(running.pending, 'No pending set');
    local deadline = os.clock() + (timeout or 8);
    while not matches(set) do
        assert(os.clock() < deadline, 'Equipment confirmation timed out');
        coroutine.yield({});
    end
    return true;
end

api.waitAction = function(kind, timeout)
    local deadline = os.clock() + (timeout or 15);
    local started = false;
    running.watch = {kind=kind};
    while true do
        local action;
        if kind == 'Pet' then action = ctx.data.GetPetAction(); else action = ctx.data.GetAction(); end
        if action and (not kind or kind == 'Pet' or action.ActionType == kind) then started = true;
        elseif started or running.watch.seen then running.watch = nil; return true; end
        if os.clock() >= deadline then
            say('Action timed out.'); running.watch = nil; return false;
        end
        coroutine.yield({});
    end
end

local snapshots = {};
api.snapshot = function(key) running.bank = assert(key); end
api.saveEquipment = function(...)
    local slots = {...};
    if #slots == 0 then slots = ctx.data.Constants.EquipSlotNames; end
    local saved = {};
    for _, slot in ipairs(slots) do
        local id = slotId(slot);
        local item, bag = readSlot(id);
        local key = ctx.data.Constants.EquipSlotNames[id];
        if item then
            local resource = AshitaCore:GetResourceManager():GetItemById(item.Id);
            local name = bags.ItemName(resource);
            saved[key] = bags.EquipEntry({Name=name, Bag=bag, Item=item});
        else saved[key] = 'remove'; end
    end
    local key = running.bank or 'default';
    snapshots[key] = { set=saved, owner=ctx.state.PlayerName, profile=ctx.profile };
    return saved;
end

api.lock = function(...)
    for _, slot in ipairs({...}) do
        local id = slotId(slot);
        if not ctx.state.Disabled[id] then running.locks[id] = true; ctx.func.Disable(id); end
    end
end
api.unlock = function(...)
    local slots = {...};
    if #slots == 0 then for id in pairs(running.locks) do slots[#slots+1] = id; end end
    for _, slot in ipairs(slots) do
        local id = slotId(slot);
        if running.locks[id] then ctx.func.Enable(id); running.locks[id] = nil; end
    end
end
api.restore = function() api.unlock(); running.pending = nil; end
api.restoreEquipment = function()
    local key = running.bank or 'default';
    local snapshot = snapshots[key];
    assert(snapshot and snapshot.owner == ctx.state.PlayerName and snapshot.profile == ctx.profile, 'No saved equipment for this profile');
    api.restore();
    api.equipSet(snapshot.set);
    api.waitEquipped();
    snapshots[key] = nil;
end
api.hold = function(name, armourOnly)
    local set, key = resolve(name);
    use.Wear(key, set, armourOnly);
end
api.release = function(name)
    if not name or (use.Worn() or ''):lower() == name:lower() then use.Wear(nil); end
end

local function petAbility(fn, ...)
    assert(not use.Busy(), 'Equipment action already running');
    fn(...);
    assert(use.Busy(), 'Pet supply unavailable');
    running.usingItem = true;
    while use.Busy() do coroutine.yield({}); end
    running.usingItem = false;
end
api.call = function(jug, loyal) petAbility(use.Call, loyal and 'Bestial Loyalty' or 'Call Beast', jug or '') end
api.reward = function(food) petAbility(use.Reward, food or '') end

scripts.Apply = function()
    if not running or running.profile ~= ctx.profile then return; end
    if running.watch then
        local kind = running.watch.kind;
        local action = ctx.data.GetAction();
        if action and (not kind or kind == action.ActionType) then running.watch.seen = true; end
    end
    if running.pending then ctx.func.EquipSet(running.pending); end
end
scripts.Compile = function(body)
    local chunk, err = loadstring('return function(vg, args)\n' .. body .. '\nend', '@VanaGear-command');
    if not chunk then return nil, err; end
    return chunk();
end
local defaults = require('vg.default_commands');

local function lookup(word)
    for name, fn in pairs((ctx.profile and ctx.profile.Scripts) or {}) do
        if type(name) == 'string' and string.lower(name) == word and type(fn) == 'function' then return fn; end
    end
    if defaults[word] then return assert(scripts.Compile(defaults[word])); end
end

scripts.Run = function(word, args, body)
    word = string.lower(word or '');
    local fn, err;
    if body then fn, err = scripts.Compile(body); if not fn then say(err); return true; end
    else fn = lookup(word); end
    -- Any carried usable item can still be called by its generated word.
    if (fn == nil) and (use.Words()[word] ~= nil) then
        fn = function(vg) return vg.use(word); end;
    end
    if (fn == nil) then return false; end
    if (running ~= nil) then say('Your script ' .. running.word .. ' is still going.'); return true; end
    running = { locks = {}, profile = ctx.profile, word = word, thread = coroutine.create(fn), args = args or {}, at = 0 };
    return true;
end

scripts.Tick = function()
    if not running then return; end
    if running.profile ~= ctx.profile then scripts.Stop(); return; end
    if os.clock() < running.at then return; end
    local current = running;
    local ok, pause = coroutine.resume(current.thread, api, current.args);
    if (not ok) then
        say('Your script ' .. current.word .. ' stopped: ' .. tostring(pause));
        api.restore(); running = nil;
    elseif (coroutine.status(current.thread) == 'dead') then
        api.restore(); running = nil;
    elseif (type(pause) == 'table') and (pause.untilTime ~= nil) then
        current.at = pause.untilTime;
    end
end

scripts.Stop = function()
    if (running == nil) then return false; end
    api.restore();
    if (running.usingItem) then use.Cancel(); end
    say('Your script ' .. running.word .. ' stopped.');
    running = nil;
    return true;
end

return scripts;
