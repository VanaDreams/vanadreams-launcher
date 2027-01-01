"""VanaTrust 0.8.0: the Gear window against the server's real !trustwear and automatic gear.
Usage: gear_window.py <server repo>   (needs lupa)"""
from pathlib import Path
import re
import sys

import main_window

addon, server = main_window.addon, main_window.server

# The pretend game of main_window.py, with the bags, worn gear and Trusts of the server's own test_trust_wear.py.
WEAR = re.search(r'SETUP = r"""(.*?)"""', (server / 'tools/vanadreams/tests/test_trust_wear.py').read_text(encoding='utf-8'), re.S)[1]
GAME = r"""
do
    local oldXi, oldPlayer, oldTrusts, oldVars = xi, player, trusts, vars
    wearSetup()
    for k, v in pairs(oldXi) do if xi[k] == nil then xi[k] = v end end
    for k, v in pairs(oldPlayer) do if player[k] == nil then player[k] = v end end
    player.getObjType, player.getID = function() return 0 end, oldPlayer.getID
    trusts, party = oldTrusts, oldTrusts
    for i = #trusts, 1, -1 do trusts[i] = nil end
end
local function named(t, name, roles) t.getName, t.getPacketName, t.roles = function() return name end, function() return name end, roles return t end
dofile(root .. 'modules/vanadreams/lua/trust_auto_gear.lua')
commands.trustwear = dofile(root .. 'scripts/commands/trustwear.lua')
valaineral = named(trust(16777301, 900, xi.job.PLD, { { name = 'savage_blade', kind = 'weaponskill' }, { name = 'cure_iv', kind = 'cure' } }), 'Valaineral', 'tank,melee')
apururu = named(trust(16777300, 898, xi.job.WHM, HEALER), 'Apururu', 'primary healing')
descriptions = {}
local resources = { GetItemById = function(_, id) return descriptions[id] and { Name = { descriptions[id][1] }, Description = { descriptions[id][2] } } end }
local inventory = { GetContainerCountMax = function(_, bag) return bags[bag] and 80 or 0 end,
    GetContainerItem = function(_, bag, at)
        local i = bags[bag][at]
        return i and { Id = i.getID(), Count = 1, Extra = i.extra or ('\0'):rep(28) } or { Id = 0, Count = 0, Extra = '' }
    end }
local memory = AshitaCore.GetMemoryManager()
AshitaCore.GetMemoryManager = function() return { GetParty = memory.GetParty, GetInventory = function() return inventory end } end
AshitaCore.GetResourceManager = function() return resources end
local queue = AshitaCore.GetChatManager().QueueCommand
AshitaCore.GetChatManager = function() return { QueueCommand = function(a, b, l) assert(#l <= 120, l); queue(a, b, l) end } end
-- piece(id, name, words, bag, place, slots, level, stats, kind)
function piece(id, name, words, bag, at, slots, level, stats, kind)
    descriptions[id] = { name, words }
    return item(id, bag, at, slots, ALL, level, stats, kind)
end
"""

