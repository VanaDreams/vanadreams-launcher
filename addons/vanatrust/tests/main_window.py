"""VanaTrust 0.7.0: the main window against the server's real order commands.
Usage: main_window.py <server repo>   (needs lupa)"""
from pathlib import Path
import re
import sys
from lupa.luajit21 import LuaRuntime

addon = Path(__file__).resolve().parents[1]
server = Path(sys.argv[1]).resolve()

# The pretend game: you, another player and three Trusts. The commands and getOrder are the server's own files.
GAME = r"""
now, sent, log, events, vars = 100, {}, {}, {}, {}
os.clock = function() return now end
addon = {}
ashita = { events = { register = function(n, _, cb) events[n] = cb end }, fs = { exists = function() return true end } }
local function trustOf(id, spell, name, roles)
    return { getID = function() return id end, getTrustID = function() return spell end, getName = function() return name end,
        getPacketName = function() return name end, getMainLvl = function() return 99 end, roles = roles,
        getObjType = function() return 2 end, getMaster = function() return player end }
end
xi = { settings = { main = { ENABLE_TRUST_CUSTOM_ENGAGEMENT = 1 } }, objType = { PC = 1, TRUST = 2 }, slot = setmetatable({}, { __index = function() return 0 end }),
    msg = { channel = { SYSTEM_3 = 1 } }, trust = {} }
trusts = {}
friend = { getID = function() return 671 end, getZoneID = function() return 100 end, getObjType = function() return 1 end, getName = function() return 'Stacey' end }
player = { getID = function() return 670 end, getZoneID = function() return 100 end, getMainJob = function() return 1 end, getJobLevel = function() return 99 end,
    setCharVar = function(_, k, v) vars[k] = v end, getCharVar = function(_, k) return vars[k] or 0 end, getCharVarsWithPrefix = function(_, p) return ownGear and p:find('[TrustGear]', 1, true) and { [p .. 'idle_0'] = 1 } or {} end,
    getLocalVar = function(_, k) return vars[k] or 0 end, getParty = function() return { player, friend } end,
    getPartyWithTrusts = function() return { player, friend, unpack(trusts) } end, getObjType = function() return 1 end, getMaster = function() end,
    printToPlayer = function(_, s) said[#said + 1] = s end }
everyone = { trustOf(16777300, 898, 'Apururu', 'primary healing,support'), trustOf(16777301, 900, 'Valaineral', 'tank,melee'), trustOf(16777302, 950, 'Cornelia', 'aura') }
trusts = { unpack(everyone) }
local diagnostics = { roster = function() return trusts end,
    enable = function(_, on) vars.TrustDiagnostics = on and 1 or 0 end,
    snapshot = function() if (vars.TrustDiagnostics or 0) ~= 0 then return { reason = 'waiting for master' } end end }
package.preload['scripts/globals/trust'] = function() return {} end
package.preload['scripts/globals/trust_diagnostics'] = function() return diagnostics end
loadstring('xi = xi; ' .. getOrderSource)()
function xi.trust.getRoles(trust)
    local lead = trusts[1]
    for _, t in ipairs(trusts) do if t:getID() == vars.TrustAggroLeader then lead = t end end
    return { trust.roles, lead == trust and 'puller' or nil }
end
commands = {}
for _, name in ipairs({ 'trustroster', 'trustorder', 'trustaggro', 'trustlead', 'trustcoord', 'truststatus', 'trustgear' }) do
    commands[name] = dofile(root .. 'scripts/commands/' .. name .. '.lua')
end
local party = { GetMemberZone = function() return 100 end,
    GetMemberIsActive = function(_, i) return (i < 2 or trusts[i - 1]) and 1 or 0 end,
    GetMemberServerId = function(_, i) return i == 0 and 670 or i == 1 and 671 or trusts[i - 1]:getID() end,
    GetMemberName = function(_, i) return i == 0 and 'Lee' or i == 1 and 'Stacey' or trusts[i - 1]:getName() end }
AshitaCore = { GetInstallPath = function() return 'Z:\\none\\' end,
    GetMemoryManager = function() return { GetParty = function() return party end } end,
    GetChatManager = function() return { QueueCommand = function(_, _, l) sent[#sent + 1] = l end } end }
chat = {}
function deliver()
    while #sent > 0 do
        local line = table.remove(sent, 1)
        log[#log + 1] = line:gsub('^/say ', '')
        local name, args = line:match('^/say !(%a+) ?(.*)$')
        said = {}
        if commands[name] then
            local parts = {}
            if #(commands[name].cmdprops.parameters or '') > 1 then for a in args:gmatch('%S+') do parts[#parts + 1] = a end
            elseif args ~= '' then parts[1] = args end
            commands[name].onTrigger(player, unpack(parts))
        end
        for _, text in ipairs(said) do
            local e = { message = text, message_modified = stamped and '\30\81[12:34:56]\30\01 ' .. text or text }
            events.text_in(e)
            if not e.blocked then chat[#chat + 1] = text end
        end
    end
end
"""

