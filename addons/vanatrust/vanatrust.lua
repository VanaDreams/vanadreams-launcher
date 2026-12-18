addon.name = 'vanatrust';
addon.author = 'VanaDreams';
addon.version = '0.1.0';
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

ashita.events.register('d3d_present', 'vanatrust_draw', function()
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
