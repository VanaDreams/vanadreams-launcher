--[[
    gambitlist: the FF12-style gambit list of one Trust. Who, when, do; the first rule that works, from the top.

    The server keeps the list and decides everything (its !trustlist command). This file asks for it, draws it and sends
    one change at a time; what is on screen is always what the server last said it saved.

    list.new(send) -> ui
        send(line)                    queues a chat command
        ui.reset(), ui.forget(id)     drop what is known (zoning, a Trust gone)
        ui.read(text) -> bool         a line from the server; true when it was ours
        ui.tick(roster)               time out lost answers
        ui.draw(id, trust, roster)    the window's inside. trust = { name, spell }, roster = { [id] = trust }
]]
local imgui = require('imgui');
local vd = require('vdstyle');

local list = {};

-- who: the server's ai.target numbers
local WHO = {
    { 1, 'Any ally' }, { 14, 'Ally with lowest HP' }, { 11, '3 or more allies' }, { 3, 'You' }, { 0, 'Itself' }, { 8, 'Ally with hate' },
    { 4, 'Tank' }, { 5, 'Melee ally' }, { 6, 'Ranged ally' }, { 7, 'Caster ally' }, { 10, "KO'd player" }, { 2, 'Enemy' },
};

local EFFECTS = {
    { 3, 'Poison' }, { 4, 'Paralyze' }, { 5, 'Blind' }, { 6, 'Silence' }, { 7, 'Petrify' },
    { 8, 'Disease' }, { 31, 'Plague' }, { 9, 'Curse' }, { 13, 'Slow' }, { 2, 'Sleep' },
    { 11, 'Bind' }, { 12, 'Gravity' }, { 15, 'Doom' }, { 16, 'Amnesia' }, { 21, 'Addle' },
    { 194, 'Elegy' }, { 134, 'Dia' }, { 135, 'Bio' }, { 147, 'Attack Down' }, { 149, 'Defense Down' },
    { 156, 'Flash' }, { 10, 'Stun' }, { 33, 'Haste' }, { 40, 'Protect' }, { 41, 'Shell' },
    { 42, 'Regen' }, { 43, 'Refresh' }, { 37, 'Stoneskin' }, { 116, 'Phalanx' }, { 36, 'Blink' },
    { 66, 'Utsusemi shadows' }, { 39, 'Aquaveil' }, { 113, 'Reraise' }, { 214, 'March' }, { 198, 'Minuet' },
    { 199, 'Madrigal' }, { 196, 'Ballad' }, { 56, 'Berserk' }, { 57, 'Defender' }, { 68, 'Warcry' },
    { 62, 'Sentinel' }, { 353, 'Hasso' }, { 354, 'Seigan' }, { 67, 'Third Eye' }, { 419, 'Composure' },
};
local ELEMENTS = { { 1, 'fire' }, { 2, 'ice' }, { 3, 'wind' }, { 4, 'earth' }, { 5, 'lightning' }, { 6, 'water' }, { 7, 'light' }, { 8, 'dark' } };
local JOBS = { { 1, 'Warrior' }, { 2, 'Monk' }, { 3, 'White Mage' }, { 4, 'Black Mage' }, { 5, 'Red Mage' }, { 6, 'Thief' }, { 7, 'Paladin' },
    { 8, 'Dark Knight' }, { 9, 'Beastmaster' }, { 10, 'Bard' }, { 11, 'Ranger' }, { 12, 'Samurai' }, { 13, 'Ninja' }, { 14, 'Dragoon' },
    { 15, 'Summoner' }, { 16, 'Blue Mage' }, { 17, 'Corsair' }, { 18, 'Puppetmaster' }, { 19, 'Dancer' }, { 20, 'Scholar' },
    { 21, 'Geomancer' }, { 22, 'Rune Fencer' } };
local FAMILIES = { { 18, 'undead' }, { 1, 'an amorph' }, { 2, 'an aquan' }, { 3, 'an arcana' }, { 5, 'a beast' }, { 6, 'a beastman' }, { 7, 'a bird' },
    { 8, 'a demon' }, { 9, 'a dragon' }, { 10, 'an elemental' }, { 13, 'a lizard' }, { 16, 'a plantoid' }, { 19, 'vermin' } };

