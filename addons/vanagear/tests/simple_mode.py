r"""Off-game test of the simple window (vg\simple.lua) and the core pieces it reads.

Checks the one-line status in each state and its order (stopped, paused, zone wait, building, own
profile, missing gear, working), the "Wearing now" name, the zone-wait countdown (core.HoldLeft),
that a new player (no prefs.lua) starts on the simple window and an existing one does not, and that
the window's buttons run the right things.

    python addons/vanagear/tests/simple_mode.py
"""
import sys
from pathlib import Path

from lupa import luajit21

ADDON = Path(__file__).resolve().parent.parent

L = luajit21.LuaRuntime(unpack_returned_tuples=True)
result = L.execute(r"""
local addon_path = ...
package.path = addon_path .. '/?.lua;' .. package.path
print = function() end
chat = setmetatable({}, { __index = function() return function(...) return table.concat({...}, ' ') end end })
for _, m in ipairs({ 'vg.bags', 'vg.plan', 'vg.score', 'vg.data' }) do
    package.preload[m] = function() return {} end
end
local clock = 100
os.clock = function() return clock end
local prefsExist = false
loadfile = function() if prefsExist then return function() return { ZoneWait = 10 } end end return nil end
ashita = { fs = { exists = function() return true end } }
queued = {}
AshitaCore = { GetInstallPath = function() return '' end,
    GetChatManager = function() return { QueueCommand = function(_, _, c) queued[#queued + 1] = c end } end,
    GetConfigurationManager = function() return { GetInt32 = function() return 2 end } end }

local out = {}
local function check(label, ok) out[#out + 1] = (ok and 'ok   ' or 'FAIL ') .. label end

-- the real core: new players start simple, existing ones keep the full window
local core = require('vg.core')
core.LoadPrefs()
check('new player starts on the simple window', gVana.Prefs.Simple == true)
gVana.Prefs.Simple = nil
prefsExist = true
core.LoadPrefs()
check('existing player keeps the full window', gVana.Prefs.Simple == nil)

-- the zone-wait countdown changes nothing and counts from the first step in the zone
core.ZoneIn()
check('before moving: 0 (starts once you move)', core.HoldLeft() == 0)
clock = 101; core.Moved()
clock = 104
check('three seconds in: 7 left', math.abs(core.HoldLeft() - 7) < 1e-6)
check('HoldLeft does not end the wait', core.Holding() == true)
clock = 112
check('wait over: nil', core.HoldLeft() == nil)
check('Holding agrees', core.Holding() == false)

-- the status line, with core and mine stubbed to each state
local state = { down = false, dressing = false, left = nil, pure = false }
package.loaded['vg.core'] = { StandingDown = function() return state.down end, HoldLeft = function() return state.left end,
    PureLac = function() return state.pure end }
package.loaded['vg.mine'] = { Dressing = false, Dress = function(on) package.loaded['vg.mine'].Dressing = on end,
    Label = function(n) return n end }
local ran = {}
package.loaded['vg.commands'] = { Vg = function(args) ran[#ran + 1] = table.concat(args, ' ') end }
local simple = require('vg.simple')
local mine = package.loaded['vg.mine']

gVana.Who = { JobName = 'DNC', Level = 99, SubName = 'WAR', SubLevel = 49 }
local idle, tp = {}, {}
gVana.Sets = { Idle = idle, Tp_Default = tp }
gVana.Pieces = { 1, 2, 3 }
gVana.LastMissing = {}

local s, text = simple.Status()
check('working: ' .. text, s == 'ok' and text:find('DNC99/WAR49', 1, true) and text:find('2 sets from 3 pieces', 1, true))

gVana.LastMissing = { 'Ruinator' }
s, text = simple.Status()
check('one missing: ' .. text, s == 'missing' and text:find('1 piece you', 1, true) and text:find('Ruinator', 1, true))
gVana.LastMissing = { 'A', 'B', 'C', 'D', 'E' }
s, text = simple.Status()
check('many missing names three: ' .. text, s == 'missing' and text:find('5 pieces', 1, true) and text:find('A, B, C, ...', 1, true))

state.pure = true
s, text = simple.Status()
check('own profile beats missing gear', s == 'paused' and text:find('own profile', 1, true))

gVana.Who = nil
state.pure = false
s, text = simple.Status()
check('nothing built yet', s == 'wait' and text:find('Building', 1, true))

state.left = 6.2
s, text = simple.Status()
check('zone wait counts down: ' .. text, s == 'wait' and text:find('in 7 seconds', 1, true))
state.left = 0
s, text = simple.Status()
check('zone wait before moving', s == 'wait' and text:find('once you move', 1, true))

mine.Dressing = true
s = simple.Status()
check('pause beats the zone wait', s == 'paused')

state.down = true
local fix
s, text, fix = simple.Status()
check('second luashitacast beats everything, with a fix', s == 'stopped' and fix == 'luashitacast')
simple.Fix(fix)
check('Fix unloads luashitacast', queued[1] == '/addon unload luashitacast')
check('every state has a word and a colour', (function()
    for _, k in ipairs({ 'ok', 'wait', 'missing', 'stopped', 'paused' }) do
        if not (simple.Words[k] and simple.Colors[k]) then return false end
    end
    return true
end)())

-- wearing now: by name, or by the set table the engine was handed
gVana.LastSet = tp
check('wearing a set table by its name', simple.Wearing() == 'Tp_Default')
gVana.LastSet = 'Idle'
check('wearing a set named as a string', simple.Wearing() == 'Idle')
gVana.LastSet = {}
check('a mixed set has no name', simple.Wearing() == nil)

-- the window: buttons run build, pause and Show sets
state.down = false; state.left = nil; mine.Dressing = false
gVana.Who = { JobName = 'DNC', Level = 99, SubName = 'WAR', SubLevel = 49 }
gVana.LastMissing = {}
ImGuiCond_FirstUseEver = 0
local press = {}
local shown = {}
local imgui = { SetNextWindowSize = function() end, TextColored = function(_, t) shown[#shown + 1] = t end,
    SameLine = function() end, TextWrapped = function(t) shown[#shown + 1] = t end,
    TextDisabled = function(t) shown[#shown + 1] = t end, Separator = function() end }
local vd = { Begin = function() return true end, End = function() end,
    Button = function(label) return press[label:match('^[^#]+')] == true end }
check('window stays simple with no press', simple.Render(imgui, vd, { true }) == true)
check('window shows the state word', shown[1] == 'Working')
check('explains automatic gear changes', table.concat(shown, ' '):find('swaps gear as you act', 1, true) ~= nil)
press['Rebuild now'] = true
simple.Render(imgui, vd, { true })
check('Rebuild now runs /vg build', ran[#ran] == 'build')
press = { ['Pause swapping'] = true }
simple.Render(imgui, vd, { true })
check('Pause swapping pauses', mine.Dressing == true)
press = { ['Show sets'] = true }
check('Show sets asks for the full window', simple.Render(imgui, vd, { true }) == false)

-- A previously selected command or tab must not hide the current gear.
package.loaded.imgui, package.loaded.vdstyle = imgui, vd
local window = require('vg.window')
window.Open, window.Mine, window.Command = true, true, '/vg build'
gVana.Prefs.Simple, gVana.LastSet = true, tp
window.Render()
check('opens full mode on current set', ran[#ran] == 'simple off' and window.Selected == 'Tp_Default'
    and not window.Mine and not window.Command)
gVana.Prefs.Simple = false
ImGuiTabItemFlags_SetSelected, ImGuiTabItemFlags_None = 1, 0
local flags = {}
local function noop() end
vd.Eyebrow = noop
imgui.BeginTabBar = function() return true end
imgui.BeginTabItem = function(label, _, flag)
    if label:find('Your sets', 1, true) then flags[#flags+1] = flag end
    return false
end
imgui.EndTabBar, imgui.PushItemWidth, imgui.InputText, imgui.PopItemWidth = noop, noop, noop, noop
window.Render()
window.Render()
check('selects Your sets once, leaving later tab choices alone', flags[1] == 1 and flags[2] == 0)

return table.concat(out, '\n')
""", str(ADDON).replace('\\', '/'))
print(result)
failed = 'FAIL' in result
print('PASS' if not failed else 'FAILED')
sys.exit(1 if failed else 0)
