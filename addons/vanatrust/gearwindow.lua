--[[
    gearwindow: what each Trust wears, one line a slot, and the pieces that could go there instead.

    The server decides what is worn and what can be (its !trustwear command, written down in contracts/trustwear.json).
    Names, descriptions, augments and bags come from the game itself (pieces.lua). A click shows at once and is sent in the
    background; the server's answer then shows what is really worn.

    gear.new(send) -> ui
        send(line)                     queues a chat command
        ui.reset(), ui.forget(id)      drop what is known (zoning, a Trust gone)
        ui.refresh(id)                 ask again the next time it is drawn
        ui.read(text) -> bool          a line from the server; true when it was ours
        ui.tick()                      time out lost answers
        ui.draw(id, roster, auto) -> id   the window's inside; returns the Trust whose tab was picked.
                                       roster = { [id] = { name, spell } }; auto = false when automatic gear is off
]]
local imgui = require('imgui');
local vd = require('vdstyle');
local controls = require('controls');
local pieces = require('pieces');
local tip, cell, pills = controls.tip, controls.cell, controls.pills;

local gear = {};

local SLOTS = { [0] = 'Main', 'Sub', 'Range', 'Ammo', 'Head', 'Body', 'Hands', 'Legs', 'Feet', 'Neck', 'Waist', 'Ear 1', 'Ear 2',
    'Ring 1', 'Ring 2', 'Back' };
-- set: { button, what it is for }
local SETS = {
    engaged = { 'Fighting', 'Worn for the whole fight. The other sets go on over it for a moment.' },
    weaponskill = { 'Weapon skills', 'Goes on for each weapon skill, then comes off.' },
    ability = { 'Abilities', 'Goes on for each ability, then comes off.' },
    cure = { 'Cures', 'Goes on for each cure, then comes off.' },
    nuke = { 'Nukes', 'Goes on for each attack spell, then comes off.' },
    enfeebling = { 'Enfeebling', 'Goes on for each enfeebling spell, then comes off.' },
    enhancing = { 'Enhancing', 'Goes on for each enhancing spell, then comes off.' },
    song = { 'Songs', 'Goes on for each song, then comes off.' },
    dark = { 'Dark magic', 'Goes on for each dark spell, then comes off.' },
    divine = { 'Divine magic', 'Goes on for each divine spell, then comes off.' },
    precast = { 'Start of a spell', 'Goes on while a spell begins, to cast it faster.' },
};
local STAYS = 64; -- where the piece begins in a row
local AGAIN = 30; -- seconds until what is on screen is asked for again: you may have put a piece on yourself

local function setWords(key)
    local known = SETS[key];
    if known then return known[1], known[2]; end
    local name = key:gsub('_', ' '):gsub('^%l', string.upper):gsub(' i+v?$', string.upper):gsub(' vi*$', string.upper);
    return name, 'Goes on only for ' .. name .. ', then comes off.';
end

