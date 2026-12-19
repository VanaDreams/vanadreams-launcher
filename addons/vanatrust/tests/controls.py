"""Mock Ashita clicks and pass the resulting text actions through the live server Lua."""
from pathlib import Path
import sys
from lupa.luajit21 import LuaRuntime

addon_dir = Path(__file__).resolve().parents[1]
server = Path(sys.argv[1]).resolve()
lua = LuaRuntime()
lua.globals().addon_path = str(addon_dir / 'vanatrust.lua')
lua.globals().command_path = str(server / 'scripts' / 'commands') + '/'
lua.execute("""
addon, events, sent, buttons = {}, {}, {}, {}
local picked, viewable, inGame = nil, true, true
local fakeNow = 100
os.clock = function() return fakeNow end
local begins, ends = 0, 0
package.preload.common = function() return {} end
package.preload.imgui = function()
    local noop = function() end
    return { TextWrapped = noop, TextUnformatted = noop, SameLine = noop, Separator = noop, SetNextWindowSize = noop,
        TextDisabled = noop,
        Checkbox = function(label, on)
            buttons[label] = true
            if picked == label then on[1] = not on[1]; return true end
            return false
        end }
end
package.preload.vdstyle = function()
    return {
        Begin = function(title, open)
            assert(title == 'VanaTrust' and open[1])
            begins = begins + 1
            return viewable
        end,
        End = function() ends = ends + 1 end,
        Eyebrow = function() end,
        Button = function(label)
            buttons[label] = true
            return picked == label
        end,
    }
end
ashita = { events = { register = function(name, id, cb) events[name] = cb end } }
local roster = {
    [0] = { 670, 'Ayla', 100 },
    { 0x01000200, 'Amchuchu', 100 },
    { 671, 'Party mate', 100 },
    { 672, 'Far mate', 101 },
    { 0x01000201, 'Other trust', 100 },
}
local party = {
    GetMemberIsActive = function(_, i) return inGame and roster[i] and 1 or 0 end,
    GetMemberZone = function(_, i) return roster[i][3] end,
    GetMemberServerId = function(_, i) return roster[i][1] end,
    GetMemberName = function(_, i) return roster[i][2] end,
}
AshitaCore = {
    GetMemoryManager = function() return { GetParty = function() return party end } end,
    GetChatManager = function() return { QueueCommand = function(_, delay, line)
        assert(delay == -1)
        sent[#sent+1] = line
    end } end,
}
dofile(addon_path)
events.d3d_present()
assert(begins == 0 and #sent == 0)
local function cmd(line)
    local event = { command = line }
    events.command(event)
    return event.blocked
end
assert(not cmd('/say /vanatrust'))
assert(cmd('/VanaTrust SHOW'))
inGame = false
events.d3d_present()
assert(begins == 1 and ends == 1 and next(buttons) == nil)
inGame, viewable = true, false
events.d3d_present()
assert(begins == 2 and ends == 2 and next(buttons) == nil)
viewable = true
events.d3d_present()
assert(buttons['Lead##16777728'] and buttons['Party mate##defend671'] and not buttons['Far mate##defend672'])
assert(#sent == 0)
local cases = {
    { 'Low', '!trustaggro low' }, { 'Farm', '!trustaggro farm' },
    { 'High', '!trustaggro high' }, { 'NM', '!trustaggro nm' },
    { 'Me', '!trustaggro defend' }, { 'Party mate##defend671', '!trustaggro defend 671' },
    { 'Trust leads', '!trustengage on' }, { 'Normal', '!trustengage off' },
    { 'Ask', '!trustengage' }, { 'First called', '!trustlead first' },
    { 'Lead##16777728', '!trustlead 16777728' },
    { 'Lead##16777729', '!trustlead 16777729' },
}
local globals, replies, vars = {}, {}, {}
xi = { settings = { main = { ENABLE_TRUST_CUSTOM_ENGAGEMENT = 1 } }, objType = { PC = 1, TRUST = 2 } }
local player = {
    getID = function() return 670 end,
    getZoneID = function() return 100 end,
    setCharVar = function(_, k, v) vars[k] = v end,
    getCharVar = function(_, k) return vars[k] or 0 end,
    printToPlayer = function(_, s) replies[#replies+1] = s end,
}
local function entity(id, name, kind, owner)
    return {
        getID = function() return id end, getName = function() return name end,
        getZoneID = function() return 100 end, getObjType = function() return kind end,
        getMaster = function() return owner end,
    }
end
local mate = entity(671, 'Party mate', xi.objType.PC)
local lead = entity(16777728, 'Amchuchu', xi.objType.TRUST, player)
local other = entity(16777729, 'Other trust', xi.objType.TRUST, mate)
player.getParty = function() return { mate } end
player.getPartyWithTrusts = function() return { lead, other } end
local handlers = {}
for _, name in ipairs({ 'trustaggro', 'trustengage', 'trustlead' }) do
    handlers[name] = dofile(command_path .. name .. '.lua')
    assert(handlers[name].cmdprops.permission == 0)
end
for i, case in ipairs(cases) do
    picked = case[1]
    events.d3d_present()
    assert(#sent == i and sent[i] == '/say ' .. case[2], case[1])
    picked = nil
    events.d3d_present()
    assert(#sent == i)
    local name, argStr = sent[i]:match('^/say !([^ ]+) ?(.*)$')
    local args = {}
    for a in argStr:gmatch('%S+') do args[#args+1] = a end
    handlers[name].onTrigger(player, unpack(args))
    assert(#replies == i + (i >= 9 and 1 or 0))
    if i <= 5 then assert(vars.TrustAggroOrder == i and vars.TrustAggroDefendTarget == 670) end
    if i == 6 then assert(vars.TrustAggroOrder == 5 and vars.TrustAggroDefendTarget == 671) end
    if i == 7 then assert(vars.TrustEngageType == 2) end
    if i == 8 then assert(vars.TrustEngageType == 0) end
    if i == 9 then assert(replies[#replies]:find('Currently set to', 1, true)) end
    if i == 10 then assert(vars.TrustAggroLeader == 0) end
    if i >= 11 then assert(vars.TrustAggroLeader == 16777728) end
end
-- Trust abilities: the panel asks each of your Trusts once (one line per 1.2 s), reads the hidden answers,
-- lists what it uses with a switch each, and sends !trustuse when one is clicked
local before = #sent
events.d3d_present()
assert(#sent == before)                      -- nothing goes out inside the 1.2 s gap
fakeNow = fakeNow + 1.3
events.d3d_present()
assert(sent[before + 1] == '/say !trustgear 16777728 info')
fakeNow = fakeNow + 1.3
events.d3d_present()
assert(sent[before + 2] == '/say !trustuse 16777728 info')
fakeNow = fakeNow + 1.3
events.d3d_present()
assert(sent[before + 3] == '/say !trustgear 16777729 info')   -- the other Trust is asked too (the server answers only for yours)
local function reply(text)
    local e = { message = text }
    events.text_in(e)
    return e.blocked
end
assert(reply('[VG trust] 16777728|Amchuchu|7|1|99|20|save1'))
assert(reply('[VG uses] 16777728|flash:ability,cure_iv:cure,savage_blade:weaponskill'))
assert(reply('[VG off] 16777728|savageblade'))
assert(not reply('Somebody: hello'))
events.d3d_present()
assert(buttons['flash##use16777728_flash'] and buttons['cure iv##use16777728_cure_iv'])
local n = #sent
picked = 'flash##use16777728_flash'
events.d3d_present()
picked = nil
for _ = 1, 5 do          -- the asks still waiting go first, one line per 1.2 s
    fakeNow = fakeNow + 1.3
    events.d3d_present()
end
local found = false
for k = n + 1, #sent do if sent[k] == '/say !trustuse 16777728 off flash' then found = true end end
assert(found, 'unticking flash sends !trustuse off')
assert(cmd('/vanatrust hide'))
events.d3d_present()
assert(begins == ends)
""")
assert (addon_dir / "vdstyle.lua").read_bytes() == (addon_dir.parent / "_shared" / "vdstyle.lua").read_bytes()
print("VanaTrust: 12 button routes, server-side ownership, manual-only dispatch and exact shared theme passed.")
