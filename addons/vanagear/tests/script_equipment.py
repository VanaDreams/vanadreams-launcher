"""Run editable command bodies against simulated confirmed inventory and actions."""
import tempfile
from lupa import luajit21
from ranged_priority import PRELUDE, ADDON

with tempfile.TemporaryDirectory() as tmp:
    lua = luajit21.LuaRuntime(unpack_returned_tuples=True)
    lua.execute(PRELUDE, str(ADDON), tmp + '/')
    lua.execute(r"""
local scripts = require('vg.scripts')
local mine = require('vg.mine')
local commands = require('vg.commands')
local clock = 0
os.clock = function() return clock end
local slots = {Range=3, Ammo=4, Body=6}
local ids = {[3]=1,[4]=2}
local names = {'Earp','Chrono Bullet','Special Bullet','Tunica'}
gData.GetEquipSlot=function(s) return tonumber(s) or slots[s] or 0 end
gData.GetAugment=function() return {} end
gFunc.Disable=function(id) gState.Disabled[id]=true end
gFunc.Enable=function(id) gState.Disabled[id]=false end
gEquip={
 MakeItemTable=function(v) return type(v)=='table' and v or {Name=v} end,
 CheckItemMatch=function(bag,item,v) return names[item.Id]==v.Name and (not v.Bag or v.Bag==bag) end,
}
local inv={
 GetEquippedItem=function(_,slot) return {Index=ids[slot+1] and 256+ids[slot+1] or 0} end,
 GetContainerItem=function(_,bag,index) return {Id=index,Count=1} end,
}
AshitaCore.GetMemoryManager=function() return {GetInventory=function() return inv end} end
AshitaCore.GetResourceManager=function() return {GetItemById=function(_,id) return {Name={names[id]}} end} end
gVana.Who={JobName='COR'}
gVana.Carries=function(n) return n=='Earp' end
gProfile={Sets={Shooting={Ammo='Special Bullet'},Fishing={Body='Tunica'}}}
local path=AshitaCore:GetInstallPath() .. 'COR.lua'
vp.Path=function() return path end
vp.Folder=function() return AshitaCore:GetInstallPath() end
gFileTools={CreateDirectories=function() end}
local f=assert(io.open(path,'w')); f:write('local p={}\nreturn p;'); f:close()
local body=[[lua
local x = 'a;b'
assert(vg.hasItem('Earp') and not vg.hasPet() and not vg.hasBuff(347))
vg.command('/echo ' .. args[1] .. x)]]
assert(mine.Add('custom',mine.Split(body),false))
assert(table.concat(vp.ReadCommands(path).custom,'\n')==body)
assert(not mine.Add('custom',mine.Split('lua\nif then'),false))
commands.Vg({'custom','ok'}); scripts.Tick(); assert(queued[1]=='/echo oka;b')
commands.Vg({'shoot'}); scripts.Tick()
assert(current.Ammo=='Special Bullet' and #queued==1)
ids[4]=3; scripts.Tick(); assert(queued[2]=='/ra <t>')
world.action={ActionType='Ranged'}; scripts.Apply(); world.action=nil; scripts.Tick()
assert(current.Ammo.Name=='Chrono Bullet' and current.Ammo.Bag==1)
ids[4]=2; scripts.Tick(); assert(not scripts.Stop())
gState.Disabled[3]=true
scripts.Run('locktest',{},[[vg.lock('Range','Ammo'); vg.wait(10)]])
scripts.Tick(); assert(gState.Disabled[4]); scripts.Stop()
assert(gState.Disabled[3] and not gState.Disabled[4])
scripts.Run('timeout',{},[[vg.equipSet('Shooting'); vg.waitEquipped(); vg.command('/echo wrong')]])
scripts.Tick(); clock=10; scripts.Tick(); assert(#queued==2 and not scripts.Stop())
for id,key in ipairs(gData.Constants.EquipSlotNames) do slots[key]=id end
commands.Vg({'fish'}); scripts.Tick()
assert(queued[3]=='/vanafish start' and current.Body=='Tunica')
ids[3]=nil; ids[4]=nil; ids[6]=4
commands.Vg({'fishoff'}); scripts.Tick(); assert(queued[4]=='/vanafish stop')
clock=11; scripts.Tick()
assert(current.Range.Name=='Earp' and current.Ammo.Name=='Chrono Bullet' and current.Body=='remove')
ids[3]=1; ids[4]=2; ids[6]=nil; scripts.Tick(); assert(not scripts.Stop())
local use=require('vg.use')
local jug, food, busy
use.Busy=function() return busy end
use.Call=function(ability,name) busy=true; jug=ability .. ':' .. name end
use.Reward=function(name) busy=true; food=name end
commands.Vg({'loyal','Wormy','Broth'}); scripts.Tick(); busy=false; scripts.Tick()
commands.Vg({'reward','eta'}); scripts.Tick(); busy=false; scripts.Tick()
assert(jug=='Bestial Loyalty:Wormy Broth' and food=='eta')
for _,body in pairs(require('vg.default_commands')) do assert(scripts.Compile(body)) end
""")
print('PASS')