FAKE = r"""
local pushed = 0
local im = setmetatable({}, { __index = function(_, k) error('imgui.' .. k .. ' is not expected') end })
for _, n in ipairs({ 'Separator', 'SetNextWindowSize', 'BeginChild', 'AlignTextToFramePadding' }) do im[n] = function() end end
for _, n in ipairs({ 'TextWrapped', 'TextUnformatted', 'TextDisabled' }) do im[n] = function(s) assert(type(s) == 'string'); texts[#texts + 1] = s end end
im.PushStyleColor = function(_, v) assert(v); pushed = pushed + 1 end
im.PushStyleVar = im.PushStyleColor
im.PopStyleColor = function(n) pushed = pushed - n end
im.PopStyleVar = im.PopStyleColor
im.PushTextWrapPos = function() pushed = pushed + 1 end
im.PopTextWrapPos = function() pushed = pushed - 1 end
im.GetWindowSize = function() return 900, 700 end
im.GetContentRegionAvail = function() return 480, 500 end
im.GetFrameHeight = function() return 24 end
im.GetStyle = function() return { WindowPadding = { x = 8 } } end
im.CalcTextSize = function(s) return #s * 7 end
im.SetTooltip = function(s) texts[#texts + 1] = 'tip: ' .. s end
im.IsItemHovered = function() return hovered == last end
-- SameLine needs something after it, or the next row lands on this one.
im.SameLine = function() open = #texts end
im.EndChild = function() assert(open ~= #texts, 'a row was left open') end
local function control(label)
    local words, key = label:match('^(.-)##(.*)$')
    buttons[key], last, texts[#texts + 1] = words, key, words
    return press == key
end
im.Button = control
package.preload.common = function() return {} end
package.preload.imgui = function() return im end
package.preload.vdstyle = function()
    local function say(s) texts[#texts + 1] = s end
    return { colors = setmetatable({}, { __index = function() return { 1, 1, 1, 1 } end }), Warn = {}, Gold = {}, Begin = function() return true end,
        End = function() end, Status = say, Eyebrow = say, Button = function(label) return control(label) end,
        Selectable = function(label, on) local hit = control(label); if on then chosen = last end return hit end }
end
package.preload.gambitlist = function() return { new = function() return { read = function() end, tick = function() end, forget = function() end, reset = function() end } end } end
for _, n in ipairs({ 'mainwindow', 'gearwindow', 'controls', 'pieces', 'augments' }) do package.preload[n] = function() return dofile(addon_dir .. n .. '.lua') end end
dofile(addon_dir .. 'vanatrust.lua')
function frame(key)
    press, buttons, texts, chosen = key, {}, {}, nil
    now = now + 0.1
    events.d3d_present()
    assert(not key or buttons[key], 'no control ' .. tostring(key))
    press = nil
    assert(pushed == 0, 'style left behind')
    if not hold then deliver() end
end
function wait(n) for _ = 1, n or 60 do frame() end end
function screen() return table.concat(texts, '\n') end
function row(slot) -- what stands beside a slot's box
    for i, t in ipairs(texts) do if t == buttons['slot' .. slot] and texts[i - 1] == slotNames[slot + 1] then return t .. '|' .. tostring(texts[i + 1]) end end
end
slotNames = { 'Main', 'Sub', 'Range', 'Ammo', 'Head', 'Body', 'Hands', 'Legs', 'Feet', 'Neck', 'Waist', 'Ear 1', 'Ear 2', 'Ring 1', 'Ring 2', 'Back' }
events.command({ command = '/vanatrust show' })
"""

LONG = '\n'.join(f'Line {n} of the longest text' for n in range(1, 17)) + '\nHaste+4% \x81\x9a \xef\x1f+10 \xef\x26-5'


def build(extra):
    lua, g = main_window.build('')
    lua.execute('function wearSetup() ' + WEAR + ' end')
    lua.execute(GAME)
    lua.execute(extra)
    lua.execute(FAKE)
    return lua, g


