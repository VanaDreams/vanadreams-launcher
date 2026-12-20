--[[
    vanagear: gear sets built from your own bags, for your job and level.

    Built on LuAshitacast by ThornyFFXI (https://github.com/ThornyFFXI/LuAshitacast, MIT licence,
    Copyright (c) 2021 ThornyFFXI; see LICENSE-LuAshitacast). LuAshitacast 2.14's files are
    carried in lac/ and still do the swapping; vanagear's own code is in vg\, the server's gear
    tables in data\ and the job weights in jobs\.
]]--

addon.name      = 'vanagear';
addon.author    = 'Vanadreams, on LuAshitacast by Thorny';
addon.version   = '0.3.1';
addon.desc      = 'Gear sets built from your own bags for your job and level, written into a profile for each job.';
addon.link      = 'https://github.com/VanaDreams/vanadreams-launcher/tree/main/addons/vanagear';

require('common');
chat = require('chat');
local locale = require('vg.i18n');
local chat = locale.Chat(chat);
local localeFont = require('vg.locale_font');
local jit = require('jit');
jit.off();
if (ashita.addons_version >= 4.3) then
    addon.instance:enable_feature(addon_feature.use_packet_chunks);
end

gConfigGUI           = require('lac.config');
gData                = require('lac.data');
gFunc                = require('lac.func');
gEquip               = require('lac.equip');
gFileTools           = require('lac.filetools');
gIntegration         = require('lac.integration');
gState               = require('lac.state');
gCommandHandlers     = require('lac.commandhandlers');
gPacketHandlers      = require('lac.packethandlers');
gSetDisplay          = require('lac.setdisplay');
-- Existing Lua profiles may still import the original LuAshitacast module names.
-- Reuse the loaded tables even if an older install left root-level files behind.
for _, name in ipairs({ 'commandhandlers', 'config', 'constants', 'data', 'encoding', 'equip',
                        'filetools', 'func', 'integration', 'packethandlers', 'setdisplay', 'state' }) do
    package.loaded[name] = package.loaded['lac.' .. name];
end
gPreservedGlobalKeys = T{};

-- vanagear's own parts; made before the load event so LuAshitacast keeps them across profiles
local ctx = require('vg.context');
ctx.Attach({
    data = gData, func = gFunc, equip = gEquip, files = gFileTools,
    state = gState, handlers = gCommandHandlers,
});
gVanaCore            = require('vg.core');
gVanaStock           = require('vg.stock');
ctx.stock = gVanaStock;
gVanaInclude         = require('vg.include');   -- the job templates' shared checks (local vg = gVanaInclude)
gVanaUse             = require('vg.use');
ctx.mine             = require('vg.mine');
gVanaMine            = ctx.mine;
gVanaCommands        = require('vg.commands');
ctx.window           = require('vg.window');
gVanaWindow          = ctx.window;

-- Ashita unloads an addon when one of its event callbacks throws. vanagear catches its own
-- errors instead: each part runs guarded, the error is printed once (with where it came from)
-- and vanagear keeps running. A repeat of the same error stays quiet so chat isn't flooded.
local reported = {};
local function guard(part, fn, ...)
    local ok, err = xpcall(fn, debug.traceback, ...);
    if (ok) then
        return true;
    end
    err = tostring(err);
    local first = err:match('^[^\n]*') or err;
    if (reported[first] == nil) then
        reported[first] = true;
        print(chat.header('vanagear') .. chat.error(part .. ': ' .. first));
        -- where it was called from, on one short line: the first frames past the error itself
        local frames = {};
        for line in err:gmatch('\n%s*([^\n]+)') do
            if (#frames < 3) and (line:find('^%[C%]') == nil) and (line ~= 'stack traceback:') and (line:find("'guard'") == nil) then
                frames[#frames + 1] = line;
            end
        end
        if (#frames > 1) then
            print(chat.header('vanagear') .. chat.message('from ' .. table.concat(frames, ' < ', 2)));
        end
    end
    return false;
end
gVanaGuard = guard;

ashita.events.register('load', 'vanagear_load_cb', function ()
    --Create a list of all globals the ashita environment has created.
    --This will be used to clear all leftover globals when loading a new profile.
    for key,_ in pairs(_G) do
        gPreservedGlobalKeys[key] = true;
    end
    guard('load prefs', ctx.core.LoadPrefs);
    guard('language font', localeFont.Load);
    guard('load', ctx.state.Init);
end);

ashita.events.register('unload', 'vanagear_unload_cb', function ()
    guard('unload', ctx.state.UnloadProfile);
end);

-- each part on its own, so one failing window doesn't stop the swaps or the other windows
ashita.events.register('d3d_present', 'vanagear_render', function()
    guard('tick', ctx.core.Tick);
    guard('bag watch', ctx.mine.Tick);
    local pushed = localeFont.Push();
    guard('config window', gConfigGUI.Render, gConfigGUI);
    guard('set display', gSetDisplay.Render, gSetDisplay);
    guard('vanagear window', ctx.window.Render);
    localeFont.Pop(pushed);
end);

ashita.events.register('packet_in', 'vanagear_packet_in_cb', function (e)
    guard('incoming packet', gPacketHandlers.HandleIncomingPacket, e);
end);

ashita.events.register('packet_out', 'vanagear_packet_out_cb', function (e)
    guard('outgoing packet', gPacketHandlers.HandleOutgoingPacket, e);
end);

ashita.events.register('command', 'vanagear_command_cb', function (e)
    guard('command', function ()
        -- vanagear answers /vg (and /gs) only; the engine's commands are /vg commands (vg\commands.lua)
        ctx.commands.Handle(e);
    end);
end);
