--[[
    pieces: what the game itself knows about a piece of gear: its name, its description, which of your bags it is in, and
    the augments on your own copies. Nothing here asks the server.

    pieces.name(id) -> text
    pieces.text(id) -> the game's own description, or nil
    pieces.copies(id) -> { { bag = 'Wardrobe 3', augments = { 'STR+5', ... } }, ... }, only bags a Trust can use
    pieces.place(id) -> 'Inventory and Wardrobe 3', or nil when you don't carry it
]]
local WORDS = require('augments');

local pieces = {};

local BAGS = { { 0, 'Inventory' }, { 8, 'Wardrobe' }, { 10, 'Wardrobe 2' }, { 11, 'Wardrobe 3' }, { 12, 'Wardrobe 4' },
    { 13, 'Wardrobe 5' }, { 14, 'Wardrobe 6' }, { 15, 'Wardrobe 7' }, { 16, 'Wardrobe 8' } };

-- The game's text is ShiftJIS with its own pictures for the elements. These are all the symbols its item text uses.
local SYMBOLS = {
    ['\239\31'] = 'Fire', ['\239\32'] = 'Ice', ['\239\33'] = 'Wind', ['\239\34'] = 'Earth',
    ['\239\35'] = 'Lightning', ['\239\36'] = 'Water', ['\239\37'] = 'Light', ['\239\38'] = 'Dark',
    ['\129\64'] = ' ', ['\129\69'] = '- ', ['\129\96'] = '~', ['\129\154'] = '*', ['\129\203'] = '<->', ['\129\204'] = '->',
};
local function plain(text)
    return (text:gsub('[\129-\159\224-\252].', function (pair) return SYMBOLS[pair] or ''; end):gsub('[\127-\255]', ''));
end
pieces.plain = plain;

local known = {};
local function item(id)
    if known[id] == nil then
        local res = AshitaCore:GetResourceManager():GetItemById(id);
        if not res then return nil; end
        local text = res.Description and res.Description[1];
        known[id] = { name = plain(res.Name[1] or ''), text = text and text ~= '' and plain(text) or nil };
    end
    return known[id];
end

function pieces.name(id)
    local i = item(id);
    return i and i.name ~= '' and i.name or 'Item ' .. id;
end

function pieces.text(id)
    local i = item(id);
    return i and i.text;
end

-- The augments the server counts, in the game's words. Kinds it stores but does not apply (paths, shields) are left out.
-- Each is two bytes: for most, an 11-bit number and a 5-bit level; for Delve and Geas Fete, one byte each.
local function augments(extra)
    local out, at, total = {}, {}, {};
    if type(extra) ~= 'string' or #extra < 12 then return out; end
    local kind, flag = extra:byte(1, 2);
    if kind ~= 2 and kind ~= 3 then return out; end
    local delve = bit.band(flag, 0x20) ~= 0;
    if delve and kind ~= 2 or not delve and (flag == 131 or bit.band(flag, 0x88) ~= 0) then return out; end
    for i = 1, delve and 3 or bit.band(flag, 0x40) ~= 0 and 4 or 5 do
        local low, high = extra:byte((delve and 5 or 1) + i * 2, (delve and 6 or 2) + i * 2);
        local id, level = low, high;
        if not delve then id, level = low + (high % 8) * 256, math.floor(high / 8); end
        for _, a in ipairs(id ~= 0 and (delve and WORDS.delve or WORDS.basic)[id] or {}) do
            if not at[a[1]] then
                out[#out + 1] = a;
                at[a[1]] = true;
            end
            total[a[1]] = (total[a[1]] or 0) + (level + a[2]) * a[3];
        end
    end
    for i, a in ipairs(out) do
        local value = total[a[1]];
        out[i] = a[1] .. (value > 0 and '+' or '') .. (value ~= 0 and value or '') .. (a[4] and value ~= 0 and '%' or '');
    end
    return out;
end
pieces.augments = augments;

local carried, readAt = {}, nil;
local function read()
    if readAt and os.clock() < readAt then return; end
    readAt, carried = os.clock() + 2, {};
    local inventory = AshitaCore:GetMemoryManager():GetInventory();
    for _, bag in ipairs(BAGS) do
        for index = 1, math.min(inventory:GetContainerCountMax(bag[1]), 80) do
            local i = inventory:GetContainerItem(bag[1], index);
            if i and i.Id > 0 and i.Id ~= 65535 and i.Count > 0 then
                carried[i.Id] = carried[i.Id] or {};
                table.insert(carried[i.Id], { bag = bag[2], extra = i.Extra });
            end
        end
    end
end

function pieces.copies(id)
    read();
    local list = carried[id] or {};
    for _, c in ipairs(list) do c.augments = c.augments or augments(c.extra); end
    return list;
end

function pieces.place(id)
    local names, seen = {}, {};
    for _, c in ipairs(pieces.copies(id)) do
        if not seen[c.bag] then names[#names + 1] = c.bag; end
        seen[c.bag] = true;
    end
    if #names < 3 then return names[1] and table.concat(names, ' and '); end
    local last = table.remove(names);
    return table.concat(names, ', ') .. ' and ' .. last;
end

return pieces;