if __name__ == '__main__':
    escaped = ''.join(f'\\{b:03d}' for b in LONG.encode('latin-1'))
    lua, g = build(f'''
        long = "{escaped}"
        piece(100, 'Better Mitts', long, 0, 1, {{ SLOT.HANDS }}, 1, {{ ENMITY = 5 }})
        piece(101, 'Plain Mitts', 'DEF:10', 10, 1, {{ SLOT.HANDS }}, 1, {{ ENMITY = 2 }})
        item(101, 11, 4, {{ SLOT.HANDS }}, ALL, 1, {{ ENMITY = 2 }}).extra = '\\2\\3' .. '\\1\\0' .. ('\\0'):rep(24)
        worn[6] = piece(102, 'My Mitts', 'DEF:12', 0, 3, {{ SLOT.HANDS }}, 1, {{ ENMITY = 9 }})
        piece(103, 'High Mitts', 'DEF:99', 0, 4, {{ SLOT.HANDS }}, 200, {{ ENMITY = 9 }})
        piece(200, 'Good Hat', 'DEF:20', 8, 2, {{ SLOT.HEAD }}, 1, {{ ENMITY = 3, ATT = 10 }})
        piece(300, 'Red Ring', 'HP+5', 16, 2, {{ SLOT.RING1, SLOT.RING2 }}, 1, {{ ENMITY = 1 }})
        trusts[1] = valaineral; xi.trustAutoGear.apply(player, valaineral)
    ''')
    frame, wait, screen, row = g.frame, g.wait, g.screen, g.row
    has = lambda *words: [w for w in words if w not in screen()] == []
    sent = lambda: [l for l in g.log.values() if l.startswith('!trustwear')]

    # Opening it shows what is on; nothing from it reaches chat.
    wait(30)
    frame('wear16777301')
    frame()
    assert has('Asking the server what Valaineral wears')
    wait()
    assert row(6) == 'Better Mitts|Automatic' and row(4) == 'Good Hat|Automatic', screen()
    assert row(0).startswith('Empty|') and has('How it works', 'Worn for the whole fight', 'Saved')
    assert not [c for c in g.chat.values() if 'VT' in c]

    # Every choice says where it is, and why it can't be used.
    frame('slot6')
    wait(30)
    assert has("Choose Valaineral's hands piece", 'The server picks: Better Mitts', 'Better Mitts\nInventory', 'Plain Mitts\nWardrobe 2 and Wardrobe 3',
               'My Mitts\nYou are wearing it. Inventory', "High Mitts\nValaineral's level is too low. Inventory"), screen()
    assert g.chosen == 'auto'

    # The game's own words: all 17 lines, % signs, and element pictures as words.
    assert has('Wearing now', 'In your Inventory', 'Line 1 of', 'Line 16 of', 'Haste+4% * Fire+10 Dark-5', 'Point at a piece'), screen()
    g.hovered = 'item101'
    wait(2)
    g.hovered = None
    frame()
    assert has('Pointing at', 'In your Wardrobe 2 and Wardrobe 3', 'DEF:10', 'Augments, Wardrobe 3', 'HP+1'), screen()

    # Pieces that can't be used don't react. A pick shows at once, is really worn, and stays after the answers.
    before = len(sent())
    frame('item102'); frame('item103')
    assert len(sent()) == before or 'pick' not in ' '.join(sent())
    frame('item101')
    frame()
    assert row(6) == 'Plain Mitts|Your pick' and g.chosen == 'item101' and has('Saving...'), screen()
    wait(100)
    assert row(6) == 'Plain Mitts|Your pick' and has('Saved') and row(4) == 'Good Hat|Automatic'
    assert g.vars['[TrustPick]900_engaged_6'] == 101 and g.vars['[TrustGear]900_engaged_6'] == 101
    assert g.vars['[TrustPick]900_engaged_4'] is None

    # Undo, back to automatic, and the whole set.
    frame('undo'); wait(100)
    assert row(6) == 'Better Mitts|Automatic' and g.vars['[TrustPick]900_engaged_6'] is None, screen()
    frame('item101'); frame('slot13'); wait(60)
    frame('item300'); wait(60)
    assert row(6) == 'Plain Mitts|Your pick' and row(13) == 'Red Ring|Your pick'
    frame('all'); wait(100)
    assert row(6) == 'Better Mitts|Automatic' and not [k for k in g.vars.keys() if k.startswith('[TrustPick]')], list(g.vars.keys())
    frame('undo'); wait(140)
    assert row(6) == 'Plain Mitts|Your pick' and row(13) == 'Red Ring|Your pick', screen()
    # The only ring moves: one piece can't be in two places. Undo moves it back.
    frame('slot14'); wait(60)
    frame('item300'); wait(100)
    assert row(14) == 'Red Ring|Your pick' and row(13).startswith('Empty'), screen()
    frame('undo'); wait(140)
    assert row(13) == 'Red Ring|Your pick' and row(14).startswith('Empty'), screen()

    # You put the picked piece on yourself: the row says it waits, and why.
    frame('slot6')
    lua.execute('worn[6] = bags[10][1]; bags[11][4] = nil; xi.trustAutoGear.refresh(player)')
    g.hovered = 'slot13'
    wait(330)
    assert row(6) == 'My Mitts|Waiting' and has('You picked Plain Mitts, but it is not on now', 'You are wearing it. It goes on again when it can.'), screen()
    lua.execute('worn[6] = bags[0][3]; xi.trustAutoGear.refresh(player)')
    wait(330)
    assert row(6) == 'Plain Mitts|Your pick', screen()

    # Another set: what stays on from Fighting is named so, and a pick there touches only that set.
    frame('setweaponskill'); wait(60)
    assert row(6) == 'Plain Mitts|Fighting' or row(6).endswith('|Automatic'), screen()
    assert has('Goes on for each weapon skill') and row(13) == 'Red Ring|Fighting', screen()
    frame('item100'); wait(100)
    assert row(6) == 'Better Mitts|Your pick' and g.vars['[TrustPick]900_weaponskill_6'] == 100 and g.vars['[TrustPick]900_engaged_6'] == 101

    # Your only ring in the other ring slot of this set: it leaves the slot it has for Fighting.
    frame('slot14'); wait(60); frame('item300'); wait(100)
    assert row(14) == 'Red Ring|Your pick' and row(13).startswith('Empty|'), screen()
    frame('undo'); wait(100)
    assert row(13) == 'Red Ring|Fighting', screen()
    frame('slot6'); wait(60)

    # A second Trust: the first one called keeps its picks, and the other is told who has the piece.
    lua.execute('trusts[2] = apururu; xi.trustAutoGear.apply(player, apururu)')
    wait(160)
    frame('trust16777300')
    wait(100)
    frame('slot6'); wait(60)
    assert has("Choose Apururu's hands piece", 'Valaineral has it. Inventory') and 'weaponskill' not in str(list(g.buttons.keys())), screen()
    frame('trust16777301'); wait(60)

    # Automatic gear off: the window says an empty slot is left alone.
    frame('gearfalse'); wait(330)
    frame('setengaged'); frame('slot6'); wait(60)
    assert has('Automatic gear is off, so this slot is left alone.') and row(6) == 'Plain Mitts|Your pick', screen()
    frame('geartrue'); wait(60)

    # Every bag a Trust can use has its own name.
    for bag, name in {0: 'Inventory', 8: 'Wardrobe', 10: 'Wardrobe 2', 11: 'Wardrobe 3', 12: 'Wardrobe 4', 13: 'Wardrobe 5', 14: 'Wardrobe 6',
                      15: 'Wardrobe 7', 16: 'Wardrobe 8'}.items():
        lua.execute(f"bags[11] = bags[11] or {{}}; for b in pairs(bags) do bags[b][20] = nil end; piece(400, 'Feet', 'x', {bag}, 20, {{ SLOT.FEET }}, 1, {{ ENMITY = 1 }}); xi.trustAutoGear.refresh(player)")
        frame('slot8')
        wait(330)
        assert f'Feet\n{name}' in g.screen().split('\nWearing now')[0] and has('In your ' + name), (bag, screen())

    # Lost answers and a no from the server.
    g.hold = True
    frame('slot6'); frame('item100')
    lua.execute('sent = {}')
    for _ in range(450):
        frame(); lua.execute('sent = {}')
    g.hold = False
    assert has('the last change may not be saved'), screen()
    wait(300)
    assert row(6) == 'Plain Mitts|Your pick', screen()
    lua.execute('bags[0][1] = nil')
    frame('item100'); wait(60)
    assert has('not in your bags any more') and row(6).startswith('Plain Mitts'), screen()

    # The same questions are not repeated more than about twice a minute.
    wait(100)
    before = len(sent())
    wait(600)
    assert len(sent()) - before <= 8, sent()[before:]

    # Dismissed: the window closes, and nothing is asked about it any more.
    lua.execute('trusts[1] = apururu; trusts[2] = nil')
    wait(160)
    assert 'Show what they wear for' not in screen()

    # Augments, as the server counts them.
    lua.execute(r"""function bytes(...) local o = {} for i = 1, 28 do o[i] = string.char((select(i, ...)) or 0) end return table.concat(o) end
        function aug(...) return require('pieces').augments(bytes(...)) end""")
    aug = lambda *b: list(lua.globals().aug(*(list(b) + [0] * (28 - len(b)))).values())
    assert aug(2, 3, 1, 2 << 3, 9, 0) == ['HP+3', 'MP+1'], aug(2, 3, 1, 2 << 3, 9, 0)
    assert aug(2, 0x23, 0, 0, 0, 0, 2, 9, 8, 4) == ['HP+10', 'Attack+5'], aug(2, 0x23, 0, 0, 0, 0, 2, 9, 8, 4)
    assert aug(3, 131, 1, 1, 1, 1) == [] and aug(1, 3, 1, 1) == [] and aug() == []

    # A server without it: no Gear button, and the rest works as before.
    lua2, h = build(r"""
        trusts[1] = valaineral
        local roster = commands.trustroster.onTrigger
        commands.trustroster.onTrigger = function(...) roster(...); said[#said] = said[#said]:gsub('|gear1$', '') end
    """)
    h.wait(60)
    assert h.buttons['orderhunt'] and h.buttons['list16777301'] and not h.buttons['wear16777301'], h.screen()
    print('VanaTrust 0.8.0: the Gear window shows, picks, undoes, explains and recovers with the real server scripts.')
