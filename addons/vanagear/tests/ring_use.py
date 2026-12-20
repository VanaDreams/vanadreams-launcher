"""Ring use waits for the actual equipped item and its use delay (VG-20)."""
from pathlib import Path
import unittest

from lupa import luajit21

ADDON = Path(__file__).resolve().parent.parent

LUA = r"""
local root = ...
package.path = root .. '/?.lua;' .. package.path
bit = require('bit')
package.loaded['vg.i18n'] = { Chat = function()
    return { header = function() return '' end, message = function(s) return s end }
end }
package.loaded['vg.lists'] = { UseWords = {} }
package.loaded['vg.data'] = { SlotBit = {} }
local clock, equipped, item, sent = 0, nil, { Id = 28540, Count = 1 }, {}
os.clock = function() return clock end
print = function() end
local inventory = {
    GetEquippedItem = function(_, slot) assert(slot == 14); return equipped end,
    GetContainerItem = function(_, bag, index)
        if bag == 8 and index == 7 then return item end
    end,
}
AshitaCore = {
    GetMemoryManager = function() return { GetInventory = function() return inventory end } end,
    GetChatManager = function() return { QueueCommand = function(_, _, cmd) sent[#sent + 1] = cmd end } end,
}
gData = {
    Constants = { EquipSlotNames = {} },
    GetEquipSlot = function(slot) assert(slot == 'Ring2'); return 15 end,
    GetAction = function() return nil end,
}
gFunc = { ForceEquip = function(slot) assert(slot == 'Ring2') end, Equip = function() end }
gVana = { Pieces = {{ Id = 28540, Name = 'Warp Ring', Bag = 8, Index = 7, Equip = {},
    Server = { slot = 24576, use = { delay = 8 } } }} }
local use = require('vg.use')
local function tick(t) clock = t; use.Tick('HandleDefault') end
assert(use.Start('warp'))
tick(1); equipped = { Index = 0x0707 }; tick(5)
assert(#sent == 0, 'wrong bag must not count')
equipped = { Index = 0x0807 }; tick(6)
tick(14.4); assert(#sent == 0, 'use delay starts at confirmation')
equipped = nil; tick(14.5)
equipped = { Index = 0x0807 }; tick(15)
tick(23.4); assert(#sent == 0, 'losing the ring resets the delay')
tick(23.5); assert(#sent == 1 and sent[1] == '/item "Warp Ring" <me>')
tick(24); assert(#sent == 1, 'send only once')
-- A stale inventory location must never authorize use.
clock = 30
assert(use.Start('warp')) -- previous use is still active
"""

TIMEOUT = r"""
-- Reset the module to exercise a failed equip independently.
package.loaded['vg.use'] = nil
local use = require('vg.use')
equipped = { Index = 0x0807 }; item = { Id = 123, Count = 1 }
clock = 40
assert(use.Start('warp'))
clock = 48; use.Tick('HandleDefault')
assert(#sent == 1, 'a replaced item must time out without sending')
item = { Id = 28540, Count = 1 }
assert(use.Start('warp'), 'timeout releases the command')
"""


class RingUse(unittest.TestCase):
    def test_confirmation_and_delay(self):
        lua = luajit21.LuaRuntime(unpack_returned_tuples=True)
        lua.execute(LUA + TIMEOUT, str(ADDON))


if __name__ == '__main__':
    unittest.main()
