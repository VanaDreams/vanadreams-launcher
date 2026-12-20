local ctx = require('vg.context');
local ui = require('vg.window_ui');
local imgui, vd = ui.imgui, ui.vd;
local core = require('vg.core');
local commands = require('vg.commands');

local locale = ui.locale;
-- The "Settings" tab (Lee, 24 Oct 2026: "some of the commands can get a setting in the vg tab ... as a
-- check box rather than a / command"). Each control runs the /vg command a macro would, so the two can
-- never disagree, and the commands stay for macros in a fight. Under them, the job template's own
-- toggles (its profile.State): a true/false as a checkbox, a choice (profile.StateChoices) as buttons.
local waitBuffer = { 10 };
local function choice(label, id, current, options)
    imgui.Text(label);
    imgui.SameLine(190);
    for i, o in ipairs(options) do
        -- At 720px the full Japanese idle description and DT labels run off the right edge.
        local nextRow = locale.Current() == 'ja' and
            ((id == 'idle' and o[1] == 'plain') or (id == 'dt' and i == 3));
        if (i > 1) and not nextRow then imgui.SameLine(); end
        if (imgui.RadioButton(o[2] .. '##vg_set_' .. id .. i, current == o[1])) and (current ~= o[1]) then
            return o[1];
        end
    end
    return nil;
end
local function tick(label, id, on)
    local box = { on and true or false };
    if (imgui.Checkbox(label .. '##vg_set_' .. id, box)) then return box[1]; end
    return nil;
end

local function renderSettings()
    local run = commands.Vg;
    local t, p = ctx.vana.Toggles, ctx.vana.Prefs;
    local s = ctx.vana.Sets;
    local v;

    v = choice('Language', 'language', locale.Preference(), locale.Choices());
    if v ~= nil then run({ 'language', v }); end
    imgui.TextDisabled(locale.Format('Automatic detection: %s', locale.Detected()));
    imgui.TextWrapped('Display language changes labels and help, not your saved sets or commands.');
    imgui.Separator();

    vd.Eyebrow('Gear modes (the same as the /vg commands, which stay for your macros)');
    local dt = (t.DT == 'pdt') and 'pdt' or ((t.DT == 'mdt') and 'mdt' or (t.DT and 'all' or 'off'));
    v = choice('Damage taken', 'dt', dt, { { 'off', 'Off' }, { 'all', 'All (Dt)' }, { 'pdt', 'Physical (Dt_Physical)' }, { 'mdt', 'Magic (Dt_Magic)' } });
    if (v ~= nil) then run({ 'dt', v }); end
    if (s.Tp_Default ~= nil) then
        v = choice('Fighting set', 'tp', t.Tp, { { 'Default', 'Default' }, { 'Hybrid', 'Hybrid' }, { 'Acc', 'Accuracy' }, { 'Proc', 'Proc' } });
        if (v ~= nil) then run({ 'tp', string.lower(v) }); end
    end
    local idle = { { 'auto', 'Auto' }, { 'regen', 'Regen' } };
    if (s.Idle_Refresh ~= nil) then idle[#idle + 1] = { 'refresh', 'Refresh' }; end
    idle[#idle + 1] = { 'speed', 'Speed' };
    idle[#idle + 1] = { 'plain', 'Plain (no regen or refresh swaps)' };
    v = choice('Standing', 'idle', t.Idle or 'auto', idle);
    if (v ~= nil) then run({ 'idle', v }); end
    if (s.Nuke ~= nil) or (s.Enfeebling ~= nil) then
        v = choice('Nukes and enfeebles', 'nuke', t.Nuke or 'power', { { 'power', 'Damage' }, { 'acc', 'Accuracy' } });
        if (v ~= nil) then run({ 'nuke', v }); end
    end
    if (s.PetTP ~= nil) then
        v = choice('Your pet', 'pet', t.Pet or 'tp', { { 'tp', 'Fighting' }, { 'dt', 'Damage taken' }, { 'acc', 'Accuracy' } });
        if (v ~= nil) then run({ 'pet', v }); end
    end
    if (s.Burst ~= nil) then v = tick('Magic burst gear on nukes', 'burst', t.Burst); if (v ~= nil) then run({ 'burst', v and 'on' or 'off' }); end end
    v = tick('Movement gear over everything (kite)', 'kite', t.Kite); if (v ~= nil) then run({ 'kite', v and 'on' or 'off' }); end
    if (s.TH ~= nil) then v = tick('Treasure Hunter gear over everything', 'th', t.TH); if (v ~= nil) then run({ 'th', v and 'on' or 'off' }); end end
    if (s.Interim ~= nil) then v = tick('Staged casting (safety gear while casting, spell gear just before it lands)', 'stage', t.Stage); if (v ~= nil) then run({ 'stage', v and 'on' or 'off' }); end end

    imgui.Separator();
    vd.Eyebrow('How vanagear works for you');
    v = tick('Simple window: only whether gear is swapping, and four buttons', 'simple', p.Simple); if (v ~= nil) then run({ 'simple', v and 'on' or 'off' }); end
    v = tick('Allow Main/Sub swaps from my profile (costs TP)', 'weapons', p.Weapons); if (v ~= nil) then run({ 'weapons', v and 'on' or 'off' }); end
    v = tick('Fill the slots your sets leave empty from the built sets', 'underlay', core.Underlay()); if (v ~= nil) then run({ 'underlay', v and 'on' or 'off' }); end
    v = tick('Motenten\'s F9-F12 keys, as GearSwap players have them', 'keys', p.MoteKeys); if (v ~= nil) then run({ 'keys', v and 'mote' or 'off' }); end
    imgui.Text('Wait after zoning in (seconds)');
    imgui.SameLine(190);
    waitBuffer[1] = p.ZoneWait or 10;
    imgui.PushItemWidth(90);
    if (imgui.InputInt('##vg_set_wait', waitBuffer)) and (waitBuffer[1] >= 0) then run({ 'wait', tostring(waitBuffer[1]) }); end
    imgui.PopItemWidth();

    imgui.Separator();
    vd.Eyebrow('Locked slots: kept as you have them, nothing equips them (saved for this job)');
    local locked = p.Locked[(ctx.vana.Who and ctx.vana.Who.JobName) or ''] or {};
    for i, slotName in ipairs(ctx.data.Constants.EquipSlotNames) do
        if ((i - 1) % 4 ~= 0) then imgui.SameLine(((i - 1) % 4) * 150 + 8); end
        v = tick(slotName, 'lock' .. i, locked[i]);
        if (v ~= nil) then run({ v and 'lock' or 'unlock', slotName }); end
    end

    if (ctx.profile ~= nil) and (type(ctx.profile.State) == 'table') and (next(ctx.profile.State) ~= nil) then
        imgui.Separator();
        vd.Eyebrow('Your ' .. tostring(ctx.profile.VgJob or '') .. ' profile\'s own settings');
        local keys = {};
        for k in pairs(ctx.profile.State) do keys[#keys + 1] = k; end
        table.sort(keys);
        local choices = (type(ctx.profile.StateChoices) == 'table') and ctx.profile.StateChoices or {};
        for _, k in ipairs(keys) do
            local cur = ctx.profile.State[k];
            if (type(cur) == 'boolean') then
                v = tick(k, 'state_' .. k, cur);
                if (v ~= nil) then ctx.profile.State[k] = v; end
            elseif (choices[k] ~= nil) then
                local opts = {};
                for _, c in ipairs(choices[k]) do opts[#opts + 1] = { c, c }; end
                v = choice(k, 'state_' .. k, cur, opts);
                if (v ~= nil) then ctx.profile.State[k] = v; end
            end
        end
    end
end

return renderSettings;
