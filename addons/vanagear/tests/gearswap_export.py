"""VG-23. Feed a Windower export through the launcher and save gear in the resulting profile."""
from pathlib import Path
import shutil
import subprocess
import tempfile

from lupa import luajit21

addon = Path(__file__).resolve().parent.parent
with tempfile.TemporaryDirectory() as tmp:
    if shutil.which("pwsh") is None:
        print("pwsh unavailable, testing Lua with a representative imported profile")
        profile = b"""-- imported from GearSwap by the Vanadreams launcher
local profile = {};
local sets = {
    ["exported"] = { Head = "Original", Ring1 = "Ring", Body = "Armor" },
};
profile.Sets = sets;
return profile;
"""
    else:
        profile = subprocess.check_output(["pwsh", "-NoProfile", "-Command", r"""
$ErrorActionPreference = 'Stop'
Add-Type -Path launcher/VanadreamsLauncher/Services/GearSwapImport.cs
$file = 'Demo_PUP.lua'
$job = [Vanadreams.Services.GearSwapImport]::JobOf($file)
$files = [Collections.Generic.KeyValuePair[string,string][]]@(
    [Collections.Generic.KeyValuePair[string,string]]::new($file,
@'
sets.exported = {head="Original",left_ring="Ring",body={name="Armor",augments={"DEX+4"}},}
sets.chilling = {head="Idle"}
sets.fighting = {head="Fight"}
sets.pet = {}
sets.pet.engaged = {head="Automaton"}
sets.quick = {head="Fast"}
sets.heal = {head="Heal"}
function aftercast(spell)
    if player.status == 'Engaged' and pet.isvalid then equip(sets.fighting)
    elseif player.status == 'Idle' and pet.isvalid ~= false then equip(sets.chilling) end
end
function pet_status_change(new, old)
    if pet.isvalid == true and new == 'Engaged' and player.status == 'Idle' then equip(sets.pet.engaged)
    elseif not pet.isvalid and player.status == 'Idle' then equip(sets.chilling) end
end
function precast(spell) equip(sets.quick) end
function midcast(spell)
    if spell.skill == 'Healing Magic' or spell.english == 'Cure' then equip(sets['heal']) end
end
function status_change(new, old) equip(sets.quick) send_command('unsafe') end
'@
    )
)
$data = [Vanadreams.Services.GearSwapImport]::Read('Demo',$job,$files)
[Vanadreams.Services.GearSwapImport]::WriteProfile($data,'2026-12-19')
"""], cwd=addon.parents[1])
        assert b"status_change skipped" in profile and b"unsafe" not in profile
        luajit21.LuaRuntime().execute(r"""
local p = assert(loadstring(...))()
local player, pet, action = {Status='Idle'}, nil, {Name='Cure II', Skill='Healing Magic'}
local worn
gData = { GetPlayer=function() return player end, GetPet=function() return pet end, GetAction=function() return action end }
gFunc = { EquipSet=function(set) worn=set.Head end }
p.HandleDefault(); assert(worn=='Idle')
pet={Status='Engaged'}
p.HandleDefault(); assert(worn=='Automaton')
player.Status='Engaged'
p.HandleDefault(); assert(worn=='Fight')
p.HandlePrecast(); assert(worn=='Fast')
p.HandleMidcast(); assert(worn=='Heal')
p.HandleDefault(); assert(worn=='Fight')
pet=nil
p.Sets.Tp_Default={Head='Built melee'}
p.HandleDefault(); assert(worn=='Built melee')
""", profile)
    source = Path(tmp) / 'Demo_PUP.lua'
    source.write_bytes(profile)
    luajit21.LuaRuntime().execute(r"""
local addon, root, source = ...
package.path = addon .. '/?.lua;' .. package.path
function T(t)
    return setmetatable(t or {}, { __index = { append = function(self, v) self[#self + 1] = v end } })
end
chat = setmetatable({}, { __index = function() return function(s) return s end end })
ashita = { fs = {
    exists = function(p) local f = io.open(p, 'r'); if f then f:close(); return true end return false end,
    create_directory = function(p) os.execute('mkdir "' .. p .. '" 2>nul'); return true end,
} }
AshitaCore = { GetInstallPath = function() return root end }
gSettings = { AddSetEquipScreenOrder = false, AddSetBackups = true }
gData = { Constants = { EquipSlotNames = { 'Main', 'Sub', 'Range', 'Ammo', 'Head', 'Body', 'Hands', 'Legs', 'Feet', 'Neck',
    'Waist', 'Ear1', 'Ear2', 'Ring1', 'Ring2', 'Back' } },
    GetEquipment = function() return {Head={Name='New'}, Main={Name='Weapon'}} end }
gFunc = { Error = error }
gState = { PlayerName = 'Demo', PlayerId = 1 }
gFileTools = require('lac.filetools')
gVana = { Who = { JobName = 'PUP' }, Sets = {}, Built = {}, Prefs = { Weapons = false, Underlay = {} } }
local vp = require('vg.profile')
local path = assert(vp.Ensure('PUP', source))
gProfile = {FilePath=path}
local function refresh() gVana.FileSets = assert(vp.ReadSets(path)) end
package.loaded['vg.core'] = { ApplyOwn = refresh }
require('vg.context').core = package.loaded['vg.core']
refresh()
local gs = require('vg.commands').Gs
local original = gVana.FileSets.exported
assert(original.Head == 'Original' and original.Ring1 == 'Ring' and original.Body == 'Armor')
gs({'export','Pet','Idle'})
assert(gVana.FileSets.PetIdle.Head == 'New' and not gVana.FileSets.PetIdle.Main)
assert(gVana.FileSets.exported.Head == 'Original')
gVana.Prefs.Weapons = true
gs({'export'})
assert(gVana.FileSets.exported.Main == 'Weapon' and gVana.FileSets.exported.Head == 'New')
local function verifyReload()
    local active = assert(loadfile(path))()
    assert(active.Sets.PetIdle.Head == 'New')
    if active.HandleDefault then
        local pet, head = {Status='Engaged'}, nil
        gData.GetPlayer = function() return {Status='Idle'} end
        gData.GetPet = function() return pet end
        gFunc.EquipSet = function(set) head = set.Head end
        active.HandleDefault()
        assert(head == 'Automaton', 'export lost automaton rule')
        pet = nil
        active.HandleDefault()
        assert(head == 'Idle', 'no-pet idle after reload')
    end
    return active.Sets.exported
end
assert(verifyReload().Main == 'Weapon')
assert(vp.Undo(path, 'exported'))
assert(verifyReload().Head == 'Original')
refresh()
assert(gVana.FileSets.exported.Head == 'Original')
vp.SaveSet = function() return false end
assert(not require('vg.mine').SaveSet('Fail'))
""", str(addon), tmp + '\\', str(source))
print("GearSwap import and /gs export passed")
