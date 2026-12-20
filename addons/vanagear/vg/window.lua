local ctx = require('vg.context');
--[[
    vanagear: the /vg window. The sets built for the job you are on, the piece in each slot and
    what it scored, and the commands that mean something for this job. Every slot can be changed
    here: the piece you pick is yours (vg\mine.lua) and replaces the built one in that set, and
    New set makes a set of your own.
]]--

local ui = require('vg.window_ui');
local imgui, vd = ui.imgui, ui.vd;
local mine = require('vg.mine');
local simple = require('vg.simple');
local commands = require('vg.commands');

local editor = require('vg.window_commands');
local sets = require('vg.window_sets');
local renderSettings = require('vg.window_settings');
local renderCommand = editor.detail;

local window = { Open = false, Selected = nil };
ctx.vana.Window = window;

local isOpen = { false };
window.RenderSettings = renderSettings;   -- for tests\commands_settings.py
window.RenderCommand = renderCommand;

window.Render = function()
    if (not window.Open) then
        return;
    end
    isOpen[1] = true;
    if (ctx.vana.Prefs.Simple) then
        -- the simple window (vg\simple.lua); its Show sets button switches to this one for good
        if (not simple.Render(imgui, vd, isOpen)) then
            window.ShowSets = true;
            window.Mine = false;
            window.Command = nil;
            window.Selected = simple.Wearing();
            commands.Vg({ 'simple', 'off' });
        end
        if (not isOpen[1]) then window.Open = false; end
        return;
    end
    imgui.SetNextWindowSize({ 720, 480 }, ImGuiCond_FirstUseEver);
    if (vd.Begin('vanagear', isOpen)) then
        local who = ctx.vana.Who;
        if (who == nil) then
            imgui.TextWrapped('Waiting to build: sets are made once you have been in the zone for a few seconds.');
        else
            vd.Eyebrow(string.format('%s%d/%s%d', who.JobName, who.Level, who.SubName, who.SubLevel));
            imgui.SameLine();
            imgui.TextDisabled(string.format('  built from your inventory and wardrobes at %s', os.date('%H:%M', ctx.vana.BuiltAt or os.time())));
            if (ctx.profile ~= nil) and (ctx.profile.FilePath ~= nil) then
                -- the profile file the sets are written into and worn from (vg\profile.lua)
                imgui.TextWrapped(string.format('Profile: %s  (your sets are written into it)',
                    string.match(ctx.profile.FilePath, 'profiles\\.*$') or ctx.profile.FilePath));
            end
            imgui.Separator();

            -- tabs: your sets, your commands, settings and help
            local tabs = imgui.BeginTabBar('##vg_tabs', ImGuiTabBarFlags_None);
            local setFlags = window.ShowSets and ImGuiTabItemFlags_SetSelected or ImGuiTabItemFlags_None;
            window.ShowSets = false;
            if (not tabs) or (imgui.BeginTabItem('Your sets##vg_tab_you', nil, setFlags)) then
                if (vd.Button('Open the folder')) then mine.OpenFolder(); end
                imgui.SameLine();
                sets.hint();
                local names, spells = sets.names();
                if (window.Selected == nil) or (ctx.vana.Sets[window.Selected] == nil) then
                    window.Selected = ctx.vana.Sets.Idle and 'Idle' or names[1] or spells[1];
                end

                imgui.BeginChild('sets', { 180, -60 }, ImGuiChildFlags_Borders);
                for _, name in ipairs(names) do
                    if (vd.Selectable(mine.Label(name) .. '##vg_set_' .. name, window.Selected == name)) then
                        window.Selected = name;
                        window.Command = nil;
                    end
                end
                if (#spells > 0) then
                    imgui.Separator();
                    imgui.TextDisabled('Your spells');
                    for _, name in ipairs(spells) do
                        if (vd.Selectable(ctx.vana.Explain[name].spell .. '##vg_set_' .. name, window.Selected == name)) then
                            window.Selected = name;
                            window.Command = nil;
                        end
                    end
                end
                -- every /vg command, the ones for this job and gear and yours (a new one shows here at once):
                -- they cannot be used if they are not known (Lee, 24 Oct 2026)
                local cmdLines = commands.Lines();
                imgui.Separator();
                imgui.TextDisabled('Commands');
                for i, l in ipairs(cmdLines) do
                    if (vd.Selectable(l[1] .. '##vg_cmd_' .. i, window.Command == l[1])) then
                        window.Command = l[1];
                    end
                end
                imgui.EndChild();
                imgui.SameLine();

                imgui.BeginChild('slots', { 0, -60 }, ImGuiChildFlags_Borders);
                local chosen = nil;
                for _, l in ipairs(cmdLines) do if (l[1] == window.Command) then chosen = l; end end
                if (chosen ~= nil) then renderCommand(chosen); else window.Command = nil; sets.slots(window.Selected); end
                imgui.EndChild();
                if (tabs) then imgui.EndTabItem(); end
            end
            -- /vg mine opens straight on this tab
            local mineFlags = window.Mine and ImGuiTabItemFlags_SetSelected or ImGuiTabItemFlags_None;
            window.Mine = false;
            if (tabs) and (imgui.BeginTabItem('Your commands##vg_tab_mine', nil, mineFlags)) then
                imgui.BeginChild('mine', { 0, -60 }, ImGuiChildFlags_Borders);
                editor.render();
                imgui.EndChild();
                imgui.EndTabItem();
            end
            if (tabs) and (imgui.BeginTabItem('Settings##vg_tab_settings')) then
                imgui.BeginChild('settings', { 0, -60 }, ImGuiChildFlags_Borders);
                renderSettings();
                imgui.EndChild();
                imgui.EndTabItem();
            end
            if (tabs) and (imgui.BeginTabItem('How to##vg_tab_howto')) then
                imgui.BeginChild('howto', { 0, -60 }, ImGuiChildFlags_Borders);
                editor.help();
                imgui.EndChild();
                imgui.EndTabItem();
            end
            if (tabs) then
                imgui.EndTabBar();
            end
        end
        sets.footer(window);
    end
    vd.End();
    if (not isOpen[1]) then
        window.Open = false;
    end
end

return window;
