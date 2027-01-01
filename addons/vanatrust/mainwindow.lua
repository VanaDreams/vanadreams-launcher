-- The main VanaTrust window: what your Trusts should do, who they are, and their gear.
-- One choice per row, gold when it is on. What the server says and accepts is in contracts/orders.json.

require('common');
local imgui = require('imgui');
local vd = require('vdstyle');

local window = {};

local FIGHT = {
    { 'follow', 'Follow', 'Your Trusts follow you. They attack after you land your first hit.' },
    { 'assist', 'Assist', 'Your Trusts follow you. They attack as soon as you start a fight.' },
    { 'defend', 'Defend', 'Your Trusts follow you. They fight anything that attacks the one they protect.' },
    { 'camp', 'Camp', 'Your Trusts stay where they are. They fight anything that attacks the one they protect.' },
    { 'hunt', 'Hunt', 'Your Trusts look for enemies and start fights on their own.' },
};
local STOP = {
    { 'hold', 'Hold', 'Your Trusts stop fighting and stay where they are.' },
    { 'retreat', 'Retreat', 'Your Trusts stop fighting and follow you.' },
};
local PULLS = {
    { 'low', 'Easy', 'Easy Prey up to a normal Even Match.' },
    { 'farm', 'Farm', 'The same as Easy, and Too Weak enemies as well.' },
    { 'high', 'Tough', 'A strong Even Match and anything tougher.' },
    { 'nm', 'NM', 'Only enemies that are impossible to gauge.' },
};
local ONOFF = { { true, 'On' }, { false, 'Off' } };
local EXPLAIN = {};
for _, group in ipairs({ FIGHT, STOP }) do for _, o in ipairs(group) do EXPLAIN[o[1]] = o[3]; end end
local LEADS = { defend = true, camp = true, hunt = true };

local ROLES = {
    ['tank'] = 'Tank', ['primary healing'] = 'Healer', ['secondary healing'] = 'Backup healer', ['ranged'] = 'Ranged',
    ['magic'] = 'Magic', ['support'] = 'Support', ['melee'] = 'Fighter', ['aura'] = 'Aura, does not fight',
};
local WHY = {
    ['none'] = 'Nothing to do yet', ['no eligible target observed'] = 'No enemy it may attack',
    ['invalid target'] = 'The enemy is gone', ['claim unavailable'] = 'Someone else has that enemy',
    ['waiting for direct threat'] = 'Waiting for an enemy to attack',
    ['protected player unavailable'] = 'The player it protects is not here',
    ['waiting for leader'] = 'Waiting for the leader', ['waiting for master'] = 'Waiting for you to attack',
    ['accepted'] = 'Fighting',
};

