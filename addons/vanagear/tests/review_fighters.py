"""Exercise real combat callbacks with named gear, including the order of overlays."""
from pathlib import Path
from lupa import luajit21

root = Path(__file__).resolve().parents[1]
luajit21.LuaRuntime().execute(r"""
local root = ...
package.path = root..'/?.lua;'..package.path
AshitaCore = {GetChatManager=function() return {} end, GetInstallPath=function() return root..'/../../' end}
package.loaded['vg.data'] = {}
local plan = require('vg.plan')
local player = {Status='Engaged', TP=2500}
local buffs, action, worn, p
gData = {
    GetPlayer=function() return player end, GetPet=function() end, GetPetAction=function() end,
    GetActionTarget=function() end, GetEnvironment=function() return {} end,
    GetBuffCount=function(b) return buffs[b] and 1 or 0 end, GetAction=function() return action end,
}
gFunc = {EquipSet=function(s) table.insert(worn,s.Body) end, Message=function() end,
         CancelAction=function() table.insert(worn,'cancel') end}
gVanaInclude = {Default=function() end, WsElement=function() end}
local function job(j,stat,a,b,c,d)
    player.MainJob=j
    local data=plan.Job(j)
    for i,lv in ipairs({30,60,75,99}) do
        local mode=(j=='RNG' or j=='COR') and 'Midshot' or 'Tp_Default'
        local weight=plan.Mode(mode,plan.BandTweaks(data,lv)).Stats[stat]
        assert(weight==({a,b,c,d})[i],j..lv..stat..' '..tostring(weight))
    end
    p=assert(loadfile(root..'/templates/'..j..'.lua'))()
    for name in pairs(p.Sets) do p.Sets[name]=nil end
    setmetatable(p.Sets,{__index=function(_,name) return {Body=name} end})
    buffs={}
    gVana={Carries=function() return false end,Toggles={Tp='Default'},Own={}}
end
local function check(event,name,expected)
    action={Name=name,Skill='Dark Magic'}
    worn={}
    p['Handle'..event]()
    local seen=table.concat(worn,' ')
    assert(seen==expected,player.MainJob..' '..event..' got '..seen..' expected '..expected)
end
job('COR','RACC',2,2,2,1.5)
check('Ability','Chaos Roll','Dt PhantomRoll')
check('Ability','Double-Up','Dt PhantomRoll')
check('Ability','Fire Shot','QuickDraw')
check('Ability','Light Shot','QuickDrawAcc')
gVana.Own.FireShot={Head=true}
check('Ability','Fire Shot','QuickDraw FireShot')
buffs={['Triple Shot']=true}
check('Midshot','','Midshot TripleShot')
job('DNC','ACC',1.5,1.5,1.2,0.8)
check('Ability','Box Step','BoxStep')
check('Ability','Curing Waltz III','CuringWaltzIII')
buffs={['Climactic Flourish']=true}
check('Weaponskill','Evisceration','Ws_Default Evisceration Climactic')
job('DRK','DOUBLE_ATTACK',1,1,2,2)
buffs={Souleater=true,['Last Resort']=true}
check('Default','','Idle Tp_Default Souleater LastResort')
check('Midcast','Absorb-STR','Dark AbsorbSTR Absorb')
gVana.Own.AbsorbSTR={Body=true}
check('Midcast','Absorb-STR','Dark AbsorbSTR Absorb AbsorbSTR')
job('MNK','ACC',1,1.5,1.2,0.8)
buffs={Footwork=true}
gVana.Toggles.Tp='Hybrid'
check('Default','','Idle Tp_Hybrid FootworkTP_Hybrid')
job('RNG','STORETP',1,1.5,2,2.5)
buffs={['Velocity Shot']=true,[581]=true}
check('Preshot','','Preshot Velocity_Preshot_FlurryII')
buffs.Barrage=true
check('Midshot','','Midshot TrueShot Velocity Barrage')
job('SAM','STORETP',0,2.5,3,2.2)
buffs={Seigan=true,['Third Eye']=true}
gVana.Toggles.Tp='Acc'
check('Default','','Idle Tp_Acc Seigan_Acc ThirdEye')
gVana.Toggles.Tp='Proc'
check('Default','','Idle Tp_Proc')
job('THF','TRIPLE_ATTACK',0,0,3,3.5)
buffs={['Sneak Attack']=true,['Trick Attack']=true}
check('Weaponskill','Evisceration','Ws_Default Evisceration SneakTrickAttack Evisceration_SATA')
job('WAR','ACC',1,1.5,1,0.6)
check('Ability','Berserk','Berserk')
player.TP=999
check('Weaponskill','Upheaval','cancel')
player.TP=1000
check('Weaponskill','Upheaval','Ws_Default Upheaval')
""",root.as_posix())
print("8 combat jobs, 32 band weights and equipment order passed")
