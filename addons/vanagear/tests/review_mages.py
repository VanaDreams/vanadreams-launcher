"""Exercise real mage handlers with synthetic inventory, actions and effects."""
from pathlib import Path

from lupa import luajit21

luajit21.LuaRuntime().execute(r"""
local root = ...
package.path = root .. '/?.lua;' .. package.path
package.loaded['vg.data'] = {}
local action, buffs, profile, worn
local player = { Name='Demo', Status='Engaged', MPP=100 }
gVanaInclude = { Default=function() end }
gVana = { Toggles={Burst=true}, Own={} }
gData = {
    GetAction=function() return action end,
    GetEnvironment=function() return {WeatherElement='Fire'} end,
    GetActionTarget=function() return player end,
    GetBuffCount=function(b) return buffs[b] or 0 end,
    GetPlayer=function() return player end,
    GetPet=function() end, GetPetAction=function() end,
}
gFunc = { EquipSet=function(s) worn[s.Body]=true end }
local function loadJob(job)
    profile = dofile(root..'/templates/'..job..'.lua')
    for k in pairs(profile.Sets) do profile.Sets[k]=nil end
    setmetatable(profile.Sets,{__index=function(_,k) return {Body=k} end})
end
local function cast(name,skill,buff,expected,absent)
    action = {Name=name,Skill=skill,Element='Fire'}
    buffs = {[buff]=1}
    worn = {}
    profile.HandleMidcast()
    assert(worn[expected], name..' missing '..expected)
    if absent then assert(not worn[absent],name..' wrongly equipped '..absent) end
end
loadJob('BLM')
cast('Fire IV','Elemental Magic','','Burst')
loadJob('BLU')
cast('White Wind','Blue Magic','','WhiteWind')
cast('Head Butt','Blue Magic','Chain Affinity','ChainAffinity')
cast('Cocoon','Blue Magic','Diffusion','Diffusion')
cast('Diamondhide','Blue Magic','Diffusion','Diffusion')
cast('Head Butt','Blue Magic','Diffusion','BlueDebuff','Diffusion')
cast('White Wind','Blue Magic','Diffusion','WhiteWind','Diffusion')
cast('Occultation','Blue Magic','Diffusion','Diffusion')
cast('Restoral','Blue Magic','Diffusion','BlueBuff','Diffusion')
loadJob('GEO')
cast('Indi-Fury','Geomancy','','Indi')
cast('Geo-Fury','Geomancy','','Geomancy')
loadJob('RDM')
cast('Haste','Enhancing Magic','Composure','Composure')
cast('Slow','Enfeebling Magic','Saboteur','Saboteur')
loadJob('SCH')
cast('Fire IV','Elemental Magic','Klimaform','Klimaform')
cast('Cure III','Healing Magic','Rapture','Stratagem')
loadJob('WHM')
cast('Cure IV','Healing Magic','Afflatus Solace','Cure_Solace')
worn={}
profile.HandleDefault()
assert(worn.Tp_Default)
cast('Cura','Healing Magic','Afflatus Misery','Misery')
cast('Cura III','Healing Magic','Afflatus Misery','Misery')
cast('Curaga III','Healing Magic','Afflatus Misery','Cure','Misery')
""", Path(__file__).resolve().parents[1].as_posix())
print('Mage profile routing passed')
