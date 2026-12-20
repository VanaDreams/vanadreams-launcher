"""Pet job regression checks using the shipped profiles and recorded equipment calls."""
from pathlib import Path

from lupa import luajit21

luajit21.LuaRuntime().execute(r"""
local root = ...
local player, pet = {Status='Idle'}, {Status='Engaged', TP=0, HPP=100}
local move, action, buff, worn
gData = {
    GetPlayer=function() return player end, GetPet=function() return pet end,
    GetPetAction=function() return move end, GetAction=function() return action end,
    GetBuffCount=function(name) return name == buff and 1 or 0 end,
    GetActionTarget=function() end,
}
gVana = {Toggles={}}
gVanaInclude = {Default=function() end}
AshitaCore = {GetChatManager=function() return {} end}
gFunc = {EquipSet=function(set) table.insert(worn,set.Head) end, Message=function() end}
local function load(job, sets)
    local weights = dofile(root .. '/jobs/' .. job .. '.lua')
    for i, limit in ipairs({30,60,75,99}) do
        local band = weights.Bands[i]
        assert(band.To == limit and next(band.Tweaks))
    end
    local p = dofile(root .. '/templates/' .. job .. '.lua')
    for name in ('Idle Tp_Default PetTP PetDT PetAtk PetMab PetAcc '..sets):gmatch('%w+') do
        p.Sets[name]={Head=name}
    end
    move, action, buff = nil, nil, nil
    pet.Status, pet.TP, player.Status = 'Engaged', 0, 'Idle'
    local function expect(expected, ability, kind)
        worn = {}
        if ability then
            action={Name=ability, Type=kind}
            p.HandleAbility()
        else p.HandleDefault() end
        local got = table.concat(worn,' ')
        assert(got == expected, job..' expected '..expected..' got '..got)
    end
    return p,expect
end
local p,check = load('PUP','PupTank PupMage PupRanger PupIdle PetRangedWS')
check('Idle PetTP PupTank')
p.HandleCommand({'pup','ranger'})
pet.TP=950
check('Idle PetTP PupRanger PetRangedWS')
move={Name='Armor Shatterer',ActionType='MobSkill'}
check('PetRangedWS')
p.Sets.ArmorShatterer={Head='Custom'}
check('Custom')
move={Name='Fire IV',ActionType='Spell'}
check('PupMage')
move=nil
pet.Status='Idle'
check('Idle PupIdle')
p,check=load('BST','Call Reward ReadyPrecast Charm')
check('Call','Call Beast')
check('Call','Bestial Loyalty')
check('ReadyPrecast','Fireball','Ready')
check('Reward','Reward')
check('Charm','Charm')
move={Name='Fireball'}
check('PetAtk PetMab')
move=nil
check('Idle PetTP')
gVana.Toggles.Pet='dt'
check('Idle PetTP PetDT')
gVana.Toggles.Pet=nil
p,check=load('DRG','Jump HighJump SpiritJump SoulJump Breath')
for _,name in ipairs({'Jump','High Jump','Spirit Jump','Soul Jump'}) do
    check((name:gsub(' ','')),name)
end
move={Name='Healing Breath III'}
check('PetAtk Breath')
move={}
check('PetAtk')
p,check=load('SMN','PetIdle BPWard BPDelay')
check('BPDelay','Predator Claws','Blood Pact: Rage')
buff='Astral Conduit'
check('','Predator Claws','Blood Pact: Rage')
for name,expected in pairs({Hastega='PetAtk BPWard', Sleepga='PetAtk PetAcc',
    Meteorite='PetAtk PetMab',['Predator Claws']='PetAtk'}) do
    move={Name=name}
    check(expected)
end
move=nil
pet.Status='Idle'
check('Idle PetIdle')
""", str(Path(__file__).resolve().parents[1]))
print("Pet job templates and level bands passed")
