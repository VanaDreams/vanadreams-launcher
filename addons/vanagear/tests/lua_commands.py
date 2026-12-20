"""Lua command scripts, defaults, waiting and cancellation."""
from pathlib import Path
import unittest

from lupa import luajit21

ADDON = Path(__file__).resolve().parent.parent

LUA = r"""
local root = ...
package.path = root .. '/?.lua;' .. package.path
local clock, busy, result, used, sent = 0, false, false, {}, {}
os.clock = function() return clock end
package.loaded['vg.bags'] = {}
package.loaded['vg.use'] = {
    Busy = function() return busy end,
    Result = function() return result end,
    Cancel = function() busy = false end,
    Words = function() return { other = {} } end,
    Start = function(word) used[#used + 1] = word; busy = true; return true end,
}
package.loaded['vg.i18n'] = { Chat = function()
    return { header = function() return '' end, message = function(s) return s end }
end }
print = function() end
AshitaCore = { GetChatManager = function()
    return { QueueCommand = function(_, _, line) sent[#sent + 1] = line end }
end }
gProfile = { Scripts = {
    custom = function(vg, args)
        assert(args[1] == 'hello')
        assert(vg.use('warp'))
        vg.wait(2)
        vg.command('/echo finished')
    end,
    xp = function(vg) vg.command('/echo override') end,
    broken = function() error('test error') end,
} }
local scripts = require('vg.scripts')
assert(scripts.Run('custom', {'hello'})); scripts.Tick()
assert(used[1] == 'warp' and #sent == 0)
clock = 5; scripts.Tick(); assert(#sent == 0)
busy = false; result = true; scripts.Tick()
clock = 6.9; scripts.Tick(); assert(#sent == 0)
clock = 7; scripts.Tick(); assert(sent[1] == '/echo finished')
assert(scripts.Run('xp')); scripts.Tick(); assert(sent[2] == '/echo override')
assert(scripts.Run('holla')); scripts.Tick(); assert(used[2] == 'holla')
assert(scripts.Stop() and not busy)
assert(scripts.Run('other')); scripts.Tick(); assert(used[3] == 'other')
scripts.Stop()
assert(scripts.Run('broken')); scripts.Tick()
assert(not scripts.Run('missing'))
local use = require('vg.use')
gVana = { Sets = {Fishing={Body='Tunica'}} }
local held
use.Wear=function(name,set,armour) held=name; if name then assert(armour) end end
use.Worn=function() return held end
assert(scripts.Run('fishing')); scripts.Tick(); assert(held=='Fishing')
assert(scripts.Run('fishing',{'off'})); scripts.Tick(); assert(held==nil)
"""


class LuaCommands(unittest.TestCase):
    def test_scripts(self):
        lua = luajit21.LuaRuntime(unpack_returned_tuples=True)
        lua.execute(LUA, str(ADDON))


if __name__ == '__main__':
    unittest.main()
