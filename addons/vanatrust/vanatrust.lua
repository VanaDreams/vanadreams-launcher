addon.name = 'vanatrust';
addon.author = 'VanaDreams';
addon.version = '0.2.0';
addon.desc = 'Click-to-use controls for the VanaDreams Trust commands.';
addon.link = 'https://github.com/VanaDreams/vanadreams-launcher';

require('common');
local imgui = require('imgui');
local vd = require('vdstyle');

local open = { false };
local lastSent;
local pullOrders = {
    { 'Low', '!trustaggro low' }, { 'Farm', '!trustaggro farm' },
    { 'High', '!trustaggro high' }, { 'NM', '!trustaggro nm' },
};

local function active(value)
    return value == 1 or value == true;
end

local function send(command)
    AshitaCore:GetChatManager():QueueCommand(-1, '/say ' .. command);
    lastSent = command;
end

local function button(label, command, primary)
    if vd.Button(label, nil, primary) then send(command); end
end

-- Trust abilities: what each of your Trusts uses, with a switch each. The server answers !trustgear <id> info and
-- !trustuse <id> info with hidden [VG ...] lines (the same ones VanaGear read); a switch sends !trustuse <id> on|off
-- <action>. One line every 1.2 s, as VanaGear does, so chat is never flooded.
local info, asked, queue = {}, {}, {};
local sendAt = nil;

local function key(name)
    return (tostring(name):lower():gsub('%W', ''):sub(1, 32));
end

local function enqueue(line)
    for _, q in ipairs(queue) do
        if q == line then return; end
    end
    queue[#queue + 1] = line;
    sendAt = sendAt or (os.clock() + 1.2);
end

local function pump()
    if #queue > 0 and sendAt ~= nil and os.clock() >= sendAt then
        AshitaCore:GetChatManager():QueueCommand(-1, '/say ' .. table.remove(queue, 1));
        sendAt = os.clock() + 1.2;
    elseif #queue == 0 and sendAt ~= nil and os.clock() >= sendAt then
        sendAt = nil;
    end
end

local function ask(id)
    if asked[id] then return; end
    asked[id] = true;
    enqueue(string.format('!trustgear %d info', id));
    enqueue(string.format('!trustuse %d info', id));
end

-- The server's answers, hidden from chat.
local function readReply(text)
    local id, name = text:match('%[VG trust%] (%d+)|([^|]*)|');
    if id then
        id = tonumber(id);
        info[id] = { name = name, uses = {}, off = {} };
        return true;
    end
    local offId, offList = text:match('%[VG off%] (%d+)|([^\r\n]*)');
    if offId then
        local i = info[tonumber(offId)];
        if i then
            for k in offList:gmatch('%w+') do i.off[k] = true; end
        end
        return true;
    end
    local usesId, list = text:match('%[VG uses%] (%d+)|([^\r\n]*)');
    if usesId then
        local i = info[tonumber(usesId)];
        if i then
            for name, kind in list:gmatch('([%w_]+):(%a+)') do
                i.uses[#i.uses + 1] = { name = name, kind = kind };
            end
        end
        return true;
    end
    return false;
end

local function setUse(id, use, on)
    local i = info[id];
    if not i then return; end
    local k = key(use);
    i.off[k] = (not on) and true or nil;
    enqueue(string.format('!trustuse %d %s %s', id, on and 'on' or 'off', use));
end

local function abilities(trusts)
    vd.Eyebrow('Trust abilities');
    imgui.TextWrapped('Untick an action and that Trust stops using it. The server keeps your choice.');
    for _, trust in ipairs(trusts) do
        ask(trust.id);
        local i = info[trust.id];
        imgui.TextUnformatted(trust.name);
        if not i then
            imgui.TextDisabled('Asking the server what ' .. trust.name .. ' uses...');
        elseif #i.uses == 0 then
            imgui.TextDisabled('Uses only its weapon.');
        else
            for n, use in ipairs(i.uses) do
                local on = { not i.off[key(use.name)] };
                if imgui.Checkbox(use.name:gsub('_', ' ') .. '##use' .. trust.id .. '_' .. use.name, on) then
                    setUse(trust.id, use.name, on[1]);
                end
                if n % 3 ~= 0 and n < #i.uses then imgui.SameLine(150 * (n % 3)); end
            end
        end
    end
    imgui.Separator();
    vd.Eyebrow('Gear');
    imgui.TextWrapped('The server picks each Trust gear from what you carry and are not wearing.');
    button('Auto gear on', '!trustgear auto on', true);
    imgui.SameLine();
    button('Auto gear off', '!trustgear auto off');
end


local function draw(party)
    vd.Eyebrow('Current lineup');
    imgui.TextWrapped('Choose Lead beside a summoned Trust, or use First called.');
    local zone = party:GetMemberZone(0);
    local ownId = party:GetMemberServerId(0);
    local players, trusts = {}, {};
    for i = 1, 5 do
        if active(party:GetMemberIsActive(i)) and party:GetMemberZone(i) == zone then
            local id = party:GetMemberServerId(i);
            local name = party:GetMemberName(i);
            if type(id) == 'number' and id > 0 and id ~= ownId and type(name) == 'string' and name ~= '' then
                local list = id >= 0x01000000 and trusts or players;
                list[#list + 1] = { id = id, name = name };
            end
        end
    end
    if #trusts == 0 then imgui.TextUnformatted('No summoned Trusts in this party.'); end
    for _, trust in ipairs(trusts) do
        imgui.TextUnformatted(trust.name);
        imgui.SameLine(230);
        button('Lead##' .. trust.id, string.format('!trustlead %d', trust.id));
    end
    button('First called', '!trustlead first');

    imgui.Separator();
    vd.Eyebrow('Pull');
    for i, order in ipairs(pullOrders) do
        if i > 1 then imgui.SameLine(); end
        button(order[1], order[2]);
    end

    vd.Eyebrow('Defend');
    button('Me', '!trustaggro defend');
    for _, member in ipairs(players) do
        button(member.name .. '##defend' .. member.id, string.format('!trustaggro defend %d', member.id));
    end

    vd.Eyebrow('Engage');
    button('Trust leads', '!trustengage on', true);
    imgui.SameLine();
    button('Normal', '!trustengage off');
    imgui.SameLine();
    button('Ask', '!trustengage');
    imgui.TextWrapped('Normal restores standard engagement. Ask shows the server setting in chat.');
    if lastSent then imgui.TextUnformatted('Sent: ' .. lastSent); end

    imgui.Separator();
    abilities(trusts);
end

ashita.events.register('command', 'vanatrust_command', function(e)
    local command = (e.command or ''):match('^%s*(.-)%s*$'):lower();
    if command == '/vanatrust' then
        open[1] = not open[1];
    elseif command == '/vanatrust show' then
        open[1] = true;
    elseif command == '/vanatrust hide' then
        open[1] = false;
    else
        return;
    end
    e.blocked = true;
end);

ashita.events.register('text_in', 'vanatrust_text', function(e)
    if readReply(e.message_modified or e.message or '') then e.blocked = true; end
end);

ashita.events.register('d3d_present', 'vanatrust_draw', function()
    pump();
    if not open[1] then return; end
    local party = AshitaCore:GetMemoryManager():GetParty();
    imgui.SetNextWindowSize({ 410, 420 }, ImGuiCond_FirstUseEver);
    if vd.Begin('VanaTrust', open) then
        if party == nil or not active(party:GetMemberIsActive(0)) then
            imgui.TextWrapped('Enter the game on VanaDreams to use Trust controls.');
        else
            draw(party);
        end
    end
    vd.End();
end);
