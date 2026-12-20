local ctx = require('vg.context');
local core = require('vg.core');
local commands = require('vg.commands');
local mine = require('vg.mine');
--[[
    vanagear: the simple window. One line that says whether vanagear is putting your gear on right
    now, and if not why, plus four buttons. Everything else is behind "Show sets", which opens
    the full /vg window. It only reads state the full window and /vg status already use; it builds
    and swaps nothing itself (Ferrin, 19 Dec 2026: "a new mode system. for the dumb people. can just be
    an overlay that does basic stuff").
]]--

local locale = require('vg.i18n');

local simple = {};

-- The colour of the light for each state, as RGBA.
simple.Colors = {
    ok = { 0.35, 0.85, 0.45, 1.0 },
    wait = { 0.95, 0.80, 0.25, 1.0 },
    missing = { 1.00, 0.60, 0.20, 1.0 },
    stopped = { 0.95, 0.35, 0.30, 1.0 },
    paused = { 0.65, 0.65, 0.65, 1.0 },
};

-- The word in front of the sentence, in that colour.
simple.Words = { ok = 'Working', wait = 'Waiting', missing = 'Missing gear', stopped = 'Stopped', paused = 'Paused' };

local function plural(n, one, many) return (n == 1) and one or many; end

-- What the light shows: the state name, the sentence under it, and whether Fix has something to do.
-- Checked in the order a player would want to hear it: something stopping vanagear first, then a
-- pause they chose, then waiting, then their own profile, then missing gear, then all is well.
simple.Status = function()
    if (core.StandingDown()) then
        return 'stopped', locale.Text('The luashitacast addon is loaded as well, so vanagear stopped. Press Fix to unload it.'), 'luashitacast';
    end
    if (mine.Dressing) then
        return 'paused', locale.Text('You paused swapping. Press Resume swapping to start again.');
    end
    local left = core.HoldLeft();
    if (left ~= nil) then
        if (left <= 0) then
            return 'wait', locale.Text('Just zoned in. Gear starts once you move.');
        end
        return 'wait', locale.Format('Just zoned in. Gear starts in %d seconds.', math.ceil(left));
    end
    local who = ctx.vana.Who;
    if (who == nil) then
        return 'wait', locale.Text('Building your sets from what you carry...');
    end
    if (core.PureLac()) then
        return 'paused', locale.Text('Your own profile is in charge. vanagear\'s sets are off under it.');
    end
    local count = 0;
    for _ in pairs(ctx.vana.Sets) do count = count + 1; end
    local missing = ctx.vana.LastMissing or {};
    if (#missing > 0) then
        local names = {};
        for i = 1, math.min(#missing, 3) do names[i] = missing[i]; end
        local list = table.concat(names, ', ') .. ((#missing > 3) and ', ...' or '');
        return 'missing', locale.Format('Last swap wanted %d %s you don\'t carry: %s', #missing,
            locale.Text(plural(#missing, 'piece', 'pieces')), list);
    end
    return 'ok', locale.Format('Swapping your gear for %s%d/%s%d: %d sets from %d pieces you carry.',
        who.JobName, who.Level, who.SubName, who.SubLevel or 0, count, #(ctx.vana.Pieces or {}));
end

-- The name of the set vanagear put on last, when it is one of the named sets (a set made by mixing
-- two has no name of its own).
simple.Wearing = function()
    local last = ctx.vana.LastSet;
    if (type(last) == 'string') then return last; end
    if (type(last) ~= 'table') then return nil; end
    for name, set in pairs(ctx.vana.Sets or {}) do
        if (set == last) then return name; end
    end
    return nil;
end

-- Fix: the one thing a player can't easily see how to do from here.
simple.Fix = function(what)
    if (what == 'luashitacast') then
        AshitaCore:GetChatManager():QueueCommand(1, '/addon unload luashitacast');
    end
end

-- Draws the simple window. Returns false when the player asked for the full window instead.
simple.Render = function(imgui, vd, isOpen)
    local run = commands.Vg;
    imgui.SetNextWindowSize({ 440, 205 }, ImGuiCond_FirstUseEver);
    local full = false;
    if (vd.Begin('vanagear##vg_simple', isOpen)) then
        local state, text, fix = simple.Status();
        imgui.TextColored(simple.Colors[state], simple.Words[state]);
        imgui.SameLine();
        imgui.TextWrapped(text);
        local wearing = simple.Wearing();
        if (wearing ~= nil) and (state == 'ok' or state == 'missing') then
            imgui.TextDisabled(locale.Format('Wearing now: %s', mine.Label(wearing)));
        end
        imgui.Separator();
        if (vd.Button('Rebuild now', nil, true)) then run({ 'build' }); end
        imgui.SameLine();
        if (vd.Button(mine.Dressing and 'Resume swapping' or 'Pause swapping')) then mine.Dress(not mine.Dressing); end
        if (fix ~= nil) then
            imgui.SameLine();
            if (vd.Button('Fix')) then simple.Fix(fix); end
        end
        if (vd.Button('Show sets')) then full = true; end
        imgui.TextWrapped(locale.Text('VanaGear builds sets from your bags and wardrobes and swaps gear as you act. Show sets opens the full window.'));
    end
    vd.End();
    return not full;
end

return simple;
