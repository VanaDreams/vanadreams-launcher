"""Exercise generated Unity bonuses through the real VanaGear scorer off-game."""
from pathlib import Path

from lupa import luajit21

addon = Path(__file__).resolve().parent.parent
lua = luajit21.LuaRuntime()
lua.execute(r"""
local root = ...
package.path = root .. '/?.lua;' .. package.path
bit = require('bit')
function T(t) return t end
package.preload['lac.encoding'] = function() return {} end
AshitaCore = { GetInstallPath = function() return '' end }
package.loaded['vg.i18n'] = { Chat = function(c) return c end }
local original = loadfile
loadfile = function(path) return original(root .. '/data/' .. path:match('[%w_]+%.lua$')) end
local data = require('vg.data')
local items, unity = data.Items(), data.UnityRank()
local score = require('vg.score')
local mode = score.Compile({
    Stats = { STORETP = 2.2, ATT = 0.6, TRIPLE_ATTACK = 1, HASTE_GEAR = 1.5, MATT = 1, ENMITY = 1 },
    Pet = { MATT = 1 },
})
mode.Who = { Job = 12, Level = 99 }
local function vec(id, petTypes, aug)
    return score.Vector({ Id = id, Server = items[id], Aug = aug }, 11, mode, petTypes)
end
for _, id in ipairs({28412, 28413}) do
    assert(vec(id).m73 == (items[id].mods[73] or 0) + 5, 'Kentarch must count Store TP once')
end
for _, id in ipairs({28427, 28428}) do
    local v = vec(id, nil, {mods = {[23]=2}})
    assert(v.m23 == (items[id].mods[23] or 0) + 17, 'Sailfi must add Unity Attack and augment')
    assert(v.m384 == items[id].mods[384] and v.m302 == items[id].mods[302], 'Sailfi base stats changed')
end
assert(vec(28411).m73 == 4 and unity[28411] == nil, 'Yemaya must be unchanged')
assert(vec(10770).m27 == (items[10770].mods[27] or 0) - 5, 'Preserve negative Unity modifiers')
local avatarItem = 26887
assert(vec(avatarItem, data.PetTypes.SMN).p28 == 30, 'Avatar MATT must count once')
assert(vec(avatarItem, data.PetTypes.PUP).p28 == nil, 'Automaton must not get avatar MATT')
assert((vec(avatarItem).m28 or 0) == ((items[avatarItem].mods or {})[28] or 0),
    'Player must not get avatar MATT')
assert(vec(avatarItem, data.PetTypes.DRG).p28 == nil, 'Wyvern must not get avatar MATT')
local count, bonuses = 0, 0
for id, entry in pairs(unity) do
    assert(items[id], 'Missing item '..id)
    count = count + 1
    for _, mods in pairs(entry) do
        for mod in pairs(mods) do
            bonuses = bonuses + 1
            mode.w['m'..mod] = 1
            mode.w['p'..mod] = 1
        end
    end
    local with = vec(id, data.PetTypes.SMN)
    unity[id] = nil
    local without = vec(id, data.PetTypes.SMN)
    unity[id] = entry
    for channel, mods in pairs(entry) do
        for mod, value in pairs(mods) do
            local k = (channel == 'avatar' and 'p' or 'm') .. mod
            assert(with[k] - (without[k] or 0) == value, 'Unity delta '..id..' '..k)
        end
    end
end
assert(count == 217 and bonuses == 219)
""", addon.as_posix())
print("PASS: Kentarch, Sailfi, Yemaya, negative Unity stats and avatar-only scoring")