FAKE = r"""
package.preload.common = function() return {} end
local pushed = {}
package.preload.imgui = function()
    local im = setmetatable({}, { __index = function(_, k) error('imgui.' .. k .. ' is not expected') end })
    for _, n in ipairs({ 'SameLine', 'Separator', 'SetNextWindowSize', 'AlignTextToFramePadding', 'SetTooltip' }) do im[n] = function() end end
    for _, n in ipairs({ 'TextWrapped', 'TextUnformatted', 'TextDisabled' }) do im[n] = function(s) assert(type(s) == 'string'); texts[#texts + 1] = s end end
    for _, n in ipairs({ 'PushStyleColor', 'PushStyleVar' }) do im[n] = function(_, v) assert(v ~= nil); pushed[n] = (pushed[n] or 0) + 1; if v == GOLD then gold = true end end end
    im.PopStyleColor = function(n) pushed.PushStyleColor = pushed.PushStyleColor - n end
    im.PopStyleVar = function(n) pushed.PushStyleVar = pushed.PushStyleVar - n end
    im.Button = function(label, size) assert(size[1] > 20, label); buttons[label] = true; if gold then lit[label:match('##(.*)$')] = true end gold = false; return press == label end
    im.GetWindowSize = function() return wide or 540, 500 end
    im.GetStyle = function() return { WindowPadding = { x = 8 } } end
    im.IsItemHovered = function() return true end
    return im
end
GOLD = {}
package.preload.vdstyle = function()
    return { colors = setmetatable({ gold = GOLD }, { __index = function() return {} end }), Warn = {}, Begin = function() return true end, End = function() end,
        Status = function(s) texts[#texts + 1] = s end, Eyebrow = function(s) texts[#texts + 1] = s end,
        Button = function(label) buttons[label] = true; return press == label end }
end
package.preload.gambitlist = function()
    return { new = function() return { read = function() end, tick = function() end, forget = function() end, reset = function() end,
        refresh = function(id) opened = id end, draw = function(id) return id end } end }
end
package.preload.mainwindow = function() return dofile(addon_dir .. 'mainwindow.lua') end
for _, n in ipairs({ 'gearwindow', 'controls', 'pieces', 'augments' }) do package.preload[n] = function() return dofile(addon_dir .. n .. '.lua') end end
dofile(addon_dir .. 'tests/wire.lua')(function(line) sent[#sent + 1] = line end)
dofile(addon_dir .. 'vanatrust.lua')
function frame(button)
    press, buttons, texts, lit = button, {}, {}, {}
    if button then now = now + 0.1 end
    events.d3d_present(); now = now + 0.1
    if button then assert(buttons[button], 'no button ' .. button) end
    press = nil
    assert((pushed.PushStyleColor or 0) == 0 and (pushed.PushStyleVar or 0) == 0, 'style left behind')
    if not hold then deliver() end
end
function wait(n) for _ = 1, n or 30 do frame() end end
function screen() return table.concat(texts, '\n') end
function litNow() local t = {}; for k in pairs(lit) do t[#t + 1] = k end table.sort(t); return table.concat(t, ' ') end
for _, case in ipairs({ { '/vt', true }, { ' /VT hide ', true }, { '/vanatrust hide', true }, { '/vtx', false }, { '/vt2 show', false }, { '/say /vt', false } }) do
    local e = { command = case[1] }
    events.command(e)
    assert((e.blocked or false) == case[2], case[1])
end
events.command({ command = '/vt show' })
"""


def build(extra):
    lua = LuaRuntime(unpack_returned_tuples=True)
    g = lua.globals()
    g.addon_dir, g.root = str(addon).replace('\\', '/') + '/', str(server).replace('\\', '/') + '/'
    source = (server / 'scripts/globals/trust.lua').read_text(encoding='utf-8')
    g.getOrderSource = re.search(r'function xi\.trust\.getOrder\(player\).*?\nend\n', source, re.S)[0]
    lua.execute(GAME)
    lua.execute(extra)
    return lua, g


