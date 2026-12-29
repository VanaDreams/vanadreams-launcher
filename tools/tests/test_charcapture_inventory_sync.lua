-- Standalone mocked-Ashita regression. Run:
-- lua tools/tests/test_charcapture_inventory_sync.lua addons/charcapture/charcapture.lua
local source = arg[1] or 'addons/charcapture/charcapture.lua'
local real_print = print
local now, owner, status, writes, snapshot, messages, handlers = 100, 1001, 2, 0, nil, {}, {}
local slots, counts, capacities = {}, {}, {}
local function reset_bags()
    slots, counts, capacities = {}, {}, {}
    for c = 0, 16 do slots[c], counts[c], capacities[c] = {}, 0, 80 end
    for c = 13, 16 do capacities[c] = 0 end
    slots[0][0] = {Id=65535, Count=1234, Flags=0, Price=0, Extra=''}
end
local function put(c, slot, id, extra)
    slots[c][slot] = {Id=id, Count=1, Flags=0, Price=0, Extra=extra or string.rep('\0',24)}
end
local function eq(a,b,reason) assert(a == b, reason .. ': expected ' .. tostring(b) .. ', got ' .. tostring(a)) end
local function append(t,x) t[#t+1] = x end
T = setmetatable({}, {__call=function(_,t) return setmetatable(t,{__index={append=append}}) end})
bit = {band=function(a,b) local v,s=0,1; while a>0 and b>0 do if a%2==1 and b%2==1 then v=v+s end; a,b,s=math.floor(a/2),math.floor(b/2),s*2 end; return v end,
    lshift=function(a,b) return a*2^b end, rshift=function(a,b) return math.floor(a/2^b) end}
struct = {unpack=function(fmt,data,offset)
    if fmt == '<I' then local a,b,c,d=data:byte(offset,offset+3); return a+b*256+c*65536+d*16777216 end
    error('unexpected packet decoding: '..fmt)
end}
package.preload.common = function() return true end
package.preload.json = function() return {encode=function(s) snapshot=s; return '{}' end} end
addon = {}
local function defaults(t) return setmetatable(t,{__index=function() return function() return 0 end end}) end
local player = defaults({GetLoginStatus=function() return status end,GetMainJob=function() return 1 end,GetMainJobLevel=function() return 99 end,
    GetSubJob=function() return 0 end,GetSubJobLevel=function() return 0 end,
    GetCombatSkill=function() return nil end,GetCraftSkill=function() return nil end})
for _,k in ipairs({'HasSpell','HasAbility','HasWeaponSkill','HasTrait','HasKeyItem'}) do player[k]=function() return false end end
local inv = {GetContainerCountMax=function(_,c) return capacities[c] end, GetContainerCount=function(_,c) return counts[c] end,
    GetContainerItem=function(_,c,i) return slots[c][i] or {Id=0,Count=0} end,GetEquippedItem=function() return {Index=0} end}
local party = {GetMemberServerId=function() return owner end,GetMemberTargetIndex=function() return 1 end,GetMemberName=function() return 'Example' end}
local mm = {GetPlayer=function() return player end,GetInventory=function() return inv end,GetParty=function() return party end,GetEntity=function() return defaults({}) end}
AshitaCore = {GetMemoryManager=function() return mm end,GetInstallPath=function() return 'mock/' end,
    GetConfigurationManager=function() return {GetString=function() return '' end} end,GetResourceManager=function() return {GetString=function() return 'WAR' end} end}
ashita = {events={register=function(kind,name,fn) handlers[kind]=fn end},fs={create_directory=function() end}}
os.time=function() return now end
os.date=function() return '2026-12-29T00:00:00Z' end
io.open=function() return {write=function() writes=writes+1 end,close=function() end} end
print=function(msg) messages[#messages+1]=msg end
function string:args() local t={}; for word in self:gmatch('%S+') do t[#t+1]=word end; return t end
local function cmd(s) handlers.command({command=s or '/capture'}) end
local function tick(seconds) now=now+(seconds or 0); handlers.d3d_present() end
local function packet(id,data,blocked) handlers.packet_in({id=id,data=data or '',blocked=blocked}) end
local function zone(id)
    packet(0x00A,string.rep('\0',4)..string.char(id%256,math.floor(id/256)%256,math.floor(id/65536)%256,math.floor(id/16777216)%256))
end
local function finish(flag,bag,mask,blocked)
    mask=mask or (flag==1 and 8191 or 0)
    packet(0x01D,string.rep('\0',4)..string.char(flag,bag,0,0,mask%256,math.floor(mask/256)%256,math.floor(mask/65536)%256,0),blocked)
end
reset_bags()
assert(loadfile(source))()
-- 1: loading after login, no observed completion: wait rather than save.
cmd(); tick(5); eq(writes,0,'late-load guard')
-- 2: a single bag finish or truncated/blocked global packet is not enough.
zone(owner); put(0,1,100); counts[0]=1
put(6,1,601,'augments'); counts[6]=2
finish(0,6,2^6); tick(3); eq(writes,0,'per-bag finish cannot trigger save')
packet(0x01D,string.rep('\0',5)); finish(1,18,0,true); tick(3); eq(writes,0,'malformed or blocked packet cannot finish')
-- 3: even after global completion, wait while the final bag is incomplete.
finish(1,18,1); tick(2); eq(writes,0,'global completion without the other bag flags cannot save')
finish(1,18); tick(1); eq(writes,0,'quiet interval')
tick(1); eq(writes,0,'occupied count mismatch')
-- 4: delayed packets hydrate the bag. Zero capacity locked gear is retained;
-- the rest of the disabled empty wardrobes are explicitly not confirmed empty.
put(6,80,680); put(13,80,1380); capacities[13]=0; counts[13]=0
packet(0x020); tick(1); eq(writes,0,'late packet restarts quiet interval')
tick(1); eq(writes,1,'automatically completes')
eq(#snapshot.inventory['6'],2,'sack recovered')
eq(snapshot.inventory['6'][1].extra,'6175676d656e7473','augments unchanged')
eq(snapshot.inventory['6'][2].slot,80,'last slot included')
eq(snapshot.inventory['13'][1].id,1380,'locked wardrobe preserved')
eq(snapshot.inventory_sync.containers['6'].completion_seen,true,'bag finish tracked')
eq(snapshot.inventory_sync.containers['14'].state,'unavailable','locked empty states explicit')
-- 5: immediate re-capture with already observed sync works without opening bags.
cmd(); tick(0); eq(writes,2,'completed inventory reused')
-- 6: zoning invalidates completion, even on the same character.
packet(0x00B); cmd(); finish(1,18); tick(3); eq(writes,2,'late old-zone completion ignored')
zone(owner); tick(3); eq(writes,2,'new zone waits')
finish(1,18); tick(2); eq(writes,3,'new zone completion')
-- 7: timeout leaves prior file intact.
zone(owner); cmd(); tick(120); eq(writes,3,'timeout preserves file')
finish(1,18); tick(3); eq(writes,3,'timed-out request not resurrected')
-- 8: switching character cancels queued capture; never use previous owner data.
zone(owner); cmd(); owner=2002; zone(owner); finish(1,18); tick(3); eq(writes,3,'character change cancelled')
cmd(); tick(0); eq(writes,4,'new owner can capture')
eq(snapshot.character.server_id,owner,'new owner identity')
-- 9: manual cancel.
zone(owner); cmd(); cmd('/capture cancel'); finish(1,18); tick(3); eq(writes,4,'cancel preserves snapshot')
-- 10: a zero inventory capacity is not a legitimate empty bag.
zone(owner); capacities[0]=0; cmd(); finish(1,18); tick(2); eq(writes,4,'zero inventory cannot overwrite')
capacities[0]=80; tick(1); eq(writes,5,'inventory resolved')
real_print('PASS: 10 CharCapture inventory synchronization scenarios')
