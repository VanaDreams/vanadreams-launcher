addon.name = 'vanatrust';
addon.author = 'VanaDreams';
addon.version = '0.8.1';
addon.desc = 'Click-to-use controls for the VanaDreams Trust commands.';
addon.link = 'https://github.com/VanaDreams/vanadreams-launcher';

require('common');
local imgui = require('imgui');
local vd = require('vdstyle');
local gambitlist = require('gambitlist');
local mainwindow = require('mainwindow');
local gearwindow = require('gearwindow');

local open = { false };
local lastSent;
local pullOrders = {
    { 'Low', '!trustaggro low' }, { 'Farm', '!trustaggro farm' },
    { 'High', '!trustaggro high' }, { 'NM', '!trustaggro nm' },
};

local function active(value)
    return value == 1 or value == true;
end

-- Straight to the server, in the packet a typed line travels in (0x0B5: kind 0, a zero, the text). It never passes through
-- the game's chat, so nothing is shown there and the game's wait between chat lines does not apply.
local function transmit(line)
    local size = math.ceil((6 + #line + 1) / 4) * 4;
    local packet = { 0xB5, size / 2, 0, 0, 0, 0, line:byte(1, -1) };
    for i = #packet + 1, size do packet[i] = 0; end
    AshitaCore:GetPacketManager():AddOutgoingPacket(0xB5, packet);
end

local function send(command)
    transmit(command);
    lastSent = command;
end

local function button(label, command, primary)
    if vd.Button(label, nil, primary) then send(command); end
end

-- Trust abilities: what each of your Trusts uses, with a switch each. The server answers !trustgear <id> info and
-- !trustuse <id> info with hidden [VG ...] lines (the same ones VanaGear read); a switch sends !trustuse <id> on|off
-- <action>.
local info, asked, queue = {}, {}, {};
local roster, owner, zoneId = {}, nil, nil;
local confirmed, pendingRoster = {}, {};
local request, sequence, nextRoster = nil, 0, 0;
local versioned, attempted, legacyAt = false, false, nil;
local pendingSave = {};
local gambits, pendingGambits, gambitError = {}, {}, {};
local gambitVersion = false;
local editorId, editorKey, draft = nil, nil, nil;
-- 0.5.0: a server that keeps gambit lists (list1) gets the list window; older ones keep the editor below.
local listVersion, listId, lists = false, nil, nil;
local wearVersion, gearId, wear = false, nil, nil; -- 0.8.0: a server with gear1 also gets the Gear window.
local main; -- 0.7.0: the same servers get the new main window; older ones keep the buttons below.
local conditions = {
    { 0, 'Always', 0, 0 }, { 1, 'HP below %', 100, 5 }, { 2, 'HP at least %', 100, 5 },
    { 3, 'MP below %', 100, 5 }, { 4, 'MP at least %', 100, 5 },
    { 5, 'TP below', 3000, 100 }, { 6, 'TP at least', 3000, 100 },
    { 28, 'HP missing', 9999, 100 },
};
local targets = { [0] = 'Self', [1] = 'Party', [2] = 'Enemy', [3] = 'Owner' };

local function clearGambits(id)
    gambits[id], pendingGambits[id], gambitError[id] = nil, nil, nil;
    lists.forget(id);
    wear.forget(id);
    if listId == id then listId = nil; end
    if gearId == id then gearId = nil; end
    if editorId == id then editorId, editorKey, draft = nil, nil, nil; end
end
local categories = {
    'cure', 'nuke', 'enfeebling', 'enhancing', 'dark', 'divine', 'song',
    'ninjutsu', 'bluemagic', 'geomancy', 'summoning', 'magic', 'ability', 'weaponskill',
};
local function reconcile(party)
    local current = {};
    local player, zone;
    if party and active(party:GetMemberIsActive(0)) then
        player, zone = party:GetMemberServerId(0), party:GetMemberZone(0);
        for slot = 1, 5 do
            if active(party:GetMemberIsActive(slot)) and party:GetMemberZone(slot) == zone then
                local id = party:GetMemberServerId(slot);
                if type(id) == 'number' and id >= 0x01000000 then
                    current[id] = party:GetMemberName(slot);
                end
            end
        end
    end
    local changed = false;
    for id in pairs(current) do
        changed = changed or roster[id] ~= current[id];
    end
    for id, name in pairs(roster) do
        if owner ~= player or zoneId ~= zone or current[id] ~= name then
            changed = true;
            info[id], asked[id], confirmed[id], pendingRoster[id], pendingSave[id] = nil, nil, nil, nil, nil;
            clearGambits(id);
            for i = #queue, 1, -1 do
                if tonumber(queue[i]:match('^!%w+ (%d+) ')) == id then table.remove(queue, i); end
            end
        end
    end
    if owner ~= player or zoneId ~= zone then
        confirmed, pendingRoster, queue, info, asked = {}, {}, {}, {}, {};
        pendingSave = {};
        gambits, pendingGambits, gambitError, gambitVersion = {}, {}, {}, false;
        listVersion, listId, wearVersion, gearId = false, nil, false, nil;
        lists.reset();
        wear.reset();
        main.reset(owner == player);
        editorId, editorKey, draft = nil, nil, nil;
        request, nextRoster, versioned, attempted, legacyAt = nil, 0, false, false, nil;
    elseif changed and (versioned or not legacyAt or os.clock() < legacyAt) then
        request, nextRoster, pendingRoster, attempted, legacyAt = nil, 0, {}, false, nil;
        for i = #queue, 1, -1 do
            if queue[i]:match('^!trustroster ') then table.remove(queue, i); end
        end
    end
    roster, owner, zoneId = current, player, zone;
end

local function key(name)
    return (tostring(name):lower():gsub('%W', ''):sub(1, 32));
end

local function enqueue(line)
    for _, q in ipairs(queue) do
        if q == line then return; end
    end
    queue[#queue + 1] = line;
end

lists = gambitlist.new(enqueue);
wear = gearwindow.new(enqueue);
main = mainwindow.new(send, enqueue);

-- Everything waiting goes out on the next frame.
local function pump()
    while #queue > 0 do
        local line = table.remove(queue, 1);
        local dropped = false;
        if line:match('^!trustroster ') and not versioned then legacyAt = os.clock() + 5; end
        local id, nonce = line:match('^!trustuse (%d+) @%d+:(%d+) ');
        local save = id and pendingSave[tonumber(id)];
        if save and save.nonce == nonce then save.expires = os.clock() + 10; end
        local gambitId, spell, gambitNonce = line:match('^!trustgambit (%d+) (%d+) (%d+) ');
        if gambitId then
            gambitId, spell = tonumber(gambitId), tonumber(spell);
            local operation = pendingGambits[gambitId];
            local status = confirmed[gambitId];
            if not operation or operation.nonce ~= gambitNonce or operation.owner ~= owner or
                operation.zone ~= zoneId or not status or status.spell ~= spell or not roster[gambitId] then
                -- Dropped: never leave the editor stuck on "Waiting".
                if operation and operation.nonce == gambitNonce then
                    pendingGambits[gambitId] = nil;
                    gambitError[gambitId] = 'The Trust changed before the request went out. Refresh rules to try again.';
                end
                dropped = true;
            else
                operation.expires = os.clock() + 15;
            end
        end
        if not dropped then transmit(line); end
    end
end

local function pollRoster()
    if owner and (versioned or not attempted) and os.clock() >= nextRoster then
        attempted = true;
        sequence = sequence + 1;
        request = tostring(sequence);
        pendingRoster = {};
        enqueue('!trustroster 1 ' .. request);
        nextRoster = os.clock() + 10;
    end
end

local function writable(id)
    return roster[id] and ((versioned and confirmed[id]) or (not versioned and legacyAt and os.clock() >= legacyAt));
end

local function ruleIdentity(rule)
    return rule.key .. (rule.copy and ':copy' or ':base');
end

local function queueGambit(id, command)
    local status = versioned and gambitVersion and confirmed[id];
    if not status or not roster[id] or pendingGambits[id] then return; end
    sequence = sequence + 1;
    local nonce = tostring(sequence);
    pendingGambits[id] = { nonce = nonce, owner = owner, zone = zoneId, spell = status.spell, rules = {} };
    gambitError[id] = nil;
    -- v2: the server lists every rule the Trust casts or uses, not only the simple ones.
    enqueue(string.format('!trustgambit %d %d %s %s v2', id, status.spell, nonce, command));
end

local function matchingGambit(nonce, entity, spell)
    local id = tonumber(entity);
    local status = versioned and gambitVersion and confirmed[id];
    local operation = pendingGambits[id];
    if operation and status and roster[id] and operation.owner == owner and operation.zone == zoneId and
        operation.nonce == nonce and operation.spell == tonumber(spell) and status.spell == operation.spell then
        return operation, id;
    end
end

local function ask(id)
    -- asked[id] is when it was asked: if no answer came within 20 s (a lost line), ask again.
    if (asked[id] and (info[id] or os.clock() < asked[id] + 20)) or not writable(id) then return; end
    asked[id] = os.clock();
    enqueue(string.format('!trustgear %d info', id));
    enqueue(string.format('!trustuse %d info', id));
end

-- The server's answers, hidden from chat.
local function readReply(text)
    local nonce, player, entity, masterId, level, name, ownerLevel, roles, order, gear, decision =
        text:match('%[VT 1%] (%d+)|(%d+)|(%d+)|(%d+)|(%d+)|([^|]*)|(%d+)|([^|]*)|([^|]*)|([^|]*)|([^\r\n]*)');
    if nonce then
        entity = tonumber(entity);
        if nonce == request and tonumber(player) == owner and roster[entity] and key(roster[entity]) == key(name) then
            pendingRoster[entity] = { spell = tonumber(masterId), level = level, ownerLevel = ownerLevel,
                roles = roles, order = order, gear = gear, decision = decision };
        end
        return true;
    end
    if lists.read(text) or wear.read(text) then return true; end
    local done, who, feature, extra, more = text:match('%[VT end%] (%d+)|(%d+)|?(%w*)|?(%w*)|?(%w*)');
    if done then
        if done == request and tonumber(who) == owner then
            for id, status in pairs(confirmed) do
                if not pendingRoster[id] or pendingRoster[id].spell ~= status.spell then clearGambits(id); end
            end
            confirmed, versioned, gambitVersion = pendingRoster, true, feature == 'gambit1';
            listVersion, wearVersion = extra == 'list1', more == 'gear1';
            main.roster(confirmed);
            if not gambitVersion then
                gambits, pendingGambits, gambitError = {}, {}, {};
                editorId, editorKey, draft = nil, nil, nil;
            end
            for id in pairs(info) do
                if not confirmed[id] then info[id], asked[id], pendingSave[id] = nil, nil, nil; end
            end
            for id in pairs(asked) do
                if not confirmed[id] then asked[id] = nil; end
            end
            for i = #queue, 1, -1 do
                local id = tonumber(queue[i]:match('^!%w+ (%d+) '));
                if id and not confirmed[id] then table.remove(queue, i); end
            end
        end
        return true;
    end
    local vn, ve, vs, vk, vc, vcond, varg, vtarget, vorig, vprio, venabled, veditable, vaction =
        text:match('%[VT g2%] (%d+)|(%d+)|(%d+)|([0-9a-f]+)|([01])|(%d+)|(%d+)|(%d+)|(%d+)|(%d+)|([01])|([01])|([^\r\n]*)');
    if vn then
        local operation = matchingGambit(vn, ve, vs);
        if operation and #vk == 16 then
            local rule = { key = vk, copy = vc == '1', condition = tonumber(vcond), argument = tonumber(varg),
                target = tonumber(vtarget), originalTarget = tonumber(vorig), priority = tonumber(vprio),
                enabled = venabled == '1', editable = veditable == '1', action = vaction };
            local identity = ruleIdentity(rule);
            if not operation.rules[identity] then
                operation.count = (operation.count or 0) + 1;
                rule.sequence = operation.count;
                operation.rules[identity] = rule;
            end
        end
        return true;
    end
    local wn, we, ws, wk, wc, when = text:match('%[VT g2w%] (%d+)|(%d+)|(%d+)|([0-9a-f]+)|([01])|([^\r\n]*)');
    if wn then
        local operation = matchingGambit(wn, we, ws);
        local rule = operation and operation.rules[wk .. (wc == '1' and ':copy' or ':base')];
        if rule then rule.when = when; end
        return true;
    end
    local gn, ge, gs, gk, gc, condition, argument, target, originalTarget, priority, enabled, action =
        text:match('%[VT gambit%] (%d+)|(%d+)|(%d+)|([0-9a-f]+)|([01])|(%d+)|(%d+)|(%d+)|(%d+)|(%d+)|([01])|([^\r\n]*)');
    if gn then
        local operation = matchingGambit(gn, ge, gs);
        if operation and #gk == 16 then
            local rule = { key = gk, copy = gc == '1', condition = tonumber(condition), argument = tonumber(argument),
                target = tonumber(target), originalTarget = tonumber(originalTarget), priority = tonumber(priority),
                enabled = enabled == '1', editable = true, action = action };
            local identity = ruleIdentity(rule);
            if not operation.rules[identity] then
                operation.count = (operation.count or 0) + 1;
                rule.sequence = operation.count;
                operation.rules[identity] = rule;
            end
        end
        return true;
    end
    local gnEnd, geEnd, gsEnd = text:match('%[VT gambit end%] (%d+)|(%d+)|(%d+)');
    if gnEnd then
        local operation, id = matchingGambit(gnEnd, geEnd, gsEnd);
        if operation then
            gambits[id], pendingGambits[id], gambitError[id] = operation.rules, nil, nil;
            if editorId == id then editorKey, draft = nil, nil; end
        end
        return true;
    end
    local gnError, geError, gsError, reason = text:match('%[VT gambit error%] (%d+)|(%d+)|(%d+)|([^\r\n]*)');
    if gnError then
        local operation, id = matchingGambit(gnError, geError, gsError);
        if operation then pendingGambits[id], gambitError[id] = nil, reason; end
        return true;
    end
    local savedId, spellId, savedNonce = text:match('%[VG saved%] (%d+)|(%d+)|(%d+)');
    if savedId then
        local id = tonumber(savedId);
        local save = pendingSave[id];
        local status = confirmed[id];
        if save and status and status.spell == tonumber(spellId) and save.nonce == savedNonce then
            if save.reset then
                info[id], asked[id] = nil, nil;
                ask(id);
            elseif info[id] then
                info[id].off[save.key] = save.off and true or nil;
            end
            pendingSave[id] = nil;
        end
        return true;
    end
    local id, name = text:match('%[VG trust%] (%d+)|([^|]*)|');
    if id then
        id = tonumber(id);
        if not asked[id] or not writable(id) or key(roster[id]) ~= key(name) then return true; end
        local replySpell = tonumber(text:match('|(%d+)|save1'));
        if versioned and (not replySpell or replySpell ~= confirmed[id].spell) then return true; end
        info[id] = { name = name, uses = {}, off = {} };
        return true;
    end
    local offId, offList = text:match('%[VG off%] (%d+)|([^\r\n]*)');
    if offId then
        local i = info[tonumber(offId)];
        if i and writable(tonumber(offId)) then
            for k in offList:gmatch('%w+') do i.off[k] = true; end
        end
        return true;
    end
    local usesId, list = text:match('%[VG uses%] (%d+)|([^\r\n]*)');
    if usesId then
        local i = info[tonumber(usesId)];
        if i and writable(tonumber(usesId)) then
            -- Split on commas: names such as double-up or hi-freq_field carry characters %w does not match.
            for entry in list:gmatch('[^,]+') do
                local name, kind = entry:match('^(.+):(%a+)$');
                if name then i.uses[#i.uses + 1] = { name = name, kind = kind }; end
            end
        end
        return true;
    end
    return false;
end

local function setUse(id, use, on)
    local i = info[id];
    if not i or not writable(id) or pendingSave[id] then return; end
    local k = key(use);
    local status = confirmed[id];
    if status then
        sequence = sequence + 1;
        pendingSave[id] = { nonce = tostring(sequence), key = k, off = not on };
        enqueue(string.format('!trustuse %d @%d:%d %s %s', id, status.spell, sequence, on and 'on' or 'off', use));
    else
        i.off[k] = (not on) and true or nil;
        enqueue(string.format('!trustuse %d %s %s', id, on and 'on' or 'off', use));
    end
end

local function conditionIndex(value)
    for index, condition in ipairs(conditions) do if condition[1] == value then return index; end end
    return 1;
end

local function constrain(value, minimum, maximum)
    return math.max(minimum, math.min(maximum, value));
end

local function selectRule(rule)
    editorKey = ruleIdentity(rule);
    draft = {};
    for name, value in pairs(rule) do draft[name] = value; end
end

local function saveRule(id, rule, copy)
    queueGambit(id, string.format('set %s %s %d %d %d %d %s', rule.key, copy and 'copy' or 'base',
        rule.condition, rule.argument, rule.target, rule.priority, rule.enabled and 'on' or 'off'));
end

local function drawGambits(id)
    if pendingGambits[id] then
        imgui.TextDisabled('Waiting for the server to return gambit rules...');
        return;
    end
    if gambitError[id] then imgui.TextWrapped(gambitError[id]); end
    if vd.Button('Refresh rules##gambits' .. id) then queueGambit(id, 'list'); end
    imgui.SameLine();
    if vd.Button('Reset gambits##gambits' .. id) then queueGambit(id, 'reset'); end
    if not gambits[id] or pendingGambits[id] then return; end

    local ordered = {};
    for _, rule in pairs(gambits[id]) do ordered[#ordered + 1] = rule; end
    table.sort(ordered, function(a, b)
        if a.priority == b.priority then return a.sequence < b.sequence; end
        return a.priority < b.priority;
    end);
    if #ordered == 0 then
        imgui.TextWrapped('This Trust has no spell or ability rules. Its weapon skills are in the action switches below.');
    end
    for _, rule in ipairs(ordered) do
        local identity = ruleIdentity(rule);
        local label = string.format('%s %s%s', rule.enabled and 'On' or 'Off',
            rule.action:gsub('_', ' '), rule.copy and ' (copy)' or '');
        if vd.Button(label .. '##rule' .. id .. identity) then selectRule(rule); end
        if rule.when then
            imgui.TextDisabled(string.format('Priority %d | %s', rule.priority, rule.when));
        else
            imgui.TextDisabled(string.format('Priority %d | %s | %s %d', rule.priority, targets[rule.target] or '?',
                conditions[conditionIndex(rule.condition)][2], rule.argument));
        end
    end
    if not draft or not gambits[id][editorKey] then return; end

    vd.Eyebrow('Edit ' .. draft.action:gsub('_', ' '));
    if draft.when then imgui.TextWrapped('When: ' .. draft.when); end
    local current = conditionIndex(draft.condition);
    if not draft.editable then
        imgui.TextDisabled('Its conditions and target are fixed. Switch it on or off, or change its priority.');
    else
    if vd.Button('Condition: ' .. conditions[current][2] .. '##condition' .. id) then
        current = current % #conditions + 1;
        draft.condition = conditions[current][1];
        draft.argument = constrain(draft.argument, 0, conditions[current][3]);
    end
    local condition = conditions[current];
    if condition[3] > 0 then
        imgui.TextUnformatted('Value: ' .. draft.argument);
        if vd.Button('-' .. condition[4] .. '##argumentDown' .. id) then
            draft.argument = constrain(draft.argument - condition[4], 0, condition[3]);
        end
        imgui.SameLine();
        if vd.Button('+' .. condition[4] .. '##argumentUp' .. id) then
            draft.argument = constrain(draft.argument + condition[4], 0, condition[3]);
        end
        imgui.SameLine();
        if vd.Button('-1##argumentDownOne' .. id) then draft.argument = math.max(0, draft.argument - 1); end
        imgui.SameLine();
        if vd.Button('+1##argumentUpOne' .. id) then draft.argument = math.min(condition[3], draft.argument + 1); end
    end
    if draft.originalTarget == 1 then
        if vd.Button('Target: ' .. targets[draft.target] .. '##target' .. id) then
            draft.target = draft.target == 1 and 3 or draft.target == 3 and 0 or 1;
        end
    else
        imgui.TextDisabled('Target: ' .. (targets[draft.target] or '?'));
    end
    end
    imgui.TextUnformatted('Priority: ' .. draft.priority .. ' (lower acts sooner)');
    if vd.Button('-5##priorityDown' .. id) then draft.priority = math.max(1, draft.priority - 5); end
    imgui.SameLine();
    if vd.Button('+5##priorityUp' .. id) then draft.priority = math.min(100, draft.priority + 5); end
    imgui.SameLine();
    if vd.Button('-1##priorityDownOne' .. id) then draft.priority = math.max(1, draft.priority - 1); end
    imgui.SameLine();
    if vd.Button('+1##priorityUpOne' .. id) then draft.priority = math.min(100, draft.priority + 1); end

    local on = { draft.enabled };
    if imgui.Checkbox('Enabled##gambitEnabled' .. id, on) then draft.enabled = on[1]; end
    if vd.Button('Save rule##gambitSave' .. id, nil, true) then saveRule(id, draft, draft.copy); end
    imgui.SameLine();
    if draft.editable and not draft.copy and not gambits[id][draft.key .. ':copy'] and
        vd.Button('Create copy##gambitCopy' .. id) then saveRule(id, draft, true); end
    if vd.Button((draft.copy and 'Remove copy' or 'Restore default') .. '##gambitRemove' .. id) then
        queueGambit(id, string.format('remove %s %s', draft.key, draft.copy and 'copy' or 'base'));
    end
end

local function gearButtons()
    imgui.Separator();
    vd.Eyebrow('Gear');
    imgui.TextWrapped('The server picks each Trust gear from what you carry and are not wearing.');
    button('Auto gear on', '!trustgear auto on', true);
    imgui.SameLine();
    button('Auto gear off', '!trustgear auto off');
end

local function abilities(trusts)
    vd.Eyebrow('Gambits and actions');
    imgui.TextWrapped('Enable or disable a whole action category or individual gambit actions. Choices are saved per Trust.');
    for _, trust in ipairs(trusts) do
        if not versioned or confirmed[trust.id] then ask(trust.id); end
        local i = info[trust.id];
        imgui.TextUnformatted(trust.name);
        if versioned and gambitVersion and confirmed[trust.id] then
            if vd.Button((editorId == trust.id and 'Close gambit editor' or 'Edit gambits') .. '##gambits' .. trust.id) then
                if editorId == trust.id then editorId, editorKey, draft = nil, nil, nil;
                else
                    editorId, editorKey, draft = trust.id, nil, nil;
                    queueGambit(trust.id, 'list');
                end
            end
            if editorId == trust.id then drawGambits(trust.id); end
        end
        if not i then
            imgui.TextDisabled('Asking the server what ' .. trust.name .. ' uses...');
        elseif pendingSave[trust.id] then
            imgui.TextDisabled('Waiting for server confirmation...');
        elseif #i.uses == 0 then
            imgui.TextDisabled('Uses only its weapon.');
        else
            if vd.Button('Reset abilities##' .. trust.id) then
                local status = confirmed[trust.id];
                if status and writable(trust.id) then
                    sequence = sequence + 1;
                    pendingSave[trust.id] = { nonce = tostring(sequence), reset = true };
                    enqueue(string.format('!trustuse %d @%d:%d reset', trust.id, status.spell, sequence));
                elseif writable(trust.id) then
                    enqueue(string.format('!trustuse %d reset', trust.id));
                    info[trust.id], asked[trust.id] = nil, nil;
                end
            end
            if versioned then
                imgui.TextDisabled('Action categories');
                for _, category in ipairs(categories) do
                    local on = { not i.off[category] };
                    if imgui.Checkbox(category .. '##kind' .. trust.id .. category, on) then
                        setUse(trust.id, category, on[1]);
                    end
                end
                imgui.TextDisabled('Individual actions');
            end
            for n, use in ipairs(i.uses) do
                local on = { not i.off[key(use.name)] };
                if imgui.Checkbox(use.name:gsub('_', ' ') .. '##use' .. trust.id .. '_' .. use.name, on) then
                    setUse(trust.id, use.name, on[1]);
                end
                if n % 3 ~= 0 and n < #i.uses then imgui.SameLine(150 * (n % 3)); end
            end
        end
    end
    gearButtons();
end

-- Their own windows, so they can stay open beside a fight.
local function names()
    local out = {};
    for id, s in pairs(confirmed) do if roster[id] then out[id] = { name = roster[id], spell = s.spell }; end end
    return out;
end

local function drawList()
    local trusts, shown = names(), { true };
    if not listVersion or not listId or not trusts[listId] then return; end
    imgui.SetNextWindowSize({ 780, 540 }, ImGuiCond_FirstUseEver);
    if vd.Begin('Gambits###vanatrust_gambits2', shown) then listId = lists.draw(listId, trusts); end
    vd.End();
    if not shown[1] then listId = nil; end
end

local function drawGear()
    local trusts, shown = names(), { true };
    if not wearVersion or not gearId or not trusts[gearId] then return; end
    imgui.SetNextWindowSize({ 900, 700 }, ImGuiCond_FirstUseEver);
    if vd.Begin('Gear###vanatrust_gear1', shown) then gearId = wear.draw(gearId, trusts, main.autoGear()); end
    vd.End();
    if not shown[1] then gearId = nil; end
end

local function draw(party)
    local zone = party:GetMemberZone(0);
    local ownId = party:GetMemberServerId(0);
    local players, trusts = {}, {};
    for i = 1, 5 do
        if active(party:GetMemberIsActive(i)) and party:GetMemberZone(i) == zone then
            local id = party:GetMemberServerId(i);
            local name = party:GetMemberName(i);
            if type(id) == 'number' and id > 0 and id ~= ownId and type(name) == 'string' and name ~= '' then
                local list = id >= 0x01000000 and trusts or players;
                if list == players or not versioned or confirmed[id] then
                    list[#list + 1] = { id = id, name = name };
                end
            end
        end
    end
    if listVersion then
        for _, trust in ipairs(trusts) do trust.status = confirmed[trust.id]; end
        local gear = nil;
        if wearVersion then gear = gearId or false; end
        local picked, dressed = main.draw(trusts, players, listId, gear);
        if picked then
            listId = listId ~= picked and picked or nil;
            if listId then lists.refresh(listId); end
        end
        if dressed then
            gearId = gearId ~= dressed and dressed or nil;
            if gearId then wear.refresh(gearId); end
        end
        return;
    elseif not versioned and not (legacyAt and os.clock() >= legacyAt) then
        imgui.TextDisabled('Asking the server about your Trusts...');
        return;
    end
    vd.Eyebrow('Current lineup');
    imgui.TextWrapped('Choose Lead beside a summoned Trust, or use First called.');
    if #trusts == 0 then imgui.TextUnformatted('No summoned Trusts in this party.'); end
    for _, trust in ipairs(trusts) do
        imgui.TextUnformatted(trust.name);
        local status = confirmed[trust.id];
        if status then
            imgui.TextDisabled(string.format('Trust Lv %s | Owner Lv %s', status.level, status.ownerLevel));
            imgui.TextDisabled(string.format('%s | %s gear', status.roles, status.gear));
            imgui.TextWrapped(status.order .. ': ' .. status.decision);
        end
        imgui.SameLine(230);
        if info[trust.id] then button('Lead##' .. trust.id, string.format('!trustlead %d', trust.id)); end
    end
    button('First called', '!trustlead first');

    imgui.Separator();
    if versioned then
        vd.Eyebrow('Order');
        for _, order in ipairs({ 'follow', 'assist', 'defend', 'hunt', 'camp', 'hold', 'retreat' }) do
            button(order:gsub('^%l', string.upper), '!trustorder ' .. order);
            imgui.SameLine();
        end
        button('Reset', '!trustorder reset');
        vd.Eyebrow('Coordination and diagnostics');
        button('Coordination on', '!trustcoord on', true); imgui.SameLine();
        button('Coordination off', '!trustcoord off');
        button('Diagnostics on', '!truststatus on', true); imgui.SameLine();
        button('Diagnostics off', '!truststatus off');
    end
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
    local command = (e.command or ''):match('^%s*(.-)%s*$'):lower():gsub('^/vt%f[%s%z]', '/vanatrust');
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

-- The server's lines start with the tag. A player's chat ("Name : [VT ...") has letters before it, so it is
-- ignored; only a timestamp or colour codes may come first. (0.4.0 checked e.mode == 29 here, but the game
-- does not report server text with that mode, so every answer was thrown away and the panel waited forever.)
local function serverLine(text)
    local at = text:find('[V', 1, true);
    if not at then return nil; end
    local before = text:sub(1, at - 1):gsub('[\30\31].', ''):gsub('[AaPp][Mm]', ''); -- a colour code is two bytes, and the second can be a letter
    if before:find('%a') then return nil; end
    return text:sub(at);
end

ashita.events.register('text_in', 'vanatrust_text', function(e)
    local text = e.message_modified or e.message or '';
    local line = serverLine(text);
    if not line then
        if main.read(text) then e.blocked = true; end
        return;
    end
    reconcile(AshitaCore:GetMemoryManager():GetParty());
    if readReply(line) then e.blocked = true; end
end);

ashita.events.register('d3d_present', 'vanatrust_draw', function()
    local party = AshitaCore:GetMemoryManager():GetParty();
    reconcile(party);
    if open[1] then pollRoster(); end
    for id, save in pairs(pendingSave) do
        if save.expires and os.clock() >= save.expires then
            pendingSave[id], info[id], asked[id] = nil, nil, nil;
        end
    end
    for id, operation in pairs(pendingGambits) do
        if operation.expires and os.clock() >= operation.expires then
            pendingGambits[id] = nil;
            gambits[id] = nil;
            if editorId == id then editorKey, draft = nil, nil; end
            gambitError[id] = 'No gambit response. Refresh to check the saved rules. Older servers may only support action switches.';
        end
    end
    lists.tick();
    wear.tick();
    main.tick();
    pump();
    if not open[1] then return; end
    imgui.SetNextWindowSize({ 540, 560 }, ImGuiCond_FirstUseEver);
    if vd.Begin('VanaTrust###vanatrust_main2', open) then
        if party == nil or not active(party:GetMemberIsActive(0)) then
            imgui.TextWrapped('Enter the game on VanaDreams to use Trust controls.');
        else
            draw(party);
        end
    end
    vd.End();
    drawList();
    drawGear();
end);
