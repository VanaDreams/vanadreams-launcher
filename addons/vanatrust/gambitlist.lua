--[[
    gambitlist: the gambit window, laid out like Final Fantasy XII. One line a rule: On, number, target, action. Click a
    target or an action and the choices appear beside the list. The first rule that works, from the top, is what the Trust does.

    The server keeps the list and decides everything (its !trustlist command, written down in contracts/trustlist.json).
    A click shows at once and is sent in the background; when the last one is answered, the window shows what was saved.

    list.new(send) -> ui
        send(line)                    queues a chat command
        ui.reset(), ui.forget(id)     drop what is known (zoning, a Trust gone)
        ui.refresh(id)                ask for the list again the next time it is drawn
        ui.read(text) -> bool         a line from the server; true when it was ours
        ui.tick()                     time out lost answers
        ui.draw(id, roster) -> id     the window's inside; returns the Trust whose tab was picked.
                                      roster = { [id] = { name, spell } }
]]
local imgui = require('imgui');
local vd = require('vdstyle');

local list = {};

-- who: the server's ai.target numbers, and the tab each one is under
local WHO = {
    { 1, 'Ally', 'Any ally' }, { 14, 'Ally, lowest HP', 'The ally with the lowest HP' }, { 11, '3+ allies', '3 or more allies at once' },
    { 3, 'You', 'You' }, { 8, 'Ally with hate', 'The ally with hate' }, { 4, 'Tank', 'The tank' }, { 5, 'Melee ally', 'Melee allies' },
    { 6, 'Ranged ally', 'Ranged allies' }, { 7, 'Caster ally', 'Caster allies' }, { 10, "KO'd ally", "A KO'd player" },
    { 0, 'Self', 'This Trust' }, { 2, 'Foe', 'The enemy' },
};
local GROUPS = { { 'Ally', 1 }, { 'Self', 0 }, { 'Foe', 2 } };

