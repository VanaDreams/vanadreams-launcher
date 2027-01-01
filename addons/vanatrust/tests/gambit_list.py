"""VanaTrust 0.6.0: the gambit window against the server's real !trustlist, line for line.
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
styles, pushed, tips, choices = {}, {}, {}, {}
os.clock = function() return now end
addon = {}
package.preload.common = function() return {} end
package.preload.imgui = function()
    local noop = function() end
    local function text(s) assert(type(s) == 'string'); texts[#texts + 1] = s end
    local depth = 0
    for _, name in ipairs({ 'PushStyleColor', 'PopStyleColor', 'PushStyleVar', 'PopStyleVar', 'BeginChild', 'EndChild', 'SetCursorPosX', 'AlignTextToFramePadding' }) do
        styles[name] = function(n) pushed[name] = (pushed[name] or 0) + (name:find('^Pop') and n or 1) end
    end
    local more = {
        CalcTextSize = function(s) return #s * 7, 16 end, GetWindowSize = function() return wide or 780, 500 end, GetFrameHeight = function() return 22 end,
        GetStyle = function() return { WindowPadding = { x = 8 } } end, IsItemHovered = function() return true end,
        SetTooltip = function(s) assert(type(s) == 'string'); tips[#tips + 1] = s end,
        Button = function(label) buttons[label] = true; return press == label end,
        InputInt = function(_, v) if typed then v[1] = typed end return false end,
            TextWrapped = text, TextUnformatted = text, TextDisabled = text, SameLine = noop, Separator = noop, SetNextWindowSize = noop,
        PushItemWidth = function() depth = depth + 1 end, PopItemWidth = function() depth = depth - 1; assert(depth >= 0) end,
        BeginCombo = function(label, preview) assert(type(preview) == 'string'); combos[label] = preview; return open == label end,
        EndCombo = function() assert(open); end,
        Selectable = function(label) if open then options[#options + 1] = label end return open ~= nil and pick == label end,
        Checkbox = function(label, on) buttons[label] = true; if press == label then on[1] = not on[1]; return true end return false end }
    for k, v in pairs(more) do styles[k] = v end
    return styles
end
package.preload.vdstyle = function()
    return { colors = setmetatable({}, { __index = function() return { 0, 0, 0, 1 } end }), Warn = {},
        Status = function(s) texts[#texts + 1] = s end,
        Selectable = function(label) choices[#choices + 1] = label:match('^(.-)##') or label; return choose == label:match('^(.-)##') end,
        Begin = function(title) windows[title] = true; return true end, End = function() end,
        Eyebrow = function(s) texts[#texts + 1] = s end,
        Button = function(label) buttons[label] = true; return press == label end }
end
package.preload.gambitlist = function() return dofile(addon_dir .. 'gambitlist.lua') end
package.preload.mainwindow = function() return dofile(addon_dir .. 'mainwindow.lua') end
for _, n in ipairs({ 'gearwindow', 'controls', 'pieces', 'augments' }) do package.preload[n] = function() return dofile(addon_dir .. n .. '.lua') end end
ashita = { events = { register = function(name, _, cb) events[name] = cb end } }
local party = {
    GetMemberIsActive = function(_, i) return i < 2 and 1 or 0 end, GetMemberZone = function() return 100 end,
    GetMemberServerId = function(_, i) return i == 0 and 670 or 16777300 end,
    GetMemberName = function(_, i) return i == 0 and 'Tester' or 'Kupipi' end }
AshitaCore = { GetMemoryManager = function() return { GetParty = function() return party end } end,
    GetChatManager = function() return { QueueCommand = function(_, _, line) sent[#sent + 1] = line end } end }
dofile(addon_dir .. 'tests/wire.lua')(function(line) sent[#sent + 1] = line end)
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
            -- as the Timestamp addon leaves it: the colour code before the time ends in a Q
            local e = { message = text, message_modified = stamped and '\30\81[12:34:56]\30\01 ' .. text or text }
            events.text_in(e)
            assert(e.blocked, 'shown in chat: ' .. text)
        end
    end
end
requests = {}
function frame(button, menu, choice, chosen)
    press, open, pick, buttons, texts, combos, options, windows = button, menu, choice, {}, {}, {}, {}, {}
    choose, choices, tips = chosen, {}, {}
    now = now + 0.1
    events.d3d_present()
    assert(pushed.PushStyleVar == pushed.PopStyleVar and pushed.PushStyleColor == pushed.PopStyleColor and pushed.BeginChild == pushed.EndChild)
    press, choose, pick, open, typed = nil, nil, nil, nil, nil
    if not hold then deliver() end
end
function wait() for _ = 1, 30 do frame() end end
function screen() return table.concat(texts, '\n') end
""")
frame, wait, screen = g.frame, g.wait, g.screen
last = lambda: list(g.requests.values())[-1]
saved = lambda: [(r['who'], [tuple(c.values()) for c in r['when'].values()]) if r['when'] else r['builtin'] for r in lua.eval("(package.loaded['scripts/globals/trust_list'].rows(serverPlayer, trust, 1))").values()]


