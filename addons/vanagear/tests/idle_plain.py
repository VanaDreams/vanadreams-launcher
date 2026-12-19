r"""Off-game test (Seeder VG-26, BRD): /vg idle plain never swaps to Regen or Refresh by itself.

A bard with MP kept getting Idle_Refresh put on (Discord, 22 Nov 2026: "how do i get vanagear to stop
trying to swap from idle and refresh?"). plain keeps Idle on for low HP and low MP; auto still swaps;
moving still wears Movement.

    python addons/vanagear/tests/idle_plain.py
"""
import sys
from pathlib import Path

from lupa import luajit21

ADDON = Path(__file__).resolve().parent.parent

L = luajit21.LuaRuntime(unpack_returned_tuples=True)
result = L.execute(r"""
local addon_path = ...
package.path = addon_path .. '/?.lua;' .. package.path
package.loaded['vg.lists'] = { BPBuff = {}, BPDebuff = {}, BPMagical = {}, EnfeebleReady = {}, MagicReady = {} }
local worn = {}
gFunc = { EquipSet = function(set) for slot, piece in pairs(set) do worn[slot] = piece end end }
local player = { Status = 'Idle', HPP = 100, MaxMP = 900, MPP = 40, IsMoving = false }
gData = { GetPlayer = function() return player end, GetPet = function() return nil end, GetPetAction = function() return nil end }
gVana = { Toggles = {}, Sets = {
    Idle = { Head = 'Idle Hat' }, Idle_Refresh = { Head = 'Refresh Hat' }, Idle_Regen = { Head = 'Regen Hat' },
    Movement = { Feet = 'Speed Shoes' } }, Own = {} }
local stock = require('vg.stock')
local out = {}
local function run(label)
    worn = {}
    stock.HandleDefault()
    out[#out + 1] = label .. ': ' .. tostring(worn.Head) .. ' / ' .. tostring(worn.Feet)
end
gVana.Toggles.Idle = 'auto'
run('auto, low MP')
gVana.Toggles.Idle = 'plain'
run('plain, low MP')
player.HPP = 30
run('plain, low HP and MP')
player.IsMoving = true
run('plain, moving')
gVana.Toggles.Idle = 'refresh'
player.IsMoving = false
run('refresh chosen')
return table.concat(out, '\n')
""", str(ADDON).replace('\\', '/'))
print(result)
expect = [
    'auto, low MP: Refresh Hat / nil',
    'plain, low MP: Idle Hat / nil',
    'plain, low HP and MP: Idle Hat / nil',
    'plain, moving: Idle Hat / Speed Shoes',
    'refresh chosen: Refresh Hat / nil',
]
lines = result.split('\n')
bad = [f'{a!r} vs {b!r}' for a, b in zip(lines, expect) if a != b] + (['line count'] if len(lines) != len(expect) else [])
for b in bad:
    print('FAIL ' + b)
print('PASS' if not bad else 'FAILED')
sys.exit(1 if bad else 0)