local AILMENTS = {
    { 3, 'Poison' }, { 4, 'Paralyze' }, { 5, 'Blind' }, { 6, 'Silence' }, { 7, 'Petrify' },
    { 8, 'Disease' }, { 31, 'Plague' }, { 9, 'Curse' }, { 13, 'Slow' }, { 2, 'Sleep' },
    { 11, 'Bind' }, { 12, 'Gravity' }, { 15, 'Doom' }, { 16, 'Amnesia' }, { 21, 'Addle' },
    { 194, 'Elegy' }, { 134, 'Dia' }, { 135, 'Bio' }, { 147, 'Attack Down' }, { 149, 'Defense Down' },
    { 156, 'Flash' }, { 10, 'Stun' },
};
local BUFFS = {
    { 33, 'Haste' }, { 40, 'Protect' }, { 41, 'Shell' },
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

-- when: { ai.condition number, words (%s = the value), kind of value }
local WHEN = {
    { 0, 'Any' },
    { 1, 'HP < %s%%', 'percent' }, { 2, 'HP >= %s%%', 'percent' }, { 28, 'Missing %s HP', 'hp' },
    { 3, 'MP < %s%%', 'percent' }, { 4, 'MP >= %s%%', 'percent' }, { 5, 'TP < %s', 'tp' }, { 6, 'TP >= %s', 'tp' },
    { 9, 'Status = %s', 'effect' }, { 10, 'No %s', 'effect' }, { 11, 'Has an effect to be %s', 'flag' },
    { 12, 'This Trust has hate' }, { 13, 'This Trust has no hate' },
    { 20, 'Casting a spell' }, { 18, 'Readying a move' }, { 17, 'Readying a weapon skill' },
    { 49, 'Weak to %s', 'element' }, { 59, 'Resists %s', 'element' }, { 60, 'Absorbs or annuls %s', 'element' },
    { 27, 'Is %s', 'family' },
    { 56, 'Has %s HP or more', 'hundreds' }, { 57, 'Has less than %s HP', 'hundreds' },
    { 8, 'Level %s or higher', 'level' }, { 7, 'Below level %s', 'level' }, { 58, '%s+ levels above this Trust', 'level' },
    { 61, 'High %s', 'stat' }, { 62, 'Low %s', 'stat' },
    { 40, 'Takes %s less weapon damage', 'resist' },
    { 14, 'Skillchain can be closed' }, { 15, 'No skillchain open' }, { 16, 'Magic burst open' },
    { 50, '%s+ enemies on us', 'count' },
    { 51, 'This Trust HP < %s%%', 'percent' }, { 52, 'This Trust MP < %s%%', 'percent' },
    { 53, 'This Trust MP >= %s%%', 'percent' }, { 45, 'This Trust TP >= %s', 'tp' },
    { 54, 'Is %s', 'trust' }, { 55, 'Is a %s', 'job' },
    { 41, 'Party has a %s', 'job' }, { 42, 'Party has no %s', 'job' }, { 25, 'Party has a tank' }, { 26, 'Party has no tank' },
    { 43, 'This Trust is behind it' }, { 44, 'Facing this Trust' },
    { 39, 'Once every %s seconds', 'seconds' }, { 22, '%s%% of the time', 'percent' },
};
local RANGE = { percent = { 1, 100, 5 }, tp = { 100, 3000, 100 }, hp = { 1, 9999, 100 }, count = { 1, 30, 1 }, seconds = { 1, 3600, 5 },
    level = { 1, 200, 5 }, hundreds = { 1, 16000, 10 } };
local EFFECTS = {};
for _, part in ipairs({ AILMENTS, BUFFS }) do for _, e in ipairs(part) do EFFECTS[#EFFECTS + 1] = e; end end
local CHOICES = { effect = EFFECTS, element = ELEMENTS, job = JOBS, family = FAMILIES, flag = { { 1, 'dispelled' }, { 2, 'erased' } },
    stat = { { 1, 'attack' }, { 2, 'defense' }, { 3, 'evasion' }, { 4, 'magic defense' }, { 5, 'accuracy' } },
    resist = { { 1250, '12.5%' }, { 2500, '25%' }, { 5000, '50%' }, { 7500, '75%' } } };

local KINDS = { cure = 'Healing', nuke = 'Nukes', enfeebling = 'Enfeebling', enhancing = 'Enhancing', dark = 'Dark magic', divine = 'Divine magic',
    song = 'Songs', ninjutsu = 'Ninjutsu', bluemagic = 'Blue magic', geomancy = 'Geomancy', summoning = 'Summoning', magic = 'Other magic',
    ability = 'Abilities', weaponskill = 'Weapon skills' };
-- The ready-made choices under each heading: { condition, values }. No values: every choice there is, or none needed.
-- only / never: the tabs a heading or a choice is for (1 Ally, 0 Self, 2 Foe).
local SHOW = {
    { 'common', 'Most used' },
    { 'hp', 'HP', { { 1, { 90, 75, 60, 50, 33, 25, 10 } }, { 2, { 90, 75, 50, 25 } }, { 28, { 500, 1000, 2000 } } } },
    { 'mp', 'MP and TP', { { 3, { 75, 50, 25, 10 } }, { 4, { 75, 50, 25 } }, { 6, { 1000, 2000, 3000 } }, { 5, { 1000, 2000, 3000 } } } },
    { 'ailments', 'Ailments', { { 9, AILMENTS }, { 11, { 2 }, never = 2 }, { 10, AILMENTS, only = 2 } } },
    { 'buffs', 'Buffs', { { 10, BUFFS }, { 9, BUFFS }, { 11, { 1 } } } },
    { 'weak', 'Strengths and weaknesses', { { 49 }, { 59 }, { 60 }, { 62 }, { 61 }, { 40 } }, only = 2 },
    { 'kind', 'What it is', { { 27 }, { 58, { 1, 3, 5, 10 } }, { 8, { 50, 75, 99, 110, 119 } }, { 7, { 50, 75, 99 } },
        { 56, { 50, 100, 500, 1000 } }, { 57, { 50, 100, 500 } } }, only = 2 },
    { 'person', 'Job or name', { { 54 }, { 55 } }, only = 1 },
    { 'fight', 'During the fight', { { 20, never = 0 }, { 18, never = 0 }, { 17, never = 0 }, { 16 }, { 14 }, { 15 }, { 50, { 2, 3, 4, 5 } },
        { 43 }, { 44 }, { 39, { 30, 60, 180, 300 } }, { 22, { 75, 50, 25 } } } },
    { 'self', 'This Trust', { { 12 }, { 13 }, { 51, { 75, 50, 25 } }, { 52, { 50, 25 } }, { 53, { 75, 50, 25 } }, { 45, { 1000, 2000, 3000 } } }, never = 0 },
    { 'party', 'The party', { { 25 }, { 26 }, { 41 }, { 42 } } },
};
local COMMON = {
    [1] = { { 0, 0 }, { 1, 75 }, { 1, 50 }, { 1, 33 }, { 1, 25 }, { 9, 3 }, { 9, 4 }, { 9, 6 }, { 9, 9 }, { 10, 33 }, { 10, 40 }, { 10, 41 } },
    [0] = { { 0, 0 }, { 1, 50 }, { 1, 25 }, { 3, 50 }, { 3, 25 }, { 6, 1000 }, { 13, 0 }, { 12, 0 }, { 50, 3 } },
    [2] = { { 0, 0 }, { 20, 0 }, { 18, 0 }, { 16, 0 }, { 14, 0 }, { 2, 50 }, { 1, 50 }, { 1, 25 }, { 49, 1 }, { 49, 2 }, { 49, 5 }, { 27, 18 } },
};
list.WHEN, list.SHOW, list.COMMON = WHEN, SHOW, COMMON;

local PLANS = { { 'normal', 'Normal behavior' }, { 'plan healer', 'Healer' }, { 'plan tank', 'Tank' }, { 'plan fighter', 'Fighter' },
    { 'plan nuker', 'Nuker' }, { 'plan burst', 'Magic burst' }, { 'clear', 'Empty list' } };
local SETS = { 'Normal', 'Boss', 'Farming', 'Set 4', 'Set 5', 'Set 6', 'Set 7', 'Set 8' };
local ALLY, SELF, ENEMY, KO = 0, 1, 2, 3; -- who an action lands on

local function find(options, value)
    for _, o in ipairs(options) do if o[1] == value then return o; end end
end

local function pretty(name)
    return (name:gsub('_', ' '):gsub('^%l', string.upper):gsub(' i+v?$', string.upper):gsub(' vi*$', string.upper));
end

local function groupOf(who)
    return (who == 0 or who == 2) and who or 1;
end

local function whenWords(condition, who, roster)
    local when = find(WHEN, condition[1]);
    if not when then return 'Special condition'; end
    if not when[3] then return who == 0 and when[1] == 12 and 'Has hate' or who == 0 and when[1] == 13 and 'No hate' or when[2]; end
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

-- "Ally: HP < 50%". short: only the first condition.
local function targetWords(rule, roster, short)
    if rule.who == 10 then return "Ally: KO'd"; end
    local who, parts = find(WHO, rule.who), {};
    for i, condition in ipairs(rule.when) do parts[i] = whenWords(condition, rule.who, roster); end
    return (who and who[2] or 'Someone') .. ': ' .. (short and parts[1] or table.concat(parts, ' and '));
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

local function copy(rule)
    local out = {};
    for k, v in pairs(rule) do out[k] = v; end
    if rule.when then
        out.when = {};
        for i, condition in ipairs(rule.when) do out.when[i] = { condition[1], condition[2] }; end
    end
    return out;
end

-- A rule in the words of "put" and "add".
local function ruleArgs(rule)
    local r, sel, act = rule.action:match('(%d+)%.(%d+)%.(%d+)');
    local words = { rule.on and 1 or 0, rule.who, r, sel, act };
    for _, condition in ipairs(rule.when) do words[#words + 1] = condition[1]; words[#words + 1] = condition[2]; end
    return table.concat(words, ' ');
end

function list.new(send)
    local ui = {};
    local lists, sequence = {}, 0;
    local pick = {}; -- what is being chosen: row, side ('target' or 'action'), condition, who, show, kind, custom
    local draft;     -- a rule that has no action yet, so it can't be saved: { id, row, rule }

    local function state(id)
        lists[id] = lists[id] or { todo = {}, undo = {} };
        return lists[id];
    end

    local function ask(id, s, request)
        sequence = sequence + 1;
        s.waiting = { nonce = tostring(sequence), expires = os.clock() + 20, rules = {}, actions = {}, kind = request };
        send(string.format('!trustlist %d %d %d %s', id, s.spell, sequence, request));
    end

    local function sendNext(id, s)
        if not s.waiting and #s.todo > 0 then ask(id, s, table.remove(s.todo, 1)); end
    end

    local function stop(s)
        s.waiting, s.loading, s.confirm, s.todo, s.undo = nil, false, nil, {}, {};
        draft = nil;
    end

    -- The server said no. A change: say why and show what it has saved. A question: stop, so it is not asked forever.
    local function refused(s, request, reason)
        stop(s);
        if request == 'get' or request == 'actions' then s.error = reason; else s.notice, s.rules = reason, nil; end
    end

    -- One change: shown now by apply, sent in turn. Without apply, the window waits for the server's list.
    -- back = { request, apply } takes it back. The first change to a normal list is taken back by "normal".
    local function change(id, s, request, apply, back)
        if s.loading or s.error then return; end
        if back then
            s.undo[#s.undo + 1] = back;
            if #s.undo > 50 then table.remove(s.undo, 1); end
        end
        s.notice = nil;
        if apply then apply(s); else s.loading, draft = true, nil; end
        s.todo[#s.todo + 1] = request;
        sendNext(id, s);
    end

    local function edit(id, s, request, apply, backRequest, backApply)
        local back = s.changed and { backRequest, backApply } or { 'normal' };
        change(id, s, request, function () apply(s); s.changed = true; end, back);
    end

    local function put(id, s, row, rule)
        local before = s.rules[row];
        edit(id, s, string.format('put %d %s', row, ruleArgs(rule)), function (now) now.rules[row] = rule; end,
            string.format('put %d %s', row, ruleArgs(before)), function (now) now.rules[row] = before; end);
    end

    local function insert(id, s, row, rule)
        edit(id, s, string.format('add %d %s', row, ruleArgs(rule)), function (now) table.insert(now.rules, row, rule); end,
            'del ' .. row, function (now) table.remove(now.rules, row); end);
    end

    local function remove(id, s, row)
        local before = s.rules[row];
        edit(id, s, 'del ' .. row, function (now) table.remove(now.rules, row); end,
            string.format('add %d %s', row, ruleArgs(before)), function (now) table.insert(now.rules, row, before); end);
    end

    local function move(id, s, from, to)
        local function apply(a, b) return function (now) table.insert(now.rules, b, table.remove(now.rules, a)); end end
        edit(id, s, string.format('move %d %d', from, to), apply(from, to), string.format('move %d %d', to, from), apply(to, from));
    end

    local function switch(id, s, row)
        local on = not s.rules[row].on;
        local function apply(value) return function (now) now.rules[row].on = value; end end
        edit(id, s, string.format('on %d %d', row, on and 1 or 0), apply(on), string.format('on %d %d', row, on and 0 or 1), apply(not on));
    end

    local function power(id, s)
        local off = not s.off;
        local function apply(value) return function (now) now.off = value; end end
        change(id, s, 'power ' .. (off and 0 or 1), apply(off), { 'power ' .. (off and 1 or 0), apply(not off) });
    end

    -- Replaces every rule. A list the player made can't be brought back, so it is asked first (see drawConfirm).
    local function replace(id, s, request)
        if s.changed then s.undo = {}; end
        pick = {};
        change(id, s, request, nil, not s.changed and { 'normal' } or nil);
    end

    function ui.reset() lists, draft, pick = {}, nil, {}; end

    function ui.forget(id)
        lists[id] = nil;
        if draft and draft.id == id then draft = nil; end
    end

    function ui.refresh(id)
        local s = lists[id];
        if s and not s.waiting then stop(s); s.error, s.notice, s.rules, s.actions = nil, nil, nil, nil; end
    end

    function ui.tick()
        for _, s in pairs(lists) do
            if s.waiting and os.clock() >= s.waiting.expires then
                stop(s);
                s.error = 'The server did not answer, so the last change may not be saved.';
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
                elseif #s.todo == 0 then -- with more changes on the way, this answer is already out of date
                    s.rules, s.set, s.off, s.changed, s.loading = w.rules, w.set, w.off, w.changed, false;
                end
                s.waiting = nil;
                sendNext(tonumber(eid), s);
            end
            return true;
        end
        local fn, fid, reason = text:match('%[VT L error%] (%d+)|(%d+)|%d+|([^\r\n]*)');
        if fn then
            local w, s = answer(fn, fid);
            if w then refused(s, w.kind, reason); end
        end
        return true;
    end

    -----------------------------------
    -- Drawing
    -----------------------------------
    local function tip(text)
        if text and imgui.IsItemHovered() then imgui.SetTooltip(text); end
    end

    -- Cut to fit, with dots, so a long rule never runs into the next column.
    local function fitted(text, width)
        if imgui.CalcTextSize(text) <= width then return text, false; end
        repeat text = text:sub(1, -2); until #text <= 1 or imgui.CalcTextSize(text .. '...') <= width;
        return text .. '...', true;
    end

    -- A box in the list: dark, gold when picked, faded when it does nothing now.
    local function cell(label, key, width, picked, faded, hint, centred)
        local C = vd.colors;
        local back, words = picked and C.gold or C.boxmid, picked and C.ink or C.cream;
        imgui.PushStyleColor(ImGuiCol_Button, back);
        imgui.PushStyleColor(ImGuiCol_ButtonHovered, picked and C.goldsoft or C.velvet);
        imgui.PushStyleColor(ImGuiCol_ButtonActive, C.goldsoft);
        imgui.PushStyleColor(ImGuiCol_Text, { words[1], words[2], words[3], faded and 0.5 or 1 });
        imgui.PushStyleVar(ImGuiStyleVar_ButtonTextAlign, { centred and 0.5 or 0, 0.5 });
        imgui.PushStyleVar(ImGuiStyleVar_FramePadding, { 8, 4 });
        local text, short = fitted(label, width - 16);
        local clicked = imgui.Button(text .. '##' .. key, { width, 0 });
        imgui.PopStyleVar(2);
        imgui.PopStyleColor(4);
        tip(hint or (short and label) or nil);
        return clicked;
    end

    -- A row of pills that wraps, the picked one gold.
    local function pills(options, current, key, width)
        local picked, used = nil, 0;
        for i, o in ipairs(options) do
            local w = imgui.CalcTextSize(o[2]) + 24;
            if i > 1 and used + w + 8 <= width then imgui.SameLine(); used = used + w + 8; else used = w; end
            if vd.Button(o[2] .. '##' .. key .. tostring(o[1]), nil, o[1] == current) then picked = o[1]; end
        end
        return picked;
    end

    local function combo(label, preview, options, current, width)
        local picked;
        imgui.PushItemWidth(width);
        if imgui.BeginCombo(label, preview) then
            for _, o in ipairs(options) do
                if imgui.Selectable(o[3] or o[2], o[1] == current) then picked = o[1]; end
            end
            imgui.EndCombo();
        end
        imgui.PopItemWidth();
        return picked;
    end

    local function allowed(entry, group)
        return (entry.only == nil or entry.only == group) and entry.never ~= group;
    end

    -- The choices under a heading, as { condition, argument } pairs.
    local function choicesFor(show, who, roster, id)
        local group, out = groupOf(who), {};
        if who == 10 then return { { 0, 0 } }; end -- KO'd: there is nothing else to check
        if show == 'common' then return COMMON[group]; end
        for _, entry in ipairs(find(SHOW, show)[3]) do
            if allowed(entry, group) then
                local when = find(WHEN, entry[1]);
                if when[3] == 'trust' then
                    for tid, t in pairs(roster) do if tid ~= id then out[#out + 1] = { entry[1], t.spell }; end end
                elseif not when[3] then
                    out[#out + 1] = { entry[1], 0 };
                else
                    for _, value in ipairs(entry[2] or CHOICES[when[3]]) do
                        out[#out + 1] = { entry[1], type(value) == 'table' and value[1] or value };
                    end
                end
            end
        end
        return out;
    end
    ui.choicesFor = choicesFor;

    local function actionFits(s, rule)
        local action = rule.action and s.byKey[rule.action];
        return action ~= nil and fits(action.side, rule.who);
    end

    -- The rule on a row, with the one still being made in its place.
    local function ruleAt(id, s, row)
        if draft and draft.id == id and draft.row == row then return draft.rule; end
        return s.rules[row];
    end

    local function open(rule, row, side, condition)
        pick = { row = row, side = side, condition = condition or 1, who = rule and rule.who or 1, show = 'common',
            kind = rule and rule.kind ~= '' and rule.kind or nil };
    end

    -- Save a finished rule; one without a fitting action waits for the player to choose it.
    local function keep(id, s, row, rule)
        if actionFits(s, rule) then
            local action = s.byKey[rule.action];
            rule.name, rule.kind, rule.usable = action.name, action.kind, true;
            draft = nil;
            if row > #s.rules then insert(id, s, row, rule); else put(id, s, row, rule); end
            return;
        end
        rule.action, rule.name, rule.kind = nil, nil, '';
        draft = { id = id, row = row, rule = rule };
        open(rule, row, 'action');
    end

    local function choose(id, s, rule, condition)
        local new = rule and copy(rule) or { on = true, when = {}, kind = '' };
        new.who = pick.who;
        if condition[1] == 0 or new.who == 10 then
            new.when, pick.condition = { { 0, 0 } }, 1; -- "Any" stands alone
        else
            new.when[pick.condition] = { condition[1], condition[2] };
        end
        keep(id, s, pick.row, new);
    end

    local function drawCustom(id, s, rule, group)
        local options = {};
        for _, heading in ipairs(SHOW) do
            for _, entry in ipairs(allowed(heading, group) and heading[3] or {}) do
                local when = find(WHEN, entry[1]);
                if allowed(entry, group) and RANGE[when[3]] then
                    options[#options + 1] = { entry[1], (when[2]:gsub('%%s', '...'):gsub('%%%%', '%%')) };
                end
            end
        end
        local custom = pick.custom;
        vd.Eyebrow('Exact number');
        local condition = combo('##customwhen', find(options, custom.condition)[2], options, custom.condition, -1);
        if condition then custom.condition = condition; end
        local when = find(WHEN, custom.condition);
        local range, scale = RANGE[when[3]], when[3] == 'hundreds' and 100 or 1;
        imgui.PushItemWidth(-1);
        imgui.InputInt('##customvalue', custom.value, scale, scale * 10);
        imgui.PopItemWidth();
        imgui.TextDisabled(string.format('From %d to %d', range[1] * scale, range[2] * scale));
        if vd.Button('Use it##customuse', nil, true) then
            local value = math.max(range[1], math.min(range[2], math.floor(custom.value[1] / scale)));
            pick.custom = nil;
            choose(id, s, rule, { custom.condition, value });
            return;
        end
        imgui.SameLine();
        if vd.Button('Back##customback') then pick.custom = nil; end
    end

    local function drawTargets(id, s, rule, roster, width)
        vd.Eyebrow('Choose a target for rule ' .. pick.row);
        local group = groupOf(pick.who);
        local tabs = {};
        for i, g in ipairs(GROUPS) do tabs[i] = { g[2], g[1] }; end
        local tab = pills(tabs, group, 'group', width);
        if tab and tab ~= group then
            pick.who, pick.show, pick.custom, group = tab, 'common', nil, tab;
        end
        if group == 1 then
            local allies = {};
            for _, w in ipairs(WHO) do if groupOf(w[1]) == 1 then allies[#allies + 1] = w; end end
            local who = combo('##which', find(WHO, pick.who)[3], allies, pick.who, -1);
            if who then pick.who = who; end
        end

        -- Several conditions: which one is being changed, and a way to take one out.
        if rule and #rule.when > 1 or pick.condition > 1 then
            imgui.Separator();
            imgui.TextDisabled('All of these must be true:');
            for i, condition in ipairs(rule.when) do
                if vd.Button('x##drop' .. i) then
                    local new = copy(rule);
                    table.remove(new.when, i);
                    pick.condition = 1;
                    keep(id, s, pick.row, new);
                    return;
                end
                tip('Take this condition out');
                imgui.SameLine();
                if vd.Selectable(whenWords(condition, rule.who, roster) .. '##part' .. i, i == pick.condition) then pick.condition = i; end
            end
            if pick.condition > #rule.when then imgui.TextDisabled('Choose one more below.'); end
            imgui.Separator();
        end
        if pick.custom then return drawCustom(id, s, rule, group); end

        if pick.who ~= 10 then
            local headings = {};
            for _, h in ipairs(SHOW) do if allowed(h, group) then headings[#headings + 1] = h; end end
            local plain = {};
            for i, h in ipairs(headings) do plain[i] = { h[1], h[2] }; end
            local show = combo('##show', 'Show: ' .. find(SHOW, pick.show)[2], plain, pick.show, -1);
            if show then pick.show = show; end
        end

        local now = rule and rule.who == pick.who and rule.when[pick.condition];
        for i, condition in ipairs(choicesFor(pick.show, pick.who, roster, id)) do
            if not (condition[1] == 0 and pick.condition > 1) then
                local same = now and now[1] == condition[1] and now[2] == condition[2];
                local words = targetWords({ who = pick.who, when = { condition } }, roster);
                if vd.Selectable(words .. '##choice' .. i, same) then
                    choose(id, s, rule, condition);
                    return;
                end
            end
        end
        if pick.who == 10 then return; end
        if vd.Selectable('Custom number...##custom', false) then
            local when = now and find(WHEN, now[1]);
            local known = when and RANGE[when[3]];
            pick.custom = { condition = known and now[1] or 1, value = { known and now[2] * (when[3] == 'hundreds' and 100 or 1) or 50 } };
        end
        if rule and rule.action and #rule.when < 4 and pick.condition <= #rule.when and rule.when[1][1] ~= 0 then
            imgui.Separator();
            if vd.Button('Add condition##and') then pick.condition = #rule.when + 1; end
            tip('The rule then needs every condition to be true.\nFor example: Foe: Magic burst open, and weak to fire.');
        end
    end

    local function drawActions(id, s, rule, width)
        vd.Eyebrow('Choose an action for rule ' .. pick.row);
        local kinds, seen = {}, {};
        for _, action in ipairs(s.actions) do
            if fits(action.side, rule.who) and not seen[action.kind] then
                seen[action.kind] = true;
                kinds[#kinds + 1] = { action.kind, KINDS[action.kind] or pretty(action.kind) };
            end
        end
        if #kinds == 0 then
            imgui.TextWrapped('This Trust can do nothing for that target. Choose another target.');
            return;
        end
        if not seen[pick.kind] then pick.kind = kinds[1][1]; end
        local kind = pills(kinds, pick.kind, 'kind', width);
        if kind then pick.kind = kind; end
        for _, action in ipairs(s.actions) do
            if action.kind == pick.kind and fits(action.side, rule.who) then
                if vd.Selectable(pretty(action.name) .. '##do' .. action.key, rule.action == action.key) then
                    local new = copy(rule);
                    new.action = action.key;
                    keep(id, s, pick.row, new);
                    return;
                end
            end
        end
    end

    local function drawConfirm(id, s, name)
        vd.Eyebrow('Replace your list?');
        imgui.TextWrapped(string.format("This replaces the rules you made for %s in the set \"%s\". They can't be brought back.", name, SETS[s.set] or '?'));
        imgui.TextWrapped('To keep them, press Keep my list and choose another set first.');
        if vd.Button('Replace##yes', nil, true) then
            local request = s.confirm;
            s.confirm = nil;
            replace(id, s, request);
            return;
        end
        imgui.SameLine();
        if vd.Button('Keep my list##no') then s.confirm = nil; end
    end

    local function drawPanel(id, s, roster, width)
        if s.confirm then return drawConfirm(id, s, roster[id].name); end
        local rule = pick.row and ruleAt(id, s, pick.row);
        if not pick.row or (not rule and pick.row ~= #s.rules + 1) then
            vd.Eyebrow('How it works');
            imgui.TextWrapped(roster[id].name .. ' reads the list from the top, does the first rule that works, then starts again from the top.');
            imgui.TextWrapped('Put emergencies first and attacks last.');
            imgui.TextWrapped('Click a target or an action to change it.');
        elseif rule and rule.builtin then
            vd.Eyebrow('Rule ' .. pick.row);
            imgui.TextWrapped(rule.builtin);
            imgui.TextWrapped('This is one of the special rules ' .. roster[id].name .. ' comes with. You can move it or turn it off, but not change it.');
        elseif pick.side == 'action' and rule then
            drawActions(id, s, rule, width);
        else
            drawTargets(id, s, rule, roster, width);
        end
    end

    local function drawRules(id, s, roster, width)
        local gap = 6;
        local onW, numberW = 44, 24;
        local rest = width - onW - numberW - gap * 3;
        local targetW = math.floor(rest * 0.58);
        local actionW = rest - targetW;
        local targetX = onW + numberW + gap * 2;
        imgui.SetCursorPosX(targetX + 8);
        vd.Eyebrow('Target');
        imgui.SameLine(targetX + targetW + gap + 8);
        vd.Eyebrow('Action');

        local covered = {};
        for _, pair in ipairs(hidden(s.rules)) do covered[pair[1]] = pair[2]; end
        local last = #s.rules + 1;
        for i = 1, last do
            local rule = ruleAt(id, s, i);
            local on = rule and rule.on and not s.off;
            if i < last then
                if cell(rule.on and 'On' or 'Off', 'on' .. i, onW, on, not on, rule.on and 'Turn this rule off' or 'Turn this rule on', true) and not (draft and draft.id == id and draft.row == i) then
                    switch(id, s, i);
                end
                imgui.SameLine(onW + gap);
            else
                imgui.SetCursorPosX(onW + gap);
            end
            imgui.AlignTextToFramePadding();
            if covered[i] then vd.Status(i .. '!', vd.Warn); else imgui.TextDisabled(tostring(i)); end
            if covered[i] then
                tip(string.format('Rule %d will hardly ever run: rule %d above it covers the same case.\nMove rule %d up.', i, covered[i], i));
            end

            imgui.SameLine(targetX);
            local mine = pick.row == i and not s.confirm;
            if not rule then
                if cell('Add a target', 'target' .. i, targetW, mine, not mine, 'Add a new rule') then draft = nil; open(nil, i, 'target'); end
            elseif rule.builtin then
                local name, does = rule.builtin:match('^(.-) %- (.*)$');
                does = does and does:gsub('^%l', string.upper);
                if cell(does or rule.builtin, 'target' .. i, targetW, mine, not on or not rule.usable, rule.builtin) then draft = nil; open(nil, i, 'target'); end
                imgui.SameLine(targetX + targetW + gap);
                if cell(name or 'Special', 'action' .. i, actionW, mine, not on or not rule.usable, rule.builtin) then draft = nil; open(nil, i, 'target'); end
            else
                local target, words = nil, targetWords(rule, roster, true);
                if #rule.when > 1 then -- the count always shows, however long the first condition is
                    local more = string.format('  (+%d more)', #rule.when - 1);
                    target, words = targetWords(rule, roster), fitted(words, targetW - 16 - imgui.CalcTextSize(more)) .. more;
                end
                if cell(words, 'target' .. i, targetW, mine and pick.side == 'target', not on, target) then
                    if draft and draft.row ~= i then draft = nil; end
                    open(rule, i, 'target');
                end
                imgui.SameLine(targetX + targetW + gap);
                local low = rule.action and not rule.usable;
                if cell(rule.action and pretty(rule.name) or 'Choose an action', 'action' .. i, actionW, mine and pick.side == 'action', not on or low,
                    low and roster[id].name .. " can't use this at its level now. The rule works again when it can." or nil) then
                    if draft and draft.row ~= i then draft = nil; end
                    open(rule, i, 'action');
                end
            end
        end
        if #s.rules == 0 then imgui.TextWrapped('No rules. ' .. roster[id].name .. ' only swings its weapon until you add one.'); end
    end

    local function drawTop(id, s, roster, width)
        local trusts = {};
        for tid, t in pairs(roster) do trusts[#trusts + 1] = { tid, t.name }; end
        table.sort(trusts, function (a, b) return a[1] < b[1]; end);
        local picked = pills(trusts, id, 'trust', width);
        if picked and picked ~= id then pick, draft = {}, nil; return picked; end
        if not s.rules or not s.actions then return; end

        if vd.Button((s.off and 'Gambits: Off' or 'Gambits: On') .. '##power', nil, not s.off) then power(id, s); end
        tip(s.off and 'Off: this Trust only swings its weapon.' or 'On: this Trust follows the list below.');
        local options = {};
        for i, name in ipairs(SETS) do options[i] = { i, name }; end
        imgui.SameLine();
        local set = combo('##set', 'Set: ' .. (SETS[s.set] or '?'), options, s.set, 140);
        tip('Each Trust keeps 8 lists, so a boss can have its own.');
        imgui.SameLine();
        local plan = combo('##plan', 'Start from: ' .. (s.changed and 'your own list' or 'normal behavior'), PLANS, nil, 220);
        tip('Fill the list with a ready-made one, then change what you like.');
        if set and set ~= s.set then
            local before = s.set;
            pick, s.confirm = {}, nil;
            change(id, s, 'set ' .. set, nil, { 'set ' .. before });
        end
        if plan and not s.loading then
            if s.changed and #s.rules > 0 then s.confirm, draft = plan, nil; else replace(id, s, plan); end
        end
    end

    local function drawBottom(id, s)
        local row, count = pick.row, #s.rules;
        local real = row and row <= count and not draft;
        if vd.Button('Move up##up') and real and row > 1 then move(id, s, row, row - 1); pick.row = row - 1; end
        tip('Rules nearer the top are tried first.');
        imgui.SameLine();
        if vd.Button('Move down##down') and real and row < count then move(id, s, row, row + 1); pick.row = row + 1; end
        imgui.SameLine();
        if vd.Button('Remove##remove') and row then
            if draft then draft, pick = nil, {};
            elseif real and not s.rules[row].builtin then remove(id, s, row); pick = {}; end
        end
        if real and s.rules[row].builtin then tip("A Trust's own rule can't be removed. Turn it off instead."); end
        imgui.SameLine();
        if vd.Button('Undo##undo') then
            if draft then draft, pick = nil, {};
            elseif #s.undo > 0 and not s.loading then
                local back = table.remove(s.undo);
                pick, s.confirm = {}, nil;
                change(id, s, back[1], back[2]);
            end
        end
        imgui.SameLine();
        imgui.TextDisabled((s.loading or s.waiting or #s.todo > 0) and 'Saving...' or draft and 'Not saved yet' or 'Saved');
    end

    function ui.draw(id, roster)
        local s = state(id);
        s.spell = roster[id].spell;
        if not s.waiting and not s.error then
            if not s.rules then ask(id, s, 'get'); elseif not s.actions then ask(id, s, 'actions'); end
        end
        local width, height = imgui.GetWindowSize();
        width = width - imgui.GetStyle().WindowPadding.x * 2;
        local other = drawTop(id, s, roster, width);
        if other then return other; end
        if s.error then
            imgui.TextWrapped(s.error);
            if vd.Button('Try again##again', nil, true) then ui.refresh(id); end
            return id;
        end
        if s.notice then vd.Status(s.notice, vd.Warn); end
        if not s.rules or not s.actions then
            imgui.TextDisabled('Asking the server what ' .. roster[id].name .. ' does...');
            return id;
        end
        for _, rule in ipairs(s.rules) do
            local action = rule.action and s.byKey[rule.action];
            rule.kind = action and action.kind or '';
        end

        -- Beside the list; under it when the window is narrow.
        local wide = width >= 560;
        local footer = imgui.GetFrameHeight() + 10;
        local panelW = wide and math.max(230, math.floor(width * 0.36)) or width;
        local listW = wide and width - panelW - 8 or width;
        imgui.BeginChild('rules', { listW, wide and -footer or math.floor(height * 0.4) }, ImGuiChildFlags_None);
        drawRules(id, s, roster, listW - 14);
        imgui.EndChild();
        if wide then imgui.SameLine(); end
        imgui.BeginChild('choices', { wide and panelW or 0, -footer }, ImGuiChildFlags_Borders);
        if s.loading then imgui.TextDisabled('Loading the list...'); else drawPanel(id, s, roster, panelW - 30); end
        imgui.EndChild();
        drawBottom(id, s);
        return id;
    end

    return ui;
end

return list;
