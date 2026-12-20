"""VG-11. Exercise the live build loop and chat route with a deterministic clock."""
import golden

golden.SAMPLE_SIZE = 160
golden.build(("WAR99", "WAR", 99, "SAM", 49, "sample", None), golden.load_items())
golden.LAST_RUNTIME.execute("""
local core = require('vg.core')
local data = require('vg.data')
local first = core.LastBuild
assert(data.ItemsLoadMs and data.ItemsLoadMs >= 0)
assert(first.job == 'WAR' and first.pieces == 160 and first.sets > 0 and first.failed == 0)
local cold = data.ItemsLoadMs
-- Eligibility is shared between modes but must be recomputed on the next bag snapshot.
local bags = require('vg.bags')
local canWear, seen, checks = bags.CanWear, {}, 0
bags.CanWear = function(piece, slot, ...)
    seen[piece] = seen[piece] or {}
    assert(not seen[piece][slot], 'repeated slot eligibility check in one build')
    seen[piece][slot] = true
    checks = checks + 1
    return canWear(piece, slot, ...)
end
local now = os.clock()
os.clock = function() now = now + 0.001; return now end
core.Request()
core.Tick()
assert(core.LastBuild == first, 'unfinished build replaced previous measurement')
for i = 1, 2000 do
    now = now + 0.020
    core.Tick()
    if core.LastBuild ~= first then break end
end
local last = core.LastBuild
assert(last ~= first and last.ticks > 1 and last.peak > 0 and last.work >= last.peak)
assert(last.elapsed - last.work >= (last.ticks - 1) * 19.99)
assert(last.sets == first.sets and data.ItemsLoadMs == cold and last.failed == 0)
local perBuild = checks
assert(perBuild > 0)
seen = {}
core.Request()
for i = 1, 2000 do
    core.Tick()
    if core.LastBuild ~= last then break end
end
assert(core.LastBuild ~= last and checks == 2 * perBuild)
last = core.LastBuild
assert(last.failed == 0)
bags.CanWear = canWear
local messages = {}
print = function(text) messages[#messages+1] = text end
local commands = require('vg.commands')
commands.Vg({'perf'})
assert(#messages == 3 and messages[1]:find('items.lua first load', 1, true))
assert(messages[2]:find('160 pieces') and messages[3]:find('peak tick'))
core.Tick()
assert(core.LastBuild == last and data.ItemsLoadMs == cold)
""")
print("VG-11 cold load, queued rebuild timings and read-only /vg perf passed")

# The incremental load must be byte-for-byte equivalent in values and key coverage,
# including nested augment and pet tables. An intervening immediate reader must
# get a complete table, never the half-loaded cache.
golden.LAST_RUNTIME.execute(r"""
local root = ...
local original = dofile(root .. '/data/items.lua')
local function compare(a, b)
    if type(a) ~= 'table' then assert(a == b); return end
    for k,v in pairs(a) do compare(v,b[k]) end
    for k in pairs(b) do assert(a[k] ~= nil) end
end
local function fresh()
    package.loaded['vg.data'] = nil
    return require('vg.data')
end
local data = fresh()
assert(not data.PrepareItems() and not data.ItemsLoadMs)
for i = 1, 200 do if data.PrepareItems() then break end end
assert(data.ItemsLoadMs and data.PrepareItems())
compare(original, data.Items())
local eager = fresh()
assert(not eager.PrepareItems())
local items = eager.Items()
compare(original, items)
assert(eager.PrepareItems() and eager.Items() == items)
""", str(golden.ADDON))
