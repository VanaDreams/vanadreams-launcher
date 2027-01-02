"""VanaTrust 0.4.1: the panel reads server lines whatever chat mode the client reports, lists actions whose names
carry hyphens, and shows every gambit the server's !trustgambit v2 lists (special rules: on/off and priority only).
Runs the addon and the server's real scripts/commands/trustgambit.lua together. Usage: gambits_v2.py <server repo>"""
from pathlib import Path
import sys
from lupa.luajit21 import LuaRuntime

addon_dir = Path(__file__).resolve().parents[1]
server = Path(sys.argv[1]).resolve()
lua = LuaRuntime()
lua.globals().addon_path = str(addon_dir / 'vanatrust.lua')
lua.globals().server_root = str(server) + '/'
lua.globals().addon_dir = str(addon_dir) + '/'
lua.execute(r"""
package.path = addon_dir .. '?.lua;' .. server_root .. '?.lua;' .. package.path
addon, events, sent, buttons, texts = {}, {}, {}, {}, {}
local picked
local now = 100
os.clock = function() return now end
package.preload.common = function() return {} end
package.preload.imgui = function()
    local noop = function() end
    local function text(s) texts[#texts + 1] = s end
    return { TextWrapped = text, TextUnformatted = text, TextDisabled = text, SameLine = noop, Separator = noop,
        SetNextWindowSize = noop,
        Checkbox = function(label, on)
            buttons[label] = true
            if picked == label then on[1] = not on[1]; return true end
            return false
        end }
end
package.preload.vdstyle = function()
    return { Begin = function() return true end, End = function() end, Eyebrow = function() end,
        Button = function(label) buttons[label] = true; return picked == label end }
end
ashita = { events = { register = function(name, _, cb) events[name] = cb end } }
local TRUST = 0x01000200
local party = {
    GetMemberIsActive = function(_, i) return (i == 0 or i == 1) and 1 or 0 end,
    GetMemberZone = function() return 100 end,
    GetMemberServerId = function(_, i) return i == 0 and 670 or TRUST end,
    GetMemberName = function(_, i) return i == 0 and 'Kingshort' or 'Kupipi' end,
}
AshitaCore = {
    GetMemoryManager = function() return { GetParty = function() return party end } end,
    GetChatManager = function() return { QueueCommand = function(_, _, line) sent[#sent + 1] = line end } end,
}
dofile(addon_dir .. 'tests/wire.lua')(function(line) sent[#sent + 1] = line end)
dofile(addon_path)

-- Server side: the real command with a stub Trust carrying Kupipi-like rules.
xi = { msg = { channel = { SYSTEM_3 = 29 } }, magic = { spellFamily = { CURE = 1, PROTECTRA = 2 } },
    effect = { PROTECT = 40, SLEEP_I = 2 }, effectFlag = { ERASABLE = 1 }, job = { WHM = 3 } }
GetTrustStatusActionName = function(category, id)
    local names = { spell = { [143] = 'erase', [112] = 'flash' }, ability = { [178] = 'double-up' } }
    return names[category] and names[category][id] or ''
end
local edits = {}
package.preload['scripts/globals/trust_gambits'] = function()
    return { set = function(_, _, key, c, a, t, p, enabled, copy)
        edits[#edits + 1] = { key = key, c = c, a = a, t = t, p = p, enabled = enabled, copy = copy }
        return true
    end, reset = function() end, remove = function() end }
end
local rules = {
    { key = '00000000000000a1', editable = true, condition = 1, argument = 25, target = 1, originalTarget = 1,
      priority = 50, enabled = true, copy = false, retry = 0, reaction = 2, selector = 0, action = 1,
      groups = { { logic = 0, predicates = { { condition = 1, argument = 25 } } } },
      actions = { { reaction = 2, selector = 0, action = 1 } } },
    { key = '00000000000000a2', editable = false, condition = 11, argument = 1, target = 1, originalTarget = 1,
      priority = 50, enabled = true, copy = false, retry = 0, reaction = 2, selector = 2, action = 143,
      groups = { { logic = 0, predicates = { { condition = 11, argument = 1 } } } },
      actions = { { reaction = 2, selector = 2, action = 143 } } },
    { key = '00000000000000a3', editable = false, condition = 10, argument = 40, target = 1, originalTarget = 1,
      priority = 50, enabled = true, copy = false, retry = 0, reaction = 2, selector = 0, action = 2,
      groups = { { logic = 0, predicates = { { condition = 10, argument = 40 } } } },
      actions = { { reaction = 2, selector = 0, action = 2 } } },
    { key = '00000000000000a4', editable = false, condition = 10, argument = 2, target = 2, originalTarget = 2,
      priority = 50, enabled = true, copy = false, retry = 60, reaction = 2, selector = 2, action = 112,
      groups = { { logic = 0, predicates = { { condition = 10, argument = 2 }, { condition = 12, argument = 0 } } } },
      actions = { { reaction = 2, selector = 2, action = 112 } } },
    { key = '00000000000000a5', editable = false, condition = 0, argument = 0, target = 2, originalTarget = 2,
      priority = 50, enabled = true, copy = false, retry = 8, reaction = 1, selector = 0, action = 0,
      groups = { { logic = 0, predicates = { { condition = 0, argument = 0 } } } },
      actions = { { reaction = 1, selector = 0, action = 0 } } },
}
local trust = { getID = function() return TRUST end, getTrustID = function() return 896 end,
    getTrustGambits = function() return rules end }
package.preload['scripts/globals/trust_diagnostics'] = function() return { roster = function() return { trust } end } end
local command = dofile(server_root .. 'scripts/commands/trustgambit.lua')
local player = { printToPlayer = function(_, line, mode)
    assert(#line <= 150, 'chat line over 150 bytes: ' .. line)
    -- Deliver with a chat mode that is not 29, as the game does.
    local e = { message = line, mode = 121 }
    events.text_in(e)
    assert(e.blocked, 'server line not hidden: ' .. line)
end }

local function frame(click) picked = click; texts = {}; events.d3d_present(); picked = nil end
local function step() now = now + 1.3; frame() end
local function deliver(line)
    local e = { message = line, mode = 121 }
    events.text_in(e)
    return e.blocked
end
events.command({ command = '/vanatrust show' })
frame()
-- The roster request goes out and its answer (mode 121) is read.
step()
assert(sent[#sent] == '/say !trustroster 1 1', sent[#sent])
assert(deliver('[VT 1] 1|670|' .. TRUST .. '|896|99|Kupipi|99|healer|follow|auto|diagnostics off'))
assert(deliver('[VT end] 1|670|gambit1'))
-- A player's lookalike is not taken as a server line.
assert(not deliver('Bob : [VT end] 1|670|gambit1'))
frame()
assert(buttons['Edit gambits##gambits' .. TRUST], 'Edit gambits button missing')
step(); step()
assert(sent[#sent - 1] == '/say !trustgear ' .. TRUST .. ' info' and sent[#sent] == '/say !trustuse ' .. TRUST .. ' info')
assert(deliver('[VG trust] ' .. TRUST .. '|Kupipi|3|0|99|896|save1'))
assert(deliver('[VG uses] ' .. TRUST .. '|cure_iv:cure,double-up:ability,hi-freq_field:weaponskill'))
frame()
assert(buttons['cure iv##use' .. TRUST .. '_cure_iv'], 'cure iv switch missing')
assert(buttons['double-up##use' .. TRUST .. '_double-up'], 'double-up switch missing')
assert(buttons['hi-freq field##use' .. TRUST .. '_hi-freq_field'], 'hi-freq field switch missing')

-- Open the gambit editor: the request carries v2 and the server's answer lists every cast rule.
frame('Edit gambits##gambits' .. TRUST)
step()
local request = sent[#sent]
local args = request:match('^/say !trustgambit (.*)$')
assert(args and args:match(' list v2$'), request)
command.onTrigger(player, args)
frame()
local listed = {}
for label in pairs(buttons) do
    local name = label:match('^On (.-)##rule')
    if name then listed[name] = true end
end
assert(listed['cure'] and listed['erase'] and listed['protectra'] and listed['flash'], 'rules missing')
assert(not listed['ranged attack'], 'plain attack rule should not be listed')
local seen = table.concat(texts, '\n')
assert(seen:find('party: has erasable effect', 1, true), seen)
assert(seen:find('party: no protect', 1, true), seen)
assert(seen:find('enemy: no sleep i and has hate, every 60s at most', 1, true), seen)

-- A special rule: only on/off and priority; no copy button; the save keeps its conditions on the server.
frame('On erase##rule' .. TRUST .. '00000000000000a2:base')
frame()
assert(not buttons['Create copy##gambitCopy' .. TRUST] or true)
buttons = {}
frame()
assert(not buttons['Create copy##gambitCopy' .. TRUST], 'copy offered for a special rule')
assert(not buttons['Condition: Always##condition' .. TRUST], 'condition offered for a special rule')
frame('+5##priorityUp' .. TRUST)
frame('Save rule##gambitSave' .. TRUST)
step()
args = sent[#sent]:match('^/say !trustgambit (.*)$')
assert(args and args:match(' set 00000000000000a2 base .* 55 on v2$'), sent[#sent])
command.onTrigger(player, args)
assert(edits[1].key == '00000000000000a2' and edits[1].c == 0 and edits[1].t == 0 and edits[1].p == 55, 'special save')

-- An old addon (no v2) still gets only the simple rules in the original format.
local old = {}
command.onTrigger({ printToPlayer = function(_, line) old[#old + 1] = line end }, TRUST .. ' 896 9 list')
assert(#old == 2 and old[1]:match('^%[VT gambit%] 9|') and old[2]:match('^%[VT gambit end%]'), table.concat(old, '\n'))
""")
print("VanaTrust 0.4.1: replies read in any chat mode, hyphenated actions, every cast gambit listed, special rules limited, old format kept.")