-- when: { ai.condition number, words (%s = the value), kind of value, first value }
local WHEN = {
    { 0, 'always' },
    { 1, 'HP below %s%%', 'percent', 50 }, { 2, 'HP at least %s%%', 'percent', 50 }, { 28, 'missing %s HP or more', 'hp', 500 },
    { 3, 'MP below %s%%', 'percent', 25 }, { 4, 'MP at least %s%%', 'percent', 50 },
    { 5, 'TP below %s', 'tp', 1000 }, { 6, 'TP at least %s', 'tp', 1000 },
    { 9, 'has %s', 'effect', 4 }, { 10, 'does not have %s', 'effect', 33 },
    { 11, 'has an effect that can be %s', 'flag', 1 },
    { 12, 'this Trust has hate' }, { 13, 'this Trust does not have hate' },
    { 20, 'is casting a spell' }, { 18, 'is readying a special move' }, { 17, 'is readying a weapon skill' },
    { 49, 'is weak to %s', 'element', 1 }, { 59, 'resists %s', 'element', 1 }, { 60, 'can absorb or annul %s', 'element', 1 },
    { 27, 'is %s', 'family', 18 },
    { 56, 'has %s HP or more', 'hundreds', 100 }, { 57, 'has less than %s HP', 'hundreds', 50 },
    { 8, 'is level %s or higher', 'level', 99 }, { 7, 'is below level %s', 'level', 75 },
    { 58, 'is %s or more levels above this Trust', 'level', 5 },
    { 61, 'has high %s for this Trust', 'stat', 1 }, { 62, 'has low %s for this Trust', 'stat', 2 },
    { 40, "takes %s less from this Trust's weapon", 'resist', 2500 },
    { 14, 'a skillchain can be closed' }, { 15, 'no skillchain is open' }, { 16, 'magic burst window is open' },
    { 50, '%s or more enemies on us', 'count', 3 },
    { 51, 'this Trust has HP below %s%%', 'percent', 50 }, { 52, 'this Trust has MP below %s%%', 'percent', 25 },
    { 53, 'this Trust has MP at least %s%%', 'percent', 50 }, { 45, 'this Trust has TP at least %s', 'tp', 1000 },
    { 54, 'is %s', 'trust' }, { 55, 'is a %s', 'job', 3 },
    { 41, 'party has a %s', 'job', 3 }, { 42, 'party has no %s', 'job', 3 }, { 25, 'party has a tank' }, { 26, 'party has no tank' },
    { 43, 'this Trust is behind the enemy' }, { 44, 'the enemy is facing this Trust' },
    { 39, 'every %s seconds at most', 'seconds', 60 }, { 22, '%s%% of the time', 'percent', 50 },
};
local RANGE = { percent = { 1, 100, 5 }, tp = { 100, 3000, 100 }, hp = { 1, 9999, 100 }, count = { 1, 30, 1 }, seconds = { 1, 3600, 5 },
    level = { 1, 200, 5 }, hundreds = { 1, 16000, 10 } };
local CHOICES = { effect = EFFECTS, element = ELEMENTS, job = JOBS, family = FAMILIES, flag = { { 1, 'dispelled' }, { 2, 'erased' } },
    stat = { { 1, 'attack' }, { 2, 'defense' }, { 3, 'evasion' }, { 4, 'magic defense' }, { 5, 'accuracy' } },
    resist = { { 1250, '12.5%' }, { 2500, '25%' }, { 5000, '50%' }, { 7500, '75%' } } };

local KINDS = { cure = 'Healing', nuke = 'Nukes', enfeebling = 'Enfeebling', enhancing = 'Enhancing', dark = 'Dark magic', divine = 'Divine magic',
    song = 'Songs', ninjutsu = 'Ninjutsu', bluemagic = 'Blue magic', geomancy = 'Geomancy', summoning = 'Summoning', magic = 'Other magic',
    ability = 'Abilities', weaponskill = 'Weapon skills' };