def choose(words):
    frame(None, None, None, words)


def cells(kind):
    # what each row of the list says, by row
    out = {}
    for label in g.buttons:
        m = re.match(r'(.*)##' + kind + r'(\d+)$', label)
        if m:
            out[int(m[2])] = m[1]
    return [out[i] for i in sorted(out)]


lua.execute("events.command({ command = '/vanatrust show' })")
wait()
assert g.buttons['Gambits##list16777300'], 'no gambit button'
frame('Gambits##list16777300')
wait()
assert g.windows['Gambits###vanatrust_gambits2']
assert cells('target')[:3] == ['Self: TP >= 1000', 'Ally: HP < 50%', 'Foe: No Slow'], cells('target')
assert cells('action')[:3] == ['Its own pick', 'Best cure', 'Slow'] and cells('target')[-1] == 'Add a target'
assert g.combos['##plan'] == 'Start from: normal behavior' and g.combos['##set'] == 'Set: Normal'

# Looking changes nothing. The first edit shows before the server has answered, and Undo brings back the normal list.
frame('Ally: HP < 50%##target2')
frame()
assert 'Ally: HP < 33%' in list(g.choices.values()) and not dict(g.vars)
before = saved()
g.hold = True
frame('Move up##up')
frame()
assert cells('target')[0] == 'Ally: HP < 50%' and 'Saving...' in screen() and not dict(g.vars)
g.hold = False
wait()
assert last() == 'move 2 1' and g.combos['##plan'] == 'Start from: your own list' and 'Saved' in screen()
frame('Undo##undo')
wait()
assert last() == 'normal' and saved() == before and g.combos['##plan'] == 'Start from: normal behavior' and not dict(g.vars)

# Change a target with one click, then the action.
frame('Ally: HP < 50%##target2')
choose('Ally: HP < 33%')
wait()
assert last() == 'put 2 1 1 2 0 1 1 33' and cells('target')[1] == 'Ally: HP < 33%', last()
frame('Best cure##action2')
choose('Cure')
wait()
assert last() == 'put 2 1 1 2 2 1 1 33' and cells('action')[1] == 'Cure'

# Quick clicks are all sent, in order, and every one can be undone.
mine = saved()
frame('Foe: No Slow##target3')
frame('Move up##up')
frame('Move up##up')
frame('On##on2')
frame('Remove##remove')
wait(); wait(); wait()
assert list(g.requests.values())[-4:] == ['move 3 2', 'move 2 1', 'on 2 0', 'del 1'], list(g.requests.values())
for _ in range(4):
    frame('Undo##undo')
wait(); wait(); wait()
assert saved() == mine and cells('target')[2] == 'Foe: No Slow', saved()

# The Trust's own rules can be moved and switched, never removed.
own = [i for i, row in enumerate(saved(), 1) if isinstance(row, int)]
assert own
frame(cells('target')[own[0] - 1] + f'##target{own[0]}')
count = len(g.requests)
frame('Remove##remove')
assert "can't be removed" in '\n'.join(g.tips.values())
wait()
assert len(g.requests) == count and 'special rules Kupipi comes with' in screen()

# Replacing a list the player made asks first.
frame(None, '##plan', 'Empty list')
frame()
assert "can't be brought back" in screen()
frame('Keep my list##no')
wait()
assert saved() == mine
frame(None, '##plan', 'Empty list')
frame('Replace##yes')
wait()
assert last() == 'clear' and 'only swings its weapon' in screen() and saved() == []

# A new rule: target, then action, then a second condition and an exact number.
frame('Add a target##target1')
frame('Foe##group2')
frame(None, '##show', 'Strengths and weaknesses')
frame()
choose('Foe: High defense')
frame()
assert 'Choose an action for rule 1' in screen() and 'Not saved yet' in screen() and saved() == []
assert not g.buttons['Healing##kindcure'], 'a cure was offered for an enemy'
frame('Enfeebling##kindenfeebling')
choose('Slow')
wait()
assert last() == 'add 1 1 2 2 2 56 61 2', last()
frame('Foe: High defense##target1')
frame('Add condition##and')
choose('Custom number...')
frame(None, '##customwhen', 'Has ... HP or more')
g.typed = 11000
frame('Use it##customuse')
wait()
assert last() == 'put 1 1 2 2 2 56 61 2 56 110' and '(+1 more)' in cells('target')[0], (last(), cells('target'))
assert list(g.ran[1][2].values())[1][1] == 56
frame('Foe: High defense  (+1 more)##target1')
frame('x##drop1')
wait()
assert last() == 'put 1 1 2 2 2 56 56 110' and cells('target')[0] == 'Foe: Has 11000 HP or more'