function gear.new(send)
    local ui = {};
    local trusts, sequence = {}, 0;
    local view = { set = 'engaged' }; -- what is being looked at: set, slot, and the piece pointed at

    local function state(id)
        trusts[id] = trusts[id] or { todo = {}, undo = {}, worn = {}, off = {}, can = {}, fresh = {} };
        return trusts[id];
    end

    local function ask(id, s, request, changes)
        sequence = sequence + 1;
        s.waiting = { nonce = tostring(sequence), expires = os.clock() + 20, request = request, changes = changes, worn = {}, off = {}, list = {} };
        send(string.format('!trustwear %d %d %d %s', id, s.spell, sequence, request));
    end

    local function sendNext(id, s)
        if not s.waiting and #s.todo > 0 then ask(id, s, table.remove(s.todo, 1), true); end
    end

    -- A change can move pieces in the other sets and on the other Trusts, so all of it is asked for again.
    local function stale()
        for _, s in pairs(trusts) do s.fresh = {}; end
    end

    -- What the player chose in a set: slot -> piece, worn or not.
    local function kept(s, set)
        local out = {};
        for slot, e in pairs(s.worn[set] or {}) do if e.from == 'p' or e.from == 'h' then out[slot] = e.item; end end
        for slot, e in pairs(s.off[set] or {}) do out[slot] = e.item; end
        return out;
    end

    -- requests go out in turn; before is what Undo goes back to.
    local function change(id, s, set, requests, before)
        if before then
            s.undo[#s.undo + 1] = { set = set, kept = before };
            if #s.undo > 50 then table.remove(s.undo, 1); end
        end
        s.notice = nil;
        for _, request in ipairs(requests) do s.todo[#s.todo + 1] = request; end
        sendNext(id, s);
    end

    local function show(s, set, slot, entry)
        s.worn[set][slot], s.off[set][slot] = entry, nil;
    end

    local function choose(id, s, set, slot, item)
        if kept(s, set)[slot] == item then return; end
        change(id, s, set, { string.format('pick %s %d %d', set, slot, item) }, kept(s, set));
        show(s, set, slot, { from = 'p', item = item });
    end

    local function giveBack(id, s, set, slot)
        if not kept(s, set)[slot] then return; end
        change(id, s, set, { string.format('auto %s %d', set, slot) }, kept(s, set));
        show(s, set, slot, { from = '?' });
    end

    local function allAutomatic(id, s, set)
        local before = kept(s, set);
        if next(before) == nil then return; end
        change(id, s, set, { 'auto ' .. set }, before);
        for slot in pairs(before) do show(s, set, slot, { from = '?' }); end
    end

    local function undo(id, s)
        local back = table.remove(s.undo);
        if not back or not s.worn[back.set] then return; end
        local now, requests = kept(s, back.set), {};
        for slot = 0, 15 do
            if now[slot] and not back.kept[slot] then
                requests[#requests + 1] = string.format('auto %s %d', back.set, slot);
                show(s, back.set, slot, { from = '?' });
            end
        end
        for slot = 0, 15 do
            local item = back.kept[slot];
            if item and item ~= now[slot] then
                requests[#requests + 1] = string.format('pick %s %d %d', back.set, slot, item);
                show(s, back.set, slot, { from = 'p', item = item });
            end
        end
        view.set = back.set;
        change(id, s, back.set, requests);
    end

    function ui.reset() trusts, view = {}, { set = 'engaged' }; end
    function ui.forget(id) trusts[id] = nil; end

    function ui.refresh(id)
        local s = trusts[id];
        if s and not s.waiting and #s.todo == 0 then s.error, s.notice, s.fresh = nil, nil, {}; end
    end

    -- An answer that never came, or a no. A change: say so and show what the server has. A question: stop, unless there
    -- is something on screen already, which then simply stays.
    local function failed(s, words)
        local w = s.waiting;
        s.waiting = nil;
        if w.changes then
            s.todo, s.undo, s.notice = {}, {}, words;
            stale();
        elseif w.known then s.fresh[w.request] = os.clock() + AGAIN;
        else s.error = words; end
    end

    function ui.tick()
        for id, s in pairs(trusts) do
            if s.waiting and os.clock() >= s.waiting.expires then
                failed(s, s.waiting.changes and 'The server did not answer, so the last change may not be saved.' or 'The server did not answer.');
            end
            sendNext(id, s); -- a click made while a question was lost still goes out
        end
    end

    local function answer(nonce, id, spell)
        local s = trusts[tonumber(id)];
        if s and s.waiting and s.waiting.nonce == nonce and s.spell == tonumber(spell) then return s.waiting, s; end
    end

    local function finish(id, s)
        local w = s.waiting;
        local verb, set, slot = w.request:match('^(%a+) ?([%w_]*) ?(%d*)');
        if verb == 'sets' then
            s.sets = w.list;
        elseif verb == 'can' then
            s.can[set .. slot] = w.list;
        else
            for n = 0, 15 do if not w.worn[n] then return failed(s, 'The server did not answer.'); end end
            for n = 0, 15 do if w.worn[n].from == 'n' then w.worn[n] = nil; end end
            if w.changes then stale(); end
            if #s.todo == 0 then s.worn[set], s.off[set] = w.worn, w.off; end -- with more on the way this is already out of date
        end
        s.waiting = nil;
        s.fresh[w.changes and 'show ' .. set or w.request] = os.clock() + AGAIN;
        sendNext(id, s);
    end

    function ui.read(text)
        if not text:find('[VT W', 1, true) then return false; end
        local tag, nonce, id, spell, rest = text:match('%[VT W ?(%a*)%] (%d+)|(%d+)|(%d+)|?([^\r\n]*)');
        if not tag then return true; end
        local w, s = answer(nonce, id, spell);
        if not w then return true; end
        if tag == '' then
            local first, entries = rest:match('^[%w_]+|(%d+)|(.*)$');
            local slot = tonumber(first);
            for from, item in (entries or ''):gmatch('(%a)(%d*)') do
                w.worn[slot] = { from = from, item = tonumber(item) };
                slot = slot + 1;
            end
        elseif tag == 'x' then
            local slot, item, reason, holder = rest:match('^[%w_]+|(%d+)|(%d+)|(%d+)|(%d+)');
            if slot then w.off[tonumber(slot)] = { item = tonumber(item), reason = tonumber(reason), holder = tonumber(holder) }; end
        elseif tag == 's' then
            for key in rest:gmatch('[%w_]+') do w.list[#w.list + 1] = key; end
        elseif tag == 'c' then
            for item, reason, holder in (rest:match('^[%w_]+|%d+|(.*)$') or ''):gmatch('(%d+):(%d+):(%d+)') do
                w.list[#w.list + 1] = { item = tonumber(item), reason = tonumber(reason), holder = tonumber(holder) };
            end
        elseif tag == 'end' then finish(tonumber(id), s);
        elseif tag == 'error' then
            w.known = false;
            failed(s, rest);
        end
        return true;
    end

    -- What the window needs next, one question at a time.
    local function question(id, s)
        if s.waiting or s.error or #s.todo > 0 then return; end
        local function need(request, known)
            if known and os.clock() < (s.fresh[request] or 0) then return false; end
            ask(id, s, request);
            s.waiting.known = known ~= nil;
            return true;
        end
        if need('sets', s.sets) or need('show engaged', s.worn.engaged) then return; end
        if view.set ~= 'engaged' and need('show ' .. view.set, s.worn[view.set]) then return; end
        if view.slot then need(string.format('can %s %d', view.set, view.slot), s.can[view.set .. view.slot]); end
    end

    -----------------------------------
    -- Drawing
    -----------------------------------
    local function holderName(holder, roster)
        for _, t in pairs(roster) do if t.spell == holder then return t.name; end end
        return 'Another Trust';
    end

    local function why(e, roster, name)
        if e.reason == 1 then return 'You are wearing it'; end
        if e.reason == 2 then return holderName(e.holder, roster) .. ' has it'; end
        if e.reason == 3 then return pieces.place(e.item) and 'It is in another slot' or 'Not in your bags'; end
        if e.reason == 4 then return name .. "'s level is too low"; end
        if e.reason == 5 then return "Can't go with a two-handed weapon"; end
        return "Not for " .. name .. "'s jobs";
    end

    local function wrapped(text)
        imgui.PushTextWrapPos(0);
        imgui.TextUnformatted(text); -- not TextWrapped: descriptions are full of % signs
        imgui.PopTextWrapPos();
    end

    -- One piece: its name, where it is, the game's description and what is on your own copy.
    local function card(heading, item, none)
        vd.Eyebrow(heading);
        if not item then imgui.TextWrapped(none); return; end
        wrapped(pieces.name(item));
        local place = pieces.place(item);
        imgui.TextDisabled(place and 'In your ' .. place or 'Not in your bags');
        local text = pieces.text(item);
        if text then wrapped(text); end
        local copies = pieces.copies(item);
        for _, c in ipairs(copies) do
            if #c.augments > 0 then
                vd.Eyebrow(#copies > 1 and 'Augments, ' .. c.bag or 'Augments');
                wrapped(table.concat(c.augments, '\n'));
            end
        end
    end

    -- The piece in a slot, and whether it only stays on from Fighting.
    local function wearing(s, set, slot)
        local e = s.worn[set][slot];
        if e or set == 'engaged' then return e, not e; end
        e = s.worn.engaged[slot];
        -- One ring can't be in two places: with your only copy used by this set elsewhere, nothing stays on here.
        local copies = e and e.item and #pieces.copies(e.item) or 0;
        for _, other in pairs(copies > 0 and s.worn[set] or {}) do
            if other.item == e.item then copies = copies - 1; end
        end
        if e and e.item and copies < 1 and #pieces.copies(e.item) > 0 then return nil, true; end
        return e, true;
    end

    local TAGS = { p = 'Your pick', k = 'Your pick', h = 'Saved by you', a = 'Automatic', ['?'] = 'Automatic' };
    local function drawSlots(s, set, name, roster, width)
        local boxW = width - STAYS - 92;
        for slot = 0, 15 do
            local e, stays = wearing(s, set, slot);
            local off = s.off[set][slot];
            imgui.AlignTextToFramePadding();
            imgui.TextDisabled(SLOTS[slot]);
            imgui.SameLine(STAYS);
            local words = e and e.item and pieces.name(e.item) or e and e.from == '?' and '...' or 'Empty';
            if cell(words, 'slot' .. slot, boxW, view.slot == slot, stays or words == 'Empty') then view.slot, view.look = slot, nil; end
            if off or e then
                imgui.SameLine(STAYS + boxW + 8);
                imgui.AlignTextToFramePadding();
            end
            if off then
                vd.Status('Waiting', vd.Warn);
                tip(string.format('You picked %s. %s.', pieces.name(off.item), why(off, roster, name)));
            elseif e and stays then imgui.TextDisabled('Fighting'); tip('Nothing goes on here for this, so the Fighting piece stays on.');
            elseif e and (e.from == 'p' or e.from == 'k') then
                vd.Status(TAGS[e.from], vd.Gold);
                if e.from == 'k' then tip('You picked it for every action of this kind.'); end
            elseif e then imgui.TextDisabled(TAGS[e.from] or ''); end
        end
    end

    -- A choice on two lines. Returns whether it was clicked; pointing at it shows it beside what is worn.
    local function choice(title, under, key, picked, usable, item)
        local C = vd.colors.cream;
        imgui.PushStyleColor(ImGuiCol_Text, { C[1], C[2], C[3], usable and 1 or 0.5 });
        local clicked = vd.Selectable(title .. '\n' .. under .. '##' .. key, picked);
        imgui.PopStyleColor(1);
        if item and imgui.IsItemHovered() then view.look = item; end
        return clicked and usable;
    end

    local function drawChoices(id, s, set, name, roster, auto)
        local slot = view.slot;
        local e, stays = wearing(s, set, slot);
        local off, mine = s.off[set][slot], kept(s, set)[slot];
        if off then
            vd.Status(string.format('You picked %s, but it is not on now.', pieces.name(off.item)), vd.Warn);
            imgui.TextWrapped(why(off, roster, name) .. '. It goes on again when it can.');
        end
        local server = 'The server picks the best piece you carry.';
        if auto == false then server = 'Automatic gear is off, so this slot is left alone.';
        elseif e and not stays and e.from == 'a' then server = 'The server picks: ' .. pieces.name(e.item);
        elseif not mine and stays then server = set == 'engaged' and 'Nothing you carry helps here.' or e and 'Nothing better here. The Fighting piece stays on.' or 'Nothing better here.'; end
        if choice('Automatic', server, 'auto', not mine, true) then giveBack(id, s, set, slot); return; end
        local list = s.can[set .. slot];
        if not list then imgui.TextDisabled('Looking in your bags...'); return; end
        if #list == 0 then imgui.TextWrapped('You carry nothing ' .. name .. ' can wear here.'); end
        for _, c in ipairs(list) do
            local place = pieces.place(c.item) or 'Not in your bags';
            local words = place;
            if c.reason ~= 0 then words = why(c, roster, name) .. '. ' .. place;
            elseif c.holder ~= 0 then words = place .. '. ' .. holderName(c.holder, roster) .. ' gives it up'; end
            if choice(pieces.name(c.item), words, 'item' .. c.item, mine == c.item, c.reason == 0, c.item) then
                choose(id, s, set, slot, c.item);
                return;
            end
        end
    end

    local function drawPanel(id, s, set, roster, auto)
        local name = roster[id].name;
        if not view.slot then
            vd.Eyebrow('How it works');
            imgui.TextWrapped('The server dresses ' .. name .. ' from gear you carry and are not wearing. You keep your gear.');
            imgui.TextWrapped('Click a slot to choose a piece yourself. The server fills the other slots around it.');
            imgui.TextWrapped('Your picks are kept for ' .. name .. ', also after you dismiss it.');
            return;
        end
        vd.Eyebrow(string.format("Choose %s's %s piece", name, SLOTS[view.slot]:lower()));
        local width, height = imgui.GetContentRegionAvail();
        local cards = math.floor(height * 0.62); -- room for the longest description the game has, 17 lines
        imgui.BeginChild('choices', { 0, -cards - 6 }, ImGuiChildFlags_None);
        drawChoices(id, s, set, name, roster, auto);
        imgui.EndChild();
        local half = math.floor((width - 8) / 2);
        local now = wearing(s, set, view.slot);
        imgui.BeginChild('now', { half, 0 }, ImGuiChildFlags_Borders);
        card('Wearing now', now and now.item, 'Nothing.');
        imgui.EndChild();
        imgui.SameLine(0, 8);
        imgui.BeginChild('look', { half, 0 }, ImGuiChildFlags_Borders);
        card('Pointing at', view.look, 'Point at a piece to compare it.');
        imgui.EndChild();
    end

    function ui.draw(id, roster, auto)
        local s = state(id);
        s.spell = roster[id].spell;
        local has = false;
        for _, key in ipairs(s.sets or {}) do has = has or key == view.set; end
        if s.sets and not has then view.set = 'engaged'; end
        question(id, s);

        local width = imgui.GetWindowSize() - imgui.GetStyle().WindowPadding.x * 2;
        local names = {};
        for tid, t in pairs(roster) do names[#names + 1] = { tid, t.name }; end
        table.sort(names, function (a, b) return a[1] < b[1]; end);
        local other = pills(names, id, 'trust', width);
        if other and other ~= id then view.look = nil; return other; end
        if s.error then
            imgui.TextWrapped(s.error);
            if vd.Button('Try again##again', nil, true) then ui.refresh(id); end
            return id;
        end
        if not s.sets or not s.worn.engaged then
            imgui.TextDisabled('Asking the server what ' .. roster[id].name .. ' wears...');
            return id;
        end

        vd.Eyebrow('Show what they wear for');
        local sets = {};
        for i, key in ipairs(s.sets) do sets[i] = { key, (setWords(key)) }; end
        local picked = pills(sets, view.set, 'set', width);
        if picked and picked ~= view.set then view.set, view.look = picked, nil; end
        local set = view.set;
        local _, words = setWords(set);
        imgui.TextWrapped(words);
        if s.notice then vd.Status(s.notice, vd.Warn); end
        if not s.worn[set] then imgui.TextDisabled('Asking the server...'); return id; end

        local footer = imgui.GetFrameHeight() + 10;
        local listW = math.max(300, math.floor(width * 0.42));
        imgui.BeginChild('slots', { listW, -footer }, ImGuiChildFlags_None);
        drawSlots(s, set, roster[id].name, roster, listW - 14);
        imgui.EndChild();
        imgui.SameLine(0, 8);
        imgui.BeginChild('panel', { 0, -footer }, ImGuiChildFlags_Borders);
        drawPanel(id, s, set, roster, auto);
        imgui.EndChild();

        if vd.Button('Undo##undo') then undo(id, s); end
        imgui.SameLine();
        if vd.Button('All automatic again##all') then allAutomatic(id, s, set); end
        tip('Gives back every slot you picked for this. Undo brings your picks back.');
        imgui.SameLine();
        imgui.TextDisabled((#s.todo > 0 or s.waiting and s.waiting.changes) and 'Saving...' or 'Saved');
        return id;
    end

    return ui;
end

return gear;