if __name__ == '__main__':
    lua, g = build(FAKE)
    frame, wait, lit, screen = g.frame, g.wait, g.litNow, g.screen
    log = lambda: list(g.log.values())

    def press(label, expected):
        frame(label)
        frame()
        assert expected in lit().split(), (label, lit())

    frame()
    assert 'Asking the server' in screen() and not list(g.buttons.keys()), 'old buttons flashed up'
    wait(60)
    # Opening shows what is true already; the window's own questions stay out of chat.
    assert lit() == 'geartrue orderfollow', lit()
    assert list(g.chat.values()) == [], list(g.chat.values())
    assert '!trustgear auto' not in log(), 'asked what the roster had already said'

    for order, name in (('assist', 'Assist'), ('hold', 'Hold'), ('retreat', 'Retreat'), ('hunt', 'Hunt')):
        press(f'{name}##order{order}', 'order' + order)
        assert lua.eval('xi.trust.getOrder(player)') == order and lit().count('order') == 1

    # Hunt: pull is unknown until the server says it. The leader is the one the server uses.
    assert 'pull' not in lit() and 'Your last choice' in screen() and 'lead16777300' in lit()
    assert not g.buttons['Cornelia##lead16777302'], 'a Trust that never fights was offered as leader'
    press('Farm##pullfarm', 'pullfarm')
    press('Valaineral##lead16777301', 'lead16777301')
    wait(130)
    assert lit() == 'geartrue lead16777301 orderhunt pullfarm', lit()

    # Camp survives choosing who to protect, and that player survives choosing a pull.
    press('Camp##ordercamp', 'ordercamp')
    press('Stacey##protect671', 'protect671')
    for _ in range(30):
        frame()
        assert 'ordercamp' in lit(), lit()
    assert lua.eval('xi.trust.getOrder(player)') == 'camp' and g.vars.TrustAggroDefendTarget == 671
    press('Hunt##orderhunt', 'orderhunt')
    assert 'pullfarm' in lit(), lit()
    press('NM##pullnm', 'pullnm')
    assert g.vars.TrustAggroDefendTarget == 671 and g.vars.TrustAggroOrder == 4
    press('Defend##orderdefend', 'orderdefend')
    press('Me##protectme', 'protectme')
    assert g.vars.TrustAggroDefendTarget == 670

    # An order typed in chat lights up too; a player can't fake one. Timestamp on or off.
    for stamped in (False, True):
        g.stamped = stamped
        lua.execute("sent[1] = '/say !trustorder assist'; deliver()")
        frame()
        assert 'orderassist' in lit()
        lua.execute(r"""for _, b in ipairs({ 'Bob : ', '\30\81[12:34:56]\30\01 Bob : ' }) do
            events.text_in({ message = b .. 'Trust order: hunt', message_modified = b .. 'Trust order: hunt' }) end""")
        frame()
        assert 'orderassist' in lit(), lit()

    # Gear and the extra options.
    press('Off##gearfalse', 'gearfalse')
    assert g.vars['[TrustAutoGear]'] == 2
    wait(130)
    assert 'gearfalse' in lit()
    frame('More options##more')
    wait(40)
    assert 'teamfalse' in lit() and not any('coordination' in c for c in g.chat.values())
    press('On##teamtrue', 'teamtrue')
    press('On##whytrue', 'whytrue')
    wait(130)
    assert 'Waiting for you to attack' in screen()
    press('Off##whyfalse', 'whyfalse')
    frame('Back to normal##reset')
    wait(130)
    assert 'orderfollow' in lit() and g.vars.TrustAggroLeader == 0
    press('Hunt##orderhunt', 'orderhunt')
    assert 'pulllow' in lit(), lit()

    # A lost answer never leaves a wrong light on.
    g.hold = True
    frame('Hold##orderhold')
    frame()
    assert 'orderhold' in lit()
    lua.execute('sent = {}')
    wait(100)
    assert 'did not answer' in screen() and 'orderhunt' in lit(), (lit(), screen())
    g.hold = False

    # With only your own sets the roster can't tell, so the window asks, out of chat.
    lua2, h = build('ownGear = true\n' + FAKE)
    h.wait(80)
    assert 'geartrue' in h.litNow() and list(h.log.values()).count('!trustgear auto') == 1 and not list(h.chat.values())

    # The gambit window opens from its Trust, narrow windows work, and no Trusts says what to do.
    frame('Gambits##list16777300')
    frame()
    assert g.opened == 16777300 and 'list16777300' in lit()
    g.wide = 260
    wait(5)
    g.wide = None
    lua.execute('trusts = {}')
    wait(60)
    assert 'Call a Trust to begin' in screen() and not g.buttons['Hunt##orderhunt']
    lua.execute('trusts = { unpack(everyone) }')
    wait(60)
    assert 'orderhunt' in lit(), lit()
    print('VanaTrust 0.7.0: orders, pull, protect, leader, gear, extra options, typed orders, lost answers and Timestamp work with the real server scripts.')
