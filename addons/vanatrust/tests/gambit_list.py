"""VanaTrust 0.5.0: the gambit list window against the server's real !trustlist, line for line.
Usage: gambit_list.py <server repo>   (needs lupa)"""
from pathlib import Path
import re
import sys
from lupa.luajit21 import LuaRuntime

addon = Path(__file__).resolve().parents[1]
server = Path(sys.argv[1]).resolve()
setup = (server / 'tools/vanadreams/tests/test_trust_list.py').read_text(encoding='utf-8')
lua = LuaRuntime(unpack_returned_tuples=True)
g = lua.globals()
g.addon_dir, g.root = str(addon) + '/', str(server) + '/'
lua.execute(re.search(r'SETUP = r"""(.*?)"""', setup, re.S)[1])  # the pretend player and Trust the server tests use
lua.execute(r"""
serverPlayer = player
package.preload['scripts/globals/trust_diagnostics'] = function()
    return { roster = function() return { trust } end, snapshot = function() end } end
package.preload['scripts/globals/trust'] = function() return {} end
local real = require
function require(name) if package.preload[name] or package.loaded[name] then return real(name) end
    if name:find('^scripts/') then package.loaded[name] = dofile(root .. name .. '.lua') or true; return package.loaded[name] end
    return real(name) end
local command = dofile(root .. 'scripts/commands/trustlist.lua')

now, sent, buttons, texts, events, picks = 100, {}, {}, {}, {}, {}
os.clock = function() return now end
addon = {}
package.preload.common = function() return {} end
package.preload.imgui = function()
    local noop = function() end
    local function text(s) assert(type(s) == 'string'); texts[#texts + 1] = s end
    local depth = 0
    return { TextWrapped = text, TextUnformatted = text, TextDisabled = text, SameLine = noop, Separator = noop, SetNextWindowSize = noop,
        PushItemWidth = function() depth = depth + 1 end, PopItemWidth = function() depth = depth - 1; assert(depth >= 0) end,
        BeginCombo = function(label, preview) assert(type(preview) == 'string'); combos[label] = preview; return open == label end,
        EndCombo = function() assert(open); end,
        Selectable = function(label) options[#options + 1] = label; return pick == label:match('^(.-)##') end,
        Checkbox = function(label, on) buttons[label] = true; if press == label then on[1] = not on[1]; return true end return false end }
end
package.preload.vdstyle = function()
    return { Begin = function(title) windows[title] = true; return true end, End = function() end,
        Eyebrow = function(s) texts[#texts + 1] = s end,
        Button = function(label) buttons[label] = true; return press == label end }
end
package.preload.gambitlist = function() return dofile(addon_dir .. 'gambitlist.lua') end
ashita = { events = { register = function(name, _, cb) events[name] = cb end } }
local party = {
    GetMemberIsActive = function(_, i) return i < 2 and 1 or 0 end, GetMemberZone = function() return 100 end,
    GetMemberServerId = function(_, i) return i == 0 and 670 or 16777300 end,
    GetMemberName = function(_, i) return i == 0 and 'Tester' or 'Kupipi' end }
AshitaCore = { GetMemoryManager = function() return { GetParty = function() return party end } end,
    GetChatManager = function() return { QueueCommand = function(_, _, line) sent[#sent + 1] = line end } end }
dofile(addon_dir .. 'vanatrust.lua')

-- The server's side of the chat: answers go back through the addon's own text event.
function deliver()
    while #sent > 0 do
        local line = table.remove(sent, 1)
        said = {}
        local n = line:match('^/say !trustroster 1 (%d+)$')
        if n then
            said = { '[VT 1] ' .. n .. '|670|16777300|898|99|Kupipi|99|healer|follow|auto|ok', '[VT end] ' .. n .. '|670|gambit1' .. (old and '' or '|list1') }
        elseif line:find('!trustlist', 1, true) then
            assert(#line <= 120, line)
            requests[#requests + 1] = line:match('!trustlist %d+ %d+ %d+ (.*)$')
            command.onTrigger(serverPlayer, line:match('!trustlist (.*)$'))
        end
        for _, text in ipairs(said) do
            local e = { message = text, message_modified = text }
            events.text_in(e)
            assert(e.blocked, 'shown in chat: ' .. text)
        end
    end
end
requests = {}
function frame(button, menu, choice)
    press, open, pick, buttons, texts, combos, options, windows = button, menu, choice, {}, {}, {}, {}, {}
    now = now + 0.1
    events.d3d_present()
    deliver()
end
function wait() for _ = 1, 30 do frame() end end
function screen() return table.concat(texts, '\n') end
""")
frame, wait, screen = g.frame, g.wait, g.screen
last = lambda: list(g.requests.values())[-1]

