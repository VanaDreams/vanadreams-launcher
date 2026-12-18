"""Exercise VanaGear 0.2.9's edited Lua and the matching server Lua without FFXI.

Set VANAGEAR_SERVER_ROOT to the matching server merge-branch worktree.
"""
import ast
import os
from pathlib import Path
from tempfile import TemporaryDirectory

from lupa import luajit21

fixture = Path(__file__).with_name('trusts.py')
server = Path(os.environ['VANAGEAR_SERVER_ROOT'])
tree = ast.parse(fixture.read_text(encoding='utf-8'))
code = next(n.args[0].value for n in ast.walk(tree)
            if isinstance(n, ast.Call) and isinstance(n.func, ast.Attribute) and n.func.attr == 'execute')
code = code.split("local trusts = require('vg.trusts')")[0]
lua = luajit21.LuaRuntime()
g = lua.globals()
g.gearCommand = (server / 'scripts/commands/trustgear.lua').read_text()
g.useCommand = (server / 'scripts/commands/trustuse.lua').read_text()
g.useModule = (server / 'modules/vanadreams/lua/trust_use.lua').read_text()
spawn = (server / 'scripts/globals/trust.lua').read_text().split('xi.trust.spawn = ')[1].split('\n-- Exponent')[0]
g.spawnLua = 'local function applyFuchsiaBoost() end\nxi.trust.spawn = ' + spawn

with TemporaryDirectory() as tmp:
    result = lua.execute(code + r"""
ashita.fs.create_directory=function() return true end
local trusts = require('vg.trusts')
local original = members[1].id
members[3] = nil
os.clock = (function() local c=0; return function() c=c+2; return c end end)()
local db, off, replies = {}, {}, {}
xi={trust={},slot={},objType={TRUST=9},msg={channel={SYSTEM_3=1}}}
for n,key in ipairs(gData.Constants.EquipSlotNames) do
    if key=='Range' then key='Ranged' end
    xi.slot[key:upper()]=n-1
end
local trust, p = {}, {}
function p:getID() return 1000 end
function p:getPartyWithTrusts() return {trust} end
function p:getCharVar(k) return db[k] or 0 end
function p:setCharVar(k,v) db[k]=v end
function p:getCharVarsWithPrefix(prefix)
    local found={}
    for k,v in pairs(db) do if k:sub(1,#prefix)==prefix then found[k]=v end end
    return found
end
function p:printToPlayer(msg)
    replies[#replies+1]=msg
    trusts.TextIn({message=msg})
end
function p:getEminenceProgress() return false end
function p:spawnTrust() off={}; return trust end
function trust:getID() return members[1].id end
function trust:getTrustID() return 918 end
function trust:getObjType() return 9 end
function trust:getMaster() return p end
function trust:getName() return 'Excenmille' end
function trust:getPacketName() return 'Excenmille' end
function trust:getMainJob() return 7 end
function trust:getSubJob() return 1 end
function trust:getMainLvl() return 99 end
function trust:applyTrustGear() return {count=1} end
function trust:getTrustActions() return {{name='savage_blade',kind='weaponskill'},{name='sentinel',kind='ability'}} end
function trust:getDisabledTrustActions() local a={} for k in pairs(off) do a[#a+1]=k end return a end
function trust:clearDisabledTrustActions() off={} end
function trust:setTrustActionDisabled(k,v) off[k]=v and true or nil end
assert(loadstring(spawnLua))()
assert(loadstring(useModule))()
local gear=assert(loadstring(gearCommand))()
local use=assert(loadstring(useCommand))()
local spell={getID=function() return 918 end}
local function deliver(line)
    local cmd, args=line:match('!(trust%w+) (.*)')
    if cmd=='trustgear' then gear.onTrigger(p,args)
    elseif cmd=='trustuse' then use.onTrigger(p,args) end
end
local function drain(transmit)
    local seen={}
    for _=1,120 do
        trusts.Tick()
        local a=sent; sent={}
        for _, line in ipairs(a) do
            seen[#seen+1]=line
            if transmit then deliver(line) end
        end
    end
    return table.concat(seen,'\n'),seen
end
local function info()
    gear.onTrigger(p,tostring(members[1].id)..' info')
    use.onTrigger(p,tostring(members[1].id)..' info')
end
local function move(id)
    members[1].id=id
    xi.trust.spawn(p,spell)
    trusts.PartyChanged()
    info()
    return trusts.Called()[1]
end
local ws, ja={Name='savage_blade'}, {Name='sentinel'}
local t=move(original)
local first=drain(true)
assert(first:find('@918:') and db['[TrustGear]918_engaged_4']==106)
assert(not drain(true):find('@918:'))

-- Change one gear slot and two switches, then lose the old summon before the server processes them.
trusts.SetSlot(t,'Engaged','Head','Strong Helm')
trusts.SetOff(t,ws,true)
trusts.SetOff(t,ja,true)
local lost, lines=drain(false)
assert(lost:find('engaged') and lost:find('off savageblade') and lost:find('off sentinel'))
assert(db['[TrustGear]918_engaged_4']==106 and not db['[TrustUse]918_savageblade'])
assert(not drain(false):find('@918:')) -- no infinite retry on the same summon
t=move(original+1)
for _, line in ipairs(lines) do deliver(line) end
assert(db['[TrustGear]918_engaged_4']==106 and not db['[TrustUse]918_savageblade'])
local retry=drain(true)
assert(retry:find('engaged') and retry:find('off savageblade') and retry:find('off sentinel'))
assert(db['[TrustGear]918_engaged_4']==107 and off.savageblade and off.sentinel)
assert(not drain(true):find('@918:'))
t=move(original+2)
assert(trusts.IsOff(t,ws) and trusts.IsOff(t,ja))
assert(not drain(true):find('@918:'))

-- A hot reload still restores settings, including eligible keys not yet visible in this stance.
db['[TrustUse]918_laterstance']=1
db['[TrustUse]9189_savageblade']=1
assert(loadstring(spawnLua))()
t=move(original+3)
assert(off.savageblade and off.sentinel and off.laterstance)
assert(not drain(true):find('@918:'))

-- Mismatched permanent spell IDs never write to the new occupant of a reused entity number.
local responseCount=#replies
use.onTrigger(p, members[1].id .. ' @919:123 on savageblade')
local invalid = string.rep(' 0',16)
gear.onTrigger(p, members[1].id .. ' @919:123 engaged' .. invalid)
assert(off.savageblade and db['[TrustGear]918_engaged_4']==107 and #replies==responseCount)
-- A manual/legacy command still works.
use.onTrigger(p, 'Excenmille on savageblade')
assert(not off.savageblade and db['[TrustUse]918_savageblade']==0)

-- An in-flight ON/OFF change survives reloading the addon, using the existing cache file.
trusts.SetOff(t,ja,false)
package.loaded['vg.trusts']=nil
trusts=require('vg.trusts')
t=move(original+4)
assert(not trusts.IsOff(t,ja))
assert(drain(true):find('on sentinel'))
assert(not off.sentinel and db['[TrustUse]918_sentinel']==0)
assert(not drain(true):find('@918:'))
-- Failed summon doesn't attempt to apply settings to somebody else's existing Trust.
local oldSpawn=p.spawnTrust
p.spawnTrust=function() return nil end
assert(xi.trust.spawn(p,spell)==0)
p.spawnTrust=oldSpawn
return 'PASS: receipts, dismiss/resummon, stale IDs, retries, written gear, addon and server reload, legacy commands'
""", str(fixture.parent.parent.resolve()), tmp)
    print(result)
