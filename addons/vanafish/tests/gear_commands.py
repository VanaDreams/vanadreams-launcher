"""Exercise released /vg fish and fishoff across independent addon Lua states."""
import sys
import tempfile
from lupa import luajit21
from auto_swap import ADDON, script

sys.path.insert(0, str(ADDON.parent / 'vanagear' / 'tests'))
from ranged_priority import PRELUDE

def setup(occupied=None, wrong=None):
    lua = luajit21.LuaRuntime(unpack_returned_tuples=True)
    events, queued, packets, advance = lua.execute(script, str(ADDON), occupied, True, wrong)
    def send(line):
        events.command(lua.table_from({'command': line}))
    return events, queued, packets, advance, send


def integration(tmp):
    events, queued, packets, advance, send = setup()
    vg = luajit21.LuaRuntime(unpack_returned_tuples=True)
    vg.execute(PRELUDE, str(ADDON.parent / 'vanagear'), tmp + '/')
    vg.execute("""
clock=0
os.clock=function() return clock end
commands=require('vg.commands')
scripts=require('vg.scripts')
local slots={}
for i,k in ipairs(gData.Constants.EquipSlotNames) do slots[k]=i end
gData.GetEquipSlot=function(k) return slots[k] or 0 end
gData.GetAugment=function() return {} end
gProfile={Sets={Fishing={Body='Tunica'}}}
gVana.Who={JobName='WAR'}
local inv={
    GetEquippedItem=function(_,i) return {Index=i==5 and 257 or 0} end,
    GetContainerItem=function() return {Id=1,Count=1} end,
}
AshitaCore.GetMemoryManager=function() return {GetInventory=function() return inv end} end
AshitaCore.GetResourceManager=function() return {GetItemById=function() return {Name={'Old Armor'}} end} end
gEquip={
    MakeItemTable=function(v) return type(v)=='table' and v or {Name=v} end,
    CheckItemMatch=function(_,item,v) return item.Id==1 and v.Name=='Old Armor' end,
}
""")
    send('/vanafish start')
    send('/vanafish start')
    advance(0.8)
    events.d3d_present()
    assert len(packets)==0 and len(queued)==1 and queued[1]=='/vg fish'
    send(queued[1])
    vg.execute("commands.Vg({'fish'}); scripts.Tick(); assert(current.Body=='Tunica')")
    assert vg.globals().queued[1]=='/vanafish start'
    send(vg.globals().queued[1])
    send('/vanafish start')
    advance(1.5)
    events.d3d_present()
    assert len(packets)==2 and len(queued)==1
    send('/vanafish stop')
    assert queued[2]=='/vg fishoff'
    send(queued[2])
    vg.execute("commands.Vg({'fishoff'}); scripts.Tick()")
    assert vg.globals().queued[2]=='/vanafish stop'
    send(vg.globals().queued[2])
    vg.execute("clock=1; scripts.Tick(); assert(current.Body.Name=='Old Armor' and not require('vg.use').Worn())")
    advance(3)
    events.d3d_present()
    assert len(queued)==2


with tempfile.TemporaryDirectory() as tmp:
    integration(tmp)
for slot, item in [(2,22164),(3,21296),(2,501),(3,502),(3,503),(2,1002),(3,1001)]:
    events, q, packets, advance, send = setup(slot,item)
    send('/vanafish start')
    events.d3d_present()
    assert len(q)==len(packets)==0
# Confirm the real cast command waits until the handoff and gear settling delay.
events, q, packets, advance, send = setup('ready')
send('/vanafish start')
send(q[1])
send('/vanafish start')
events.d3d_present()
assert len(q)==1
advance(0.6)
events.d3d_present()
assert q[2]=='/fish' and len(packets)==0
send('/vanafish stop')
assert q[3]=='/vg fishoff'
for reason in ('tell','zone','unload'):
    events, q, packets, advance, send = setup()
    send('/vanafish start')
    send(q[1])
    send('/vanafish start')
    if reason=='tell':
        events.text_in({'message':'hello','mode':4})
    elif reason=='zone':
        events.packet_in({'id':11})
    else:
        events.unload()
    assert q[2]=='/vg fishoff', reason
    send('/vanafish stop')
    advance(3)
    events.d3d_present()
    assert len(q)==2
events, q, packets, advance, send = setup()
send('/vg fish')
send('/vanafish start')
send('/vg fishoff')
send('/vanafish stop')
assert len(q)==0
events, q, packets, advance, send = setup()
send('/vanafish gear off')
send('/vanafish start')
events.d3d_present()
send('/vanafish stop')
assert len(q)==0 and len(packets)==2
events, q, packets, advance, send = setup()
send('/vanafish start')
advance(6)
events.d3d_present()
assert len(packets)==0 and len(q)==1
send('/vanafish gear off')
send('/vanafish start')
events.d3d_present()
assert len(packets)==2
# Stop before the start callback arrives. Its late arrival must not restart fishing.
events, q, packets, advance, send = setup()
send('/vanafish start')
send(q[1])
send('/vanafish stop')
send('/vanafish start')
assert q[2]=='/vg fishoff'
advance(1.1)
events.d3d_present()
assert q[3]=='/vg fishoff' and len(packets)==0
send('/vg fishoff')
send('/vanafish stop')
advance(3)
events.d3d_present()
assert len(q)==3 and len(packets)==0
print('PASS: VanaGear callbacks, gear restoration, checks and standalone mode')
