local events, messages, snapshot = {}, {}, nil
local id = 123
local function zero() return 0 end
local function no() return false end
function T(data) return setmetatable(data, {__index={append=table.insert}}) end
addon = {}
package.preload.common = function() return {} end
package.preload.json = function()
    return {encode=function(value) snapshot=value; return '{}' end}
end
ashita = {
    events={register=function(event, _, callback) events[event]=callback end},
    fs={create_directory=function() end},
}
local player = setmetatable({
    GetLoginStatus=function() return 2 end,
    GetRank=function() return 10 end,
    GetJobMasterLevel=function() return 50 end,
    GetMasteryJobLevel=function() return 87 end,
    HasSpell=no, HasAbility=no, HasWeaponSkill=no, HasTrait=no, HasKeyItem=no,
}, {__index=function() return zero end})
local party = {
    GetMemberServerId=function() return id end,
    GetMemberName=function() return 'TestCharacter' end,
    GetMemberTargetIndex=zero,
}
local mm = {
    GetPlayer=function() return player end,
    GetParty=function() return party end,
    GetInventory=function() return {GetContainerCountMax=zero} end,
    GetEntity=function() return {} end,
}
AshitaCore = {
    GetMemoryManager=function() return mm end,
    GetInstallPath=function() return '' end,
    GetResourceManager=function() return {GetString=function() return 'SAM' end} end,
}
io.open = function() return {write=function() end, close=function() end} end
print = function(value) table.insert(messages, value) end
dofile('addons/charcapture/charcapture.lua')

local function field(rank, length)
    local p = string.rep('\0', 0x65) .. '\3' .. string.char(rank) .. '\99' .. string.rep('\0', 0x84-0x68)
    return length and p:sub(1,length) or p
end
local function capture(expected)
    local event = {command={args=function() return {'/capture'} end}}
    events.command(event)
    assert(event.blocked)
    assert(snapshot.character.mastery_rank == expected)
    assert(snapshot.character.rank == 10)
    assert(snapshot.jobs.master_levels['12'] == 50)
    assert(snapshot.mastery.level == 87)
    local missing = false
    for _, value in ipairs(snapshot.not_captured) do
        if value:find('Mastery Rank',1,true) then missing = true end
    end
    assert(missing == (expected == nil))
    assert(table.concat(messages):find(expected and ('Mastery Rank ' .. expected) or 'Mastery Rank not captured', 1, true))
    messages = {}
end
capture(nil)
events.packet_in({id=0x01B, data=field(7, 0x68)})
capture(nil)
for _, rank in ipairs({1,7,8,9,10}) do
    events.packet_in({id=0x01B, data=field(rank)})
    capture(rank)
end
for _, rank in ipairs({0,11,255}) do
    events.packet_in({id=0x01B, data=field(8)})
    events.packet_in({id=0x01B, data=field(rank)})
    capture(nil)
end
events.packet_in({id=0x01B, data=field(8)})
id = 456
capture(nil)
events.packet_in({id=0x00A, data=''})
events.packet_in({id=0x01B, data=field(4)})
capture(4)
id = 0
events.packet_in({id=0x01B, data=field(6)})
capture(nil)