local PLANS = { { 'healer', 'Healer' }, { 'tank', 'Tank' }, { 'fighter', 'Fighter' }, { 'nuker', 'Nuker' }, { 'burst', 'Magic burst' } };
local SETS = { 'Normal', 'Boss', 'Farming', 'Set 4', 'Set 5', 'Set 6', 'Set 7', 'Set 8' };
local ALLY, SELF, ENEMY, KO = 0, 1, 2, 3; -- who an action lands on

local function find(options, value)
    for _, o in ipairs(options) do if o[1] == value then return o; end end
end

local function pretty(name)
    return (name:gsub('_', ' '):gsub('^%l', string.upper):gsub(' (i+v?)$', string.upper):gsub(' (vi*)$', string.upper));
end

local function whenWords(condition, roster)
    local when = find(WHEN, condition[1]);
    if not when then return 'a special condition'; end
    if not when[3] then return when[2]; end
    local value = tostring(condition[2]);
    if CHOICES[when[3]] then
        local choice = find(CHOICES[when[3]], condition[2]);
        value = choice and choice[2] or ('#' .. value);
    elseif when[3] == 'hundreds' then
        value = tostring(condition[2] * 100);
    elseif when[3] == 'trust' then
        value = 'another Trust';
        for _, t in pairs(roster) do if t.spell == condition[2] then value = t.name; end end
    end
    return (when[2]:gsub('%%s', (value:gsub('%%', '%%%%'))):gsub('%%%%', '%%'));
end

local function ruleWords(rule, roster)
    local who, parts = find(WHO, rule.who), {};
    for i, condition in ipairs(rule.when) do parts[i] = whenWords(condition, roster); end
    return (who and who[2] or 'Someone') .. ': ' .. table.concat(parts, ' and ');
end

-- An action fits a "who" when it has somewhere to land: Raise needs a KO'd player, a cure or buff needs an ally.
local function fits(side, who)
    if side == KO or who == 10 then return side == KO and who == 10; end
    return not (side == ALLY and who == 2);
end
list.fits = fits;