lua.execute("events.command({ command = '/vanatrust show' })")
wait()
assert g.buttons['Kupipi##list16777300'], 'no gambit button'
frame('Kupipi##list16777300')
wait()
assert g.windows['Gambits: Kupipi###vanatrust_gambits']
assert 'Acting as it normally does' in screen() and 'Any ally: HP below 50%' in screen() and 'Its own pick' in screen(), screen()
assert 'Enemy: does not have Slow' in screen()

# Move a rule up: the server saves it and the window shows the server's answer.
frame('^##up2')
wait()
assert last() == 'move 2 1' and 'Your own list' in screen() and '1. Any ally: HP below 50%' in screen(), screen()

# Build a rule with two conditions from the menus.
frame('Start empty##clear')
wait()
assert 'only swings its weapon' in screen()
frame('Add rule##add')
frame(None, 'Who##who', 'Enemy')
frame(None, 'When##when1', 'has high ... for this Trust')
frame(None, '##value1', 'defense')
frame('And...##and')
frame(None, 'And##when2', 'has ... HP or more')
frame('+10##v2_2')
frame(None, 'Do##kind', 'Enfeebling')
frame(None, '##action', 'Slow')
frame('Save rule##save')
wait()
assert last() == 'add 1 1 2 2 2 56 61 2 56 110', last()
assert '1. Enemy: has high defense for this Trust and has 11000 HP or more' in screen(), screen()
assert list(g.ran[1][2].values())[0][1] == 61

# A cure cannot be aimed at an enemy: the menu does not offer it, and changing Who drops it.
frame('Edit##edit1')
frame(None, 'Do##kind')
assert not [o for o in g.options.values() if o.startswith('Healing')]
frame('Cancel##cancel')

# Every condition can be drawn, saved and read back.
frame('Add rule##add')
frame(None, 'When##when1')
labels = [o.split('##')[0] for o in g.options.values()]
frame('Cancel##cancel')
assert len(labels) >= 40
for label in labels:
    frame('Add rule##add')
    frame(None, 'When##when1', label)
    frame(None, 'Do##kind', 'Healing')
    frame(None, '##action', 'Cure')
    frame('Save rule##save')
    wait()
    assert 'error' not in screen().lower() and "can't be saved" not in screen(), (label, last(), screen())
assert 'special condition' not in screen() and '%s' not in screen()

# The emergency rule hidden below a wider one is pointed out.
frame('Start empty##clear'); wait()
for value in ('+5##v1_2', None):
    frame('Add rule##add')
    if value:
        frame(None, 'When##when1', 'HP below ...%')
        for _ in range(8): frame('-5##v1_1')
    frame(None, 'Do##kind', 'Healing'); frame(None, '##action', 'Cure'); frame('Save rule##save'); wait()
assert 'Rule 2 will hardly ever run' in screen(), screen()

frame('Gambits on##power'); wait()
assert last() == 'power 0'
frame('Back to normal##normal'); wait()
assert 'Acting as it normally does' in screen()

# No answer: it says so rather than waiting forever.
lua.execute("deliver = function() sent = {} end")
frame('Start empty##clear')
g.now = g.now + 25
frame()
assert 'did not answer' in screen()
print('VanaTrust 0.5.0: list, menus, two conditions, every condition, warnings, sets and lost answers all work with the real server scripts.')