-- send(line) goes out now, later(line) after what is already waiting.
function window.new(send, later)
    local ui = {};
    local known, pressed, asked, quiet = {}, {}, {}, {};
    local notice, more = nil, false;

    function ui.reset(samePlayer)
        pressed, asked, quiet, notice = {}, {}, {}, nil;
        known.order, known.leader, known.why = nil, nil, nil;
        if not samePlayer then known = {}; end
    end

    local function press(kind, value, line, seconds)
        pressed[kind], notice = { value = value, expires = os.clock() + (seconds or 8) }, nil;
        send(line);
    end

    local function current(kind)
        if pressed[kind] then return pressed[kind].value; end
        return known[kind];
    end

    local function learn(kind, value)
        known[kind], pressed[kind] = value, nil;
    end

    function ui.tick()
        for kind, p in pairs(pressed) do
            if os.clock() >= p.expires then
                pressed[kind] = nil;
                notice = 'The server did not answer. Please press it again.';
            end
        end
    end

    -- The server's roster: a press still waiting for its own answer stays lit.
    function ui.roster(trusts)
        local order, leader, auto, why = nil, nil, nil, false;
        for id, t in pairs(trusts) do
            order = t.order;
            if (',' .. t.roles .. ','):find(',puller,', 1, true) then leader = id; end
            if t.gear == 'auto' or t.gear == 'mixed' then auto = true; elseif t.gear == 'off' then auto = false; end
            if t.decision ~= 'diagnostics off' then why = true; end
        end
        if not pressed.order then known.order = order; end
        if not pressed.leader then known.leader = leader; end
        if auto ~= nil and not pressed.gear then known.gear = auto; end
        if why and not pressed.why then known.why = true; end
    end

    -- The server's plain answers. Returns true when it answers a question the window asked by itself.
    function ui.read(text)
        text = text:gsub('[\30\31].', ''):gsub('^%s*%[?%d%d?:%d%d[:%d]*%s*[AaPp]?[Mm]?%]?%s*', '');
        local order = text:match('^Trust order: (%a+)');
        if order then learn('order', order); return false; end
        local pull, who = text:match('^Aggro order: (%a+); defend (%w+)%.');
        if pull then
            learn('protect', who == 'me' and 'me' or tonumber(who));
            if pull ~= 'defend' then learn('pull', pull);
            else
                if known.order == 'hunt' then known.pull = nil; end
                if LEADS[known.order] then known.order = 'defend'; end
            end
            return false;
        end
        if text:find('^Aggro: ') then
            if pressed.leader then learn('leader', pressed.leader.value); end
            return false;
        end
        if text:find('^You have no trust called ') or text:find('^Protected player must be ') then
            pressed.leader, pressed.protect, pressed.pull = nil, nil, nil;
            return false;
        end
        local team = text:match('^Trust coordination: (%a+)');
        if team then
            learn('team', team == 'on');
            local hide = quiet.team; quiet.team = nil;
            return hide == true;
        end
        local auto = text:match('^Trust gear auto%-pick is (%a+)');
        if auto then
            if not pressed.gear then known.gear = auto == 'on'; end
            local hide = quiet.gear; quiet.gear = nil;
            return hide == true;
        end
        if text:find('^Trust gear: the server picks sets') then learn('gear', true);
        elseif text:find('^Trust gear: the server will not pick') then learn('gear', false);
        elseif text:find('^Trust diagnostics enabled') then learn('why', true);
        elseif text:find('^Trust diagnostics disabled') then learn('why', false); end
        return false;
    end

    -- Asked at most twice, and the answer is kept out of chat.
    local function question(kind, line)
        if known[kind] ~= nil or pressed[kind] then return; end
        local a = asked[kind] or { count = 0, at = 0 };
        if a.count >= 2 or os.clock() < a.at then return; end
        asked[kind] = { count = a.count + 1, at = os.clock() + 30 };
        quiet[kind] = true;
        later(line);
    end

    local function tip(text)
        if text and imgui.IsItemHovered() then imgui.SetTooltip(text); end
    end

    local function box(label, key, width, on, hint)
        local C = vd.colors;
        imgui.PushStyleColor(ImGuiCol_Button, on and C.gold or C.boxmid);
        imgui.PushStyleColor(ImGuiCol_ButtonHovered, on and C.goldsoft or C.velvet);
        imgui.PushStyleColor(ImGuiCol_ButtonActive, C.goldsoft);
        imgui.PushStyleColor(ImGuiCol_Text, on and C.ink or C.cream);
        imgui.PushStyleVar(ImGuiStyleVar_FramePadding, { 8, 5 });
        local clicked = imgui.Button(label .. '##' .. key, { width, 0 });
        imgui.PopStyleVar(1);
        imgui.PopStyleColor(4);
        tip(hint);
        return clicked;
    end

    -- A row of equal boxes, more rows when the window is narrow. Returns the one pressed.
    local function row(options, on, key, width, least)
        local fit = math.max(1, math.floor((width + 8) / ((least or 84) + 8)));
        local across = math.min(fit, math.max(#options, 5));
        local each = math.floor((width - 8 * (across - 1)) / across);
        local picked;
        for i, o in ipairs(options) do
            if i % across ~= 1 and across > 1 then imgui.SameLine(0, 8); end
            if box(o[2], key .. tostring(o[1]), each, on ~= nil and o[1] == on, o[3]) then picked = o; end
        end
        return picked and picked[1];
    end

    local function onOff(title, hint, kind, command)
        imgui.AlignTextToFramePadding();
        imgui.TextUnformatted(title);
        tip(hint);
        for _, o in ipairs(ONOFF) do
            imgui.SameLine(o[1] and 250 or 318);
            if box(o[2], kind .. tostring(o[1]), 60, current(kind) == o[1], hint) then
                press(kind, o[1], command .. (o[1] and ' on' or ' off'));
            end
        end
    end

    local function drawOrders(trusts, players, width)
        local order = current('order');
        vd.Eyebrow('Fight');
        local picked = row(FIGHT, order, 'order', width);
        vd.Eyebrow('Stop fighting');
        picked = row(STOP, order, 'order', width) or picked;
        if picked then press('order', picked, '!trustorder ' .. picked); order = picked; end
        imgui.TextWrapped(EXPLAIN[order] or 'Pick what your Trusts should do.');

        if order == 'hunt' then
            imgui.Separator();
            vd.Eyebrow('What to hunt');
            local pull = row(PULLS, current('pull'), 'pull', width);
            if pull then
                local id = current('protect');
                local here = false;
                for _, p in ipairs(players) do here = here or p.id == id; end
                press('pull', pull, '!trustaggro ' .. pull .. (here and ' ' .. id or ''));
            end
            local words = 'Your last choice is still used. Press one to change it.';
            for _, o in ipairs(PULLS) do if o[1] == current('pull') then words = o[3]; end end
            imgui.TextWrapped(words);
        elseif order == 'defend' or order == 'camp' then
            imgui.Separator();
            vd.Eyebrow('Who to protect');
            local options = { { 'me', 'Me' } };
            for _, p in ipairs(players) do options[#options + 1] = { p.id, p.name }; end
            local who = row(options, current('protect'), 'protect', width, 110);
            if who then
                press('protect', who, '!trustaggro defend' .. (who == 'me' and '' or ' ' .. who));
                if order == 'camp' then
                    pressed.order = { value = 'camp', expires = os.clock() + 15 };
                    later('!trustorder camp');
                end
            end
        end
        if LEADS[order] then
            local options = {};
            for _, t in ipairs(trusts) do
                if t.status and t.status.roles ~= 'aura' then options[#options + 1] = { t.id, t.name, t.name .. ' goes first. The others follow.' }; end
            end
            if #options > 1 then
                vd.Eyebrow('Who goes first');
                local lead = row(options, current('leader'), 'lead', width, 110);
                if lead then press('leader', lead, '!trustlead ' .. lead); end
            end
        end
    end

    local function drawTrusts(trusts, listId, gearId, width)
        local picked, gear;
        vd.Eyebrow('Your Trusts');
        for _, t in ipairs(trusts) do
            local roles, all = {}, t.status.roles;
            for role in all:gmatch('[^,]+') do if ROLES[role] then roles[#roles + 1] = ROLES[role]; end end
            imgui.AlignTextToFramePadding();
            imgui.TextUnformatted(t.name);
            imgui.SameLine(math.floor(width * 0.32));
            local why = current('why') and WHY[t.status.decision];
            imgui.TextDisabled(why or ((roles[1] or 'Trust') .. ', level ' .. t.status.level));
            tip((why or #roles > 1) and table.concat(roles, ', ') .. ', level ' .. t.status.level or nil);
            if gearId ~= nil then
                imgui.SameLine(width - 92 - 78);
                if box('Gear', 'wear' .. t.id, 70, gearId == t.id, 'See what ' .. t.name .. ' wears, and choose pieces yourself.') then gear = t.id; end
            end
            imgui.SameLine(width - 92);
            if box('Gambits', 'list' .. t.id, 100, listId == t.id, 'Choose what ' .. t.name .. ' does, and when.') then picked = t.id; end
        end
        return picked, gear;
    end

    -- Is automatic gear on? nil until the server has said.
    function ui.autoGear() return current('gear'); end

    -- listId and gearId: the Trusts whose windows are open. gearId is false when none is, nil when the server has no Gear window.
    -- Returns the Trust whose Gambits button was pressed, and the one whose Gear button was.
    function ui.draw(trusts, players, listId, gearId)
        question('gear', '!trustgear auto');
        local width = imgui.GetWindowSize() - imgui.GetStyle().WindowPadding.x * 2 - 12;
        local picked, gear;
        if notice then vd.Status(notice, vd.Warn); end
        if #trusts == 0 then
            imgui.TextWrapped('Call a Trust to begin. Your choices will show up here.');
        else
            drawOrders(trusts, players, width);
            imgui.Separator();
            picked, gear = drawTrusts(trusts, listId, gearId, width);
        end
        imgui.Separator();
        onOff('Pick their gear for them', 'The server dresses each Trust from gear you carry and are not wearing. Sets you made yourself stay.', 'gear', '!trustgear auto');
        if vd.Button((more and 'Fewer options' or 'More options') .. '##more') then more = not more; end
        if more then
            question('team', '!trustcoord');
            onOff('Team up on skillchains', 'Trusts time weapon skills and magic bursts together. Healing still comes first.', 'team', '!trustcoord');
            onOff('Show what they wait for', 'Says beside each Trust what it is doing or waiting for.', 'why', '!truststatus');
            if vd.Button('First Trust called goes first##first') then send('!trustlead first'); end
            tip('Forget who you picked to go first.');
            imgui.SameLine();
            if vd.Button('Back to normal##reset') then
                press('order', 'follow', '!trustorder reset');
                known.pull, known.protect = 'low', 'me';
            end
            tip('Follow, protect you, hunt easy enemies, first Trust called goes first. Gambits and gear stay.');
        end
        return picked, gear;
    end

    return ui;
end

return window;