-- A rule that never gets its turn: an earlier rule of the same sort already covers every case.
local function hidden(rules)
    local out = {};
    local allies = { [14] = true, [3] = true, [8] = true, [4] = true, [5] = true, [6] = true, [7] = true, [0] = true };
    for j, rule in ipairs(rules) do
        for i = 1, rule.on and not rule.builtin and j - 1 or 0 do
            local above = rules[i];
            if above.on and not above.builtin and above.usable and #above.when == 1 and above.kind == 'cure' and rule.kind == 'cure' and
                above.name:find('cur', 1, true) and rule.name:find('cur', 1, true) and not (above.name .. rule.name):find('cursna', 1, true) and
                (above.who == rule.who or (above.who == 1 and allies[rule.who])) then
                local top = above.when[1];
                local covered = top[1] == 0;
                for _, condition in ipairs(rule.when) do covered = covered or (top[1] == 1 and condition[1] == 1 and top[2] >= condition[2]); end
                if covered then out[#out + 1] = { j, i }; break; end
            end
        end
    end
    return out;
end
list.hidden = hidden;

function list.new(send)
    local ui = {};
    local lists, draft, sequence = {}, nil, 0;

    local function state(id)
        lists[id] = lists[id] or {};
        return lists[id];
    end

    local function ask(id, trust, request)
        local s = state(id);
        if s.waiting then return; end
        sequence = sequence + 1;
        s.waiting = { nonce = tostring(sequence), expires = os.clock() + 20, rules = {}, actions = {}, kind = request };
        s.error = nil;
        send(string.format('!trustlist %d %d %d %s', id, trust.spell, sequence, request));
    end

    function ui.reset() lists, draft = {}, nil; end

    function ui.forget(id)
        lists[id] = nil;
        if draft and draft.id == id then draft = nil; end
    end

    function ui.tick()
        for _, s in pairs(lists) do
            if s.waiting and os.clock() >= s.waiting.expires then
                s.waiting, s.error = nil, 'The server did not answer. Press Refresh to see what was saved.';
            end
        end
    end

    -- The answer being read, if this line belongs to the question we asked.
    local function answer(nonce, id)
        local s = lists[tonumber(id)];
        if s and s.waiting and s.waiting.nonce == nonce then return s.waiting, s; end
    end

    function ui.read(text)
        if not text:find('[VT L', 1, true) then return false; end
        local nonce, id, _, set, off, changed = text:match('%[VT L%] (%d+)|(%d+)|(%d+)|(%d+)|([01])|([01])|%d+');
        if nonce then
            local w = answer(nonce, id);
            if w then w.set, w.off, w.changed = tonumber(set), off == '1', changed == '1'; end
            return true;
        end
        local rn, rid, _, row, on, who, r, sel, act, usable, when, name =
            text:match('%[VT Lr%] (%d+)|(%d+)|(%d+)|(%d+)|([01])|(%d+)|(%d+)%.(%d+)%.(%d+)|([01])|([%d%.;]*)|([^\r\n|]*)');
        if rn then
            local w = answer(rn, rid);
            if w then
                local rule = { on = on == '1', who = tonumber(who), action = r .. '.' .. sel .. '.' .. act, usable = usable == '1', name = name, when = {} };
                for c, a in when:gmatch('(%d+)%.(%d+)') do rule.when[#rule.when + 1] = { tonumber(c), tonumber(a) }; end
                w.rules[tonumber(row)] = rule;
            end
            return true;
        end
        local bn, bid, _, brow, bon, busable, words = text:match('%[VT Lb%] (%d+)|(%d+)|(%d+)|(%d+)|([01])|([01])|([^\r\n]*)');
        if bn then
            local w = answer(bn, bid);
            if w then w.rules[tonumber(brow)] = { builtin = words, on = bon == '1', usable = busable == '1' }; end
            return true;
        end
        local an, aid, _, side, kind, entries = text:match('%[VT La%] (%d+)|(%d+)|(%d+)|(%d)|(%w+)|([^\r\n]*)');
        if an then
            local w = answer(an, aid);
            if w then
                for key, action in entries:gmatch('([%d%.]+)=([^,]+)') do
                    w.actions[#w.actions + 1] = { key = key, name = action, side = tonumber(side), kind = kind };
                end
            end
            return true;
        end
        local en, eid = text:match('%[VT L end%] (%d+)|(%d+)|');
        if en then
            local w, s = answer(en, eid);
            if w then
                if w.kind == 'actions' then
                    s.actions, s.byKey = w.actions, {};
                    for _, action in ipairs(w.actions) do s.byKey[action.key] = action; end
                else
                    s.rules, s.set, s.off, s.changed = w.rules, w.set, w.off, w.changed;
                end
                s.waiting = nil;
            end
            return true;
        end
        local fn, fid, reason = text:match('%[VT L error%] (%d+)|(%d+)|%d+|([^\r\n]*)');
        if fn then
            local w, s = answer(fn, fid);
            if w then s.waiting, s.error = nil, reason; end
        end
        return true;
    end

    local function combo(label, preview, options, current, key)
        local picked;
        if imgui.BeginCombo(label, preview) then
            for _, o in ipairs(options) do
                if imgui.Selectable(o[2] .. '##' .. (key or label) .. tostring(o[1]), o[1] == current) then picked = o[1]; end
            end
            imgui.EndCombo();
        end
        return picked;
    end

    local function drawCondition(i, condition, roster, id)
        local options, when = {}, find(WHEN, condition[1]);
        for _, w in ipairs(WHEN) do options[#options + 1] = { w[1], (w[2]:gsub('%%s', '...'):gsub('%%%%', '%%')) }; end
        imgui.PushItemWidth(250);
        local picked = combo((i == 1 and 'When' or 'And') .. '##when' .. i, whenWords(condition, roster), options, condition[1], 'w' .. i);
        imgui.PopItemWidth();
        if picked and picked ~= condition[1] then
            when = find(WHEN, picked);
            condition[1], condition[2] = picked, when[4] or 0;
            if when[3] == 'trust' then
                for _, t in pairs(roster) do condition[2] = t.spell; break; end
            end
        end
        if not when or not when[3] then return; end

        local range = RANGE[when[3]];
        if range then
            local steps = range[3] == 1 and { -1, 1 } or { -range[3], range[3], -1, 1 };
            for n, step in ipairs(steps) do
                if vd.Button(string.format('%+d##v%d_%d', step, i, n)) then
                    condition[2] = math.max(range[1], math.min(range[2], condition[2] + step));
                end
                imgui.SameLine();
            end
            imgui.TextUnformatted(tostring(when[3] == 'hundreds' and condition[2] * 100 or condition[2]));
            return;
        end

        local choices = CHOICES[when[3]];
        if when[3] == 'trust' then
            choices = {};
            for tid, t in pairs(roster) do if tid ~= id then choices[#choices + 1] = { t.spell, t.name }; end end
            table.sort(choices, function (a, b) return a[2] < b[2]; end);
        end
        local now = find(choices, condition[2]);
        imgui.PushItemWidth(250);
        local value = combo('##value' .. i, now and now[2] or 'Choose', choices, condition[2], 'c' .. i);
        imgui.PopItemWidth();
        if value then condition[2] = value; end
    end

    local function drawDraft(id, trust, s, roster)
        vd.Eyebrow(draft.add and 'New rule' or ('Rule ' .. draft.row));
        imgui.PushItemWidth(250);
        local who = combo('Who##who', (find(WHO, draft.who) or { 0, '?' })[2], WHO, draft.who);
        imgui.PopItemWidth();
        if who then draft.who = who; end

        for i, condition in ipairs(draft.when) do
            drawCondition(i, condition, roster, id);
            if #draft.when > 1 and vd.Button('Remove condition##drop' .. i) then table.remove(draft.when, i); break; end
        end
        if #draft.when < 4 and vd.Button('And...##and') then draft.when[#draft.when + 1] = { 53, 25 }; end

        -- Do: the sort of action first, then the action, so no menu runs to a hundred lines.
        local kinds, seen, actions = {}, {}, {};
        for _, action in ipairs(s.actions) do
            if fits(action.side, draft.who) then
                if not seen[action.kind] then
                    seen[action.kind] = true;
                    kinds[#kinds + 1] = { action.kind, KINDS[action.kind] or pretty(action.kind) };
                end
                if action.kind == draft.kind then actions[#actions + 1] = { action.key, pretty(action.name) }; end
            end
        end
        if #kinds == 0 then
            imgui.TextWrapped('This Trust can do nothing for that. Choose someone else.');
        else
            imgui.PushItemWidth(250);
            local kind = combo('Do##kind', KINDS[draft.kind] or 'Choose', kinds, draft.kind);
            if kind and kind ~= draft.kind then draft.kind, draft.action = kind, nil; end
            local chosen = s.byKey[draft.action];
            if chosen and not fits(chosen.side, draft.who) then draft.action, chosen = nil, nil; end
            local action = combo('##action', chosen and pretty(chosen.name) or 'Choose', actions, draft.action);
            imgui.PopItemWidth();
            if action then draft.action = action; end
        end

        if draft.action and vd.Button('Save rule##save', nil, true) then
            local r, sel, act = draft.action:match('(%d+)%.(%d+)%.(%d+)');
            local words = { draft.add and 'add' or 'put', draft.row, draft.on and 1 or 0, draft.who, r, sel, act };
            for _, condition in ipairs(draft.when) do words[#words + 1] = condition[1]; words[#words + 1] = condition[2]; end
            ask(id, trust, table.concat(words, ' '));
            draft = nil;
            return;
        end
        if draft.action then imgui.SameLine(); end
        if vd.Button('Cancel##cancel') then draft = nil; end
    end

    function ui.draw(id, trust, roster)
        local s = state(id);
        if not s.waiting and not s.error then
            if not s.rules then ask(id, trust, 'get');
            elseif not s.actions then ask(id, trust, 'actions'); end
        end
        if s.error then imgui.TextWrapped(s.error); end
        if vd.Button('Refresh##list') and not s.waiting then s.error, s.rules, s.actions = nil, nil, nil; draft = nil; end
        imgui.SameLine();
        imgui.TextDisabled(s.waiting and 'Asking the server...' or s.changed and 'Your own list' or 'Acting as it normally does');
        if not s.rules or not s.actions then return; end

        for _, rule in ipairs(s.rules) do
            local action = rule.action and s.byKey[rule.action];
            rule.kind = action and action.kind or '';
        end

        local options = {};
        for i, name in ipairs(SETS) do options[i] = { i, name }; end
        imgui.PushItemWidth(120);
        local set = combo('Set##set', SETS[s.set] or '?', options, s.set);
        imgui.SameLine();
        local plan = combo('Load a plan##plan', 'Choose', PLANS, nil);
        imgui.PopItemWidth();
        if set and set ~= s.set then draft = nil; ask(id, trust, 'set ' .. set); end
        if plan then draft = nil; ask(id, trust, 'plan ' .. plan); end

        local on = { not s.off };
        if imgui.Checkbox('Gambits on##power', on) then ask(id, trust, 'power ' .. (on[1] and 1 or 0)); end
        for _, pair in ipairs(hidden(s.rules)) do
            imgui.TextWrapped(string.format('Rule %d will hardly ever run: rule %d above it covers the same case. Move rule %d up.', pair[1], pair[2], pair[1]));
        end

        imgui.Separator();
        if #s.rules == 0 then imgui.TextWrapped('No rules. This Trust only swings its weapon until you add one.'); end
        for i, rule in ipairs(s.rules) do
            local enabled = { rule.on };
            if imgui.Checkbox('##on' .. i, enabled) then ask(id, trust, string.format('on %d %d', i, enabled[1] and 1 or 0)); end
            imgui.SameLine();
            if vd.Button('^##up' .. i) and i > 1 then draft = nil; ask(id, trust, string.format('move %d %d', i, i - 1)); end
            imgui.SameLine();
            if vd.Button('v##down' .. i) and i < #s.rules then draft = nil; ask(id, trust, string.format('move %d %d', i, i + 1)); end
            imgui.SameLine();
            if rule.builtin then
                imgui.TextWrapped(string.format('%d. %s', i, rule.builtin));
            else
                if vd.Button('Edit##edit' .. i) then
                    draft = { id = id, row = i, on = rule.on, who = rule.who, action = rule.action, kind = rule.kind, when = {} };
                    for n, condition in ipairs(rule.when) do draft.when[n] = { condition[1], condition[2] }; end
                end
                imgui.SameLine();
                if vd.Button('X##del' .. i) then draft = nil; ask(id, trust, 'del ' .. i); end
                imgui.SameLine();
                imgui.TextWrapped(string.format('%d. %s', i, ruleWords(rule, roster)));
                vd.Eyebrow('      ' .. pretty(rule.name) .. (rule.usable and '' or ' (not at this level)'));
            end
            if draft and draft.id == id and not draft.add and draft.row == i then drawDraft(id, trust, s, roster); end
        end

        imgui.Separator();
        if draft and draft.id == id and draft.add then
            drawDraft(id, trust, s, roster);
            return;
        end
        if vd.Button('Add rule##add', nil, true) then
            draft = { id = id, add = true, row = 1, on = true, who = 1, when = { { 1, 50 } }, kind = s.actions[1] and s.actions[1].kind };
        end
        imgui.SameLine();
        if vd.Button('Start empty##clear') then draft = nil; ask(id, trust, 'clear'); end
        imgui.SameLine();
        if vd.Button('Back to normal##normal') then draft = nil; ask(id, trust, 'normal'); end
    end

    return ui;
end

return list;