# A target the action can't be used on: it asks for another action, and the saved rule stays until then.
frame('Foe: Has 11000 HP or more##target1')
frame('Ally##group1')
frame(None, '##which', "A KO'd player")
choose("Ally: KO'd")
frame()
assert cells('action')[0] == 'Choose an action' and saved()[0][0] == 2
frame('Undo##undo')
frame()
assert cells('action')[0] == 'Slow'

# Every condition the 0.5.0 window had is still offered somewhere, and the server takes every choice.
ui = lua.eval("dofile(addon_dir .. 'gambitlist.lua')")
made = ui.new(lambda line: None)
people = lua.eval("{ [1] = { name = 'Kupipi', spell = 898 }, [2] = { name = 'Ajido', spell = 904 } }")
offered, refused = set(), []
valid = lua.eval("function(who, c, a) return package.loaded['scripts/globals/trust_list'].valid({ who = who, when = { { c, a } }, reaction = 2, selector = 2, action = 1 }) end")
for who in (1, 14, 11, 3, 8, 4, 5, 6, 7, 10, 0, 2):
    group = who if who in (0, 2) else 1
    for heading in ui.SHOW.values():
        if (heading['only'] is not None and heading['only'] != group) or heading['never'] == group:
            continue
        for condition in made.choicesFor(heading[1], who, people, 1).values():
            offered.add(condition[1])
            if not valid(who, condition[1], condition[2]):
                refused.append((who, condition[1], condition[2]))
assert not refused, refused
assert offered == {w[1] for w in ui.WHEN.values()}, {w[1] for w in ui.WHEN.values()} - offered

# The emergency rule hidden below a wider one is marked.
frame(None, '##plan', 'Empty list'); frame('Replace##yes'); wait()
for row, words in ((1, 'Ally: HP < 75%'), (2, 'Ally: HP < 25%')):
    frame(f'Add a target##target{row}')
    choose(words)
    frame('Healing##kindcure')
    choose('Cure')
    wait()
frame()
assert 'Rule 2 will hardly ever run' in '\n'.join(g.tips.values())

# Sets, the main switch and a narrow window.
frame('Gambits: On##power'); wait()
assert last() == 'power 0' and g.buttons['Gambits: Off##power']
frame('Gambits: Off##power'); wait()
frame(None, '##set', 'Boss'); wait()
assert last() == 'set 2' and g.combos['##set'] == 'Set: Boss'
g.wide = 420
frame('Undo##undo'); wait()
assert last() == 'set 1' and cells('target')[0] == 'Ally: HP < 75%'
g.wide = None

# The server says no: say why, show what is saved. No answer: say so, and offer to try again.
lua.execute("kept = trust.getTrustListActions; real_valid = package.loaded['scripts/globals/trust_list'].valid; package.loaded['scripts/globals/trust_list'].valid = function() return false end")
frame('Ally: HP < 75%##target1')
choose('Ally: HP < 50%')
frame()  # the change goes out and is refused; the question after it is answered normally
lua.execute("package.loaded['scripts/globals/trust_list'].valid = real_valid")
wait()
assert "can't be saved" in screen() and cells('target')[0] == 'Ally: HP < 75%', screen()
g.hold = True
frame('On##on1')
for _ in range(15):
    frame()
g.now = g.now + 25
frame(); frame()
assert 'did not answer' in screen() and g.buttons['Try again##again']
lua.execute('sent = {}')
g.hold = False
frame('Try again##again'); wait()
assert 'Saved' in screen()
# With the Timestamp addon on, the answers are still read and hidden. A player can't fake one.
g.stamped = True
frame('On##on1'); wait()
assert 'Saved' in screen() and cells('on')[0] == 'Off', screen()
lua.execute(r"""for _, before in ipairs({ 'Bob : ', '\30\81[12:34:56]\30\01 Bob : ' }) do
    local e = { message = before .. '[VT L end] 1|16777300|898', message_modified = before .. '[VT L end] 1|16777300|898' }
    events.text_in(e); assert(not e.blocked, 'a player line was read as the server') end""")
print('VanaTrust 0.6.0: targets, actions, quick clicks, undo, two conditions, exact numbers, every choice, sets, warnings and lost answers work with the real server scripts.')
