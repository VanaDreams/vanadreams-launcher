r"""Golden sets: the gear VanaGear builds for fixed characters, compared with saved copies (Seeder VG-6).

    python addons/vanagear/tests/golden.py            # check: fails and prints a diff if any pick changed
    python addons/vanagear/tests/golden.py --update   # accept the current picks as the new golden files

Each fixture is a job, level, support job and a bag of gear. The bag is either a named list (Ferrin's
BST gear, as in run.py) or a fixed sample of every item in data/items.lua the job can wear at its
level, so a change to scoring, the job weights, plan.lua or the item data shows up here as a short,
readable diff of which piece each set picks. Run it before and after a change; if the diff is what
you meant, run --update and commit the golden files with the change.

The golden files are in tests/golden/<fixture>.txt. They hold the picks only, not the scores: a
score is a float sum taken in Lua's table order, so its last digit can differ from run to run. Also prints how long each build took (VG-11 baseline).
"""
import difflib
import re
import sys
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import portable  # noqa: E402,F401
from lupa import luajit21  # noqa: E402

ADDON = HERE.parent
GOLDEN = HERE / 'golden'

JOBS = ['WAR', 'MNK', 'WHM', 'BLM', 'RDM', 'THF', 'PLD', 'DRK', 'BST', 'BRD', 'RNG', 'SAM', 'NIN', 'DRG', 'SMN',
        'BLU', 'COR', 'PUP', 'DNC', 'SCH', 'GEO', 'RUN']

BST_GEAR = """Kumbhakarna|Hunahpu|Nyame Helm|Nyame Mail|Nyame Gauntlets|Nyame Flanchard|Nyame Sollerets|Sanctity Necklace
Kuku Stone|Suppanomimi|Eabani Earring|Keen Ring|Varar Ring|Atheling Mantle|Desultor Tassets|Sprinter's Shoes
Warp Ring|Capacity Ring|Pastoralist's Mantle|Ferine Necklace|Incarnation Sash|Artio's Mantle|Ankusa Gloves +2
Demonry Core|Taeon Tabard|Taeon Tights|Totemic Helm +1|Totemic Jackcoat +1|Totemic Trousers +1|Totemic Gaiters +1
Totemic Gloves +1|Crudelis Belt|Angel's Ring|Dynamic Belt|Moonshade Earring|Spiral Ring|Snow Belt|Flame Belt
Empress Band|Echad Ring|Facility Ring|Vocation Ring|Tavnazian Ring|Charmer's Merlin"""

# name, main job, level, support job, support level, gear ('sample' or a named list), weapons to hold
FIXTURES = [
    ('bst99_dnc49', 'BST', 99, 'DNC', 49, BST_GEAR, ['Kumbhakarna', 'Hunahpu']),
    ('war99_sam49', 'WAR', 99, 'SAM', 49, 'sample', None),
    ('pld99_run49', 'PLD', 99, 'RUN', 49, 'sample', None),
    ('whm75_blm37', 'WHM', 75, 'BLM', 37, 'sample', None),
    ('nin60_war30', 'NIN', 60, 'WAR', 30, 'sample', None),
    ('thf30_war15', 'THF', 30, 'WAR', 15, 'sample', None),
    ('brd99_whm49', 'BRD', 99, 'WHM', 49, 'sample', None),
    ('pup99_dnc49', 'PUP', 99, 'DNC', 49, 'sample', None),
    ('cor99_nin49', 'COR', 99, 'NIN', 49, 'sample', None),
]
# One fixed bag sample per remaining job, covering every job template in the planner.
for job, sub in [('BLM', 'RDM'), ('BLU', 'NIN'), ('DNC', 'WAR'), ('DRG', 'SAM'), ('DRK', 'SAM'),
                 ('GEO', 'WHM'), ('MNK', 'WAR'), ('NIN', 'DNC'), ('PLD', 'WAR'), ('RDM', 'NIN'),
                 ('RNG', 'SAM'), ('RUN', 'NIN'), ('SAM', 'WAR'), ('SCH', 'RDM'), ('SMN', 'WHM'),
                 ('THF', 'DNC'), ('WHM', 'SCH')]:
    FIXTURES.append((f'{job.lower()}99_{sub.lower()}49', job, 99, sub, 49, 'sample', None))
# sets that must be built: a missing one fails even after --update, so a regression that drops a set
# (an empty stat list in the data, a gate that is too strict) can't be accepted as the new golden
EXPECT = {
    'bst99_dnc49': ['Idle', 'Dt', 'Tp_Default', 'Ruinator', 'Decimation', 'Cloudsplitter', 'PrimalRend',
                    'PetTP', 'PetDT', 'PetAtk', 'PetMab', 'PetAcc', 'Reward', 'Charm', 'Call'],
    # a bard's songs: buff songs, the ones that must land, the precast, and a few of the kinds
    'brd99_whm49': ['Idle', 'Dt', 'Song', 'SongDebuff', 'Song_Precast', 'March', 'Ballad', 'Elegy', 'Lullaby', 'Finale'],
    'pup99_dnc49': ['PetTP', 'PetDT', 'PetAtk', 'PetRangedWS', 'PupIdle', 'PupTank', 'PupMelee', 'PupRanger', 'PupMage'],
    'cor99_nin49': ['PhantomRoll', 'QuickDraw', 'QuickDrawAcc', 'Preshot', 'Midshot', 'TripleShot', 'ChaosRoll', 'DoubleUp'],
}
JOB_EXPECT = {
    'BLM': ['Nuke', 'NukeACC', 'Burst', 'Macc', 'Dark'],
    'BLU': ['BluePhysical', 'BlueMagical', 'Burst', 'Tp_Default'],
    'DNC': ['Tp_Default', 'Tp_Acc', 'TH'],
    'DRG': ['PetTP', 'PetDT', 'PetAtk', 'PetMab'],
    'DRK': ['Dark', 'Nuke', 'Enfeebling', 'Tp_Default'],
    'GEO': ['Geomancy', 'PetDT', 'Nuke', 'Cure'],
    'MNK': ['Tp_Default', 'Tp_Acc', 'Ws_Default'],
    'NIN': ['Macc', 'Burst', 'Precast', 'Tp_Default'],
    'PLD': ['Enmity', 'SpellInterrupt', 'Cure', 'Tp_Default'],
    'RDM': ['Nuke', 'Macc', 'Cure', 'Enhancing', 'Tp_Default'],
    'RNG': ['Preshot', 'Midshot', 'Tp_Default', 'TH'],
    'RUN': ['Enmity', 'SpellInterrupt', 'Enhancing', 'Tp_Default'],
    'SAM': ['Tp_Default', 'Ws_Default', 'Midshot'],
    'SCH': ['Nuke', 'Cure', 'Dark', 'Precast'],
    'SMN': ['BPDelay', 'BPWard', 'PetIdle', 'PetMab'],
    'THF': ['Tp_Default', 'TH', 'Ws_Default'],
    'WAR': ['Tp_Default', 'Tp_Acc', 'Ws_Default'],
    'WHM': ['Cure', 'Cure_Self', 'Enhancing', 'Precast'],
}
for name, job, level, *_ in FIXTURES:
    if job in JOB_EXPECT and level == 99:
        EXPECT[name] = ['Idle', 'Dt', *JOB_EXPECT[job]]
    if 'Tp_Default' not in EXPECT.setdefault(name, []):
        EXPECT[name].append('Tp_Default')
# sets that must not be built: weapon-only weaponskills the fixture's weapons don't grant
FORBID = {
    'bst99_dnc49': ['Blitz'],
    # learned weaponskills of other jobs, and any learned level-0 one below level 75
    'war99_sam49': ['PrimalRend'],
    'pld99_run49': ['MandalicStab', 'RudrasStorm'],
    'thf30_war15': ['MandalicStab', 'RudrasStorm'],
    'nin60_war30': ['AsceticsFury', 'VictorySmite'],
}
FORBID.update({
    'blm99_rdm49': ['PetTP'],
    'smn99_whm49': ['Nuke'],
})
# Ensure main-only equipment never leaks across jobs, even through a support job.
for name, job, level, *_ in FIXTURES:
    for exclusive, owners in [('Tank_Main', ('PLD','RUN')), ('Covering', ('PLD',)),
                              ('FootworkTP', ('MNK',)), ('Futae', ('NIN',))]:
        if job not in owners:
            FORBID.setdefault(name, []).append(exclusive)
    if level == 99 and job in ('PLD', 'RUN'):
        EXPECT[name].extend(['Tank_Main', 'Tank_MEVA'])
SAMPLE_SIZE = 320   # about a full set of bags and wardrobes
SLOT_MAIN, SLOT_SUB = 1, 2

PRELUDE = r"""
local addon_path = ...
package.path = addon_path .. '/?.lua;' .. package.path
bit = require('bit')
function T(t) return t end
string.trimend = function(s, c) return (s:gsub('%z+$', '')) end
string.totable = function(s) local t = {} for i = 1, #s do t[i] = s:byte(i) end return t end
string.args = function(s) local t = {} for w in s:gmatch('%S+') do t[#t+1] = w end return t end
chat = setmetatable({}, { __index = function() return function(...) return table.concat({...}, ' ') end end })
ashita = { fs = { exists = function() return false end, create_directory = function() return true end },
           bits = { unpack_be = function() return 0 end } }
struct = { unpack = function() return 0 end }
print = function() end
"""

BUILD = r"""
local addon_path = ...
local jobs = JOBNAMES
local byIdName = {}
for _, c in ipairs(CARRIED) do byIdName[c.id] = c.name end
local inv = {}
for i, c in ipairs(CARRIED) do inv[i] = { Id = c.id, Count = 1, Extra = '' } end
local function title(key) return (key:gsub('_', ' '):gsub('(%a)([%w\']*)', function(a, b) return a:upper() .. b end)) end
local wsData = dofile(addon_path .. '/data/weaponskills.lua')
local abData = dofile(addon_path .. '/data/abilities.lua')
AshitaCore = {
    GetInstallPath = function() return addon_path .. '/../../' end,
    GetMemoryManager = function() return {
        GetInventory = function() return {
            GetContainerItem = function(_, c, i) if c == 0 then return inv[i] end return nil end,
            GetContainerCountMax = function(_, c) return (c == 0) and #inv or 0 end,
        } end,
        GetPlayer = function() return {
            GetMainJob = function() return WHO.job end, GetMainJobLevel = function() return WHO.level end,
            GetSubJob = function() return WHO.sub end, GetSubJobLevel = function() return WHO.sublevel end,
        } end,
        GetParty = function() return { GetMemberTargetIndex = function() return 1 end } end,
        GetEntity = function() return { GetRace = function() return 1 end } end,
    } end,
    GetResourceManager = function() return {
        GetItemById = function(_, id) return byIdName[id] and { Name = { byIdName[id] }, Races = 0 } or nil end,
        GetString = function(_, kind, id) return jobs[id] or '' end,
        GetAbilityById = function(_, id)
            local ws = wsData[id]
            if ws then return { Name = { title(ws.key) } } end
            local ab = abData[id - 0x200]
            if ab then return { Name = { title(ab.key) } } end
            return nil
        end,
    } end,
    GetChatManager = function() return { QueueCommand = function() end } end,
}
gSettings = { EquipBags = { 0 } }
gState = {}
gProfile = nil
gData = {
    Constants = { EquipSlotNames = { 'Main','Sub','Range','Ammo','Head','Body','Hands','Legs','Feet','Neck','Waist','Ear1','Ear2','Ring1','Ring2','Back' } },
    GetContainerAvailable = function(c) return c == 0 end,
    GetContainerMax = function() return #inv end,
    GetAugment = function() return { Type = 'Unaugmented' } end,
    GetEquipment = function()
        local t = {}
        for slot, id in pairs(HELD) do t[slot] = { Item = { Id = id }, Name = byIdName[id] } end
        return t
    end,
}
local core = require('vg.core')
gVana.Prefs.ZoneWait = 0
core.Moved()
for i = 1, 2000 do core.Tick() if gVana.BuiltAt then break end end
return gVana.BuiltAt ~= nil
"""

ORDER = ['Main', 'Sub', 'Range', 'Ammo', 'Head', 'Neck', 'Ear1', 'Ear2', 'Body', 'Hands', 'Ring1', 'Ring2', 'Back',
         'Waist', 'Legs', 'Feet']


def norm(s):
    return re.sub(r'[^a-z0-9+]', '', s.lower().replace('+', 'plus'))


def load_items():
    L = luajit21.LuaRuntime(unpack_returned_tuples=True)
    items = L.execute('return dofile(...)', str(ADDON / 'data' / 'items.lua'))
    out = {}
    for item_id in items.keys():
        it = items[item_id]
        out[int(item_id)] = {'name': it.name.replace('_', ' ').title(), 'level': it.level or 1,
                             'jobs': it.jobs or 0, 'slot': it.slot or 0}
    return out


def gear_for(fixture, items):
    name, job, level, sub, sublevel, gear, weapons = fixture
    if gear != 'sample':
        by_name = {}
        for i, it in sorted(items.items()):
            by_name.setdefault(norm(it['name']), i)
        carried = [(n, by_name[norm(n)]) for n in (g for line in gear.splitlines() for g in line.split('|'))
                   if norm(n) in by_name]
        held = {}
        for slot, w in zip(['Main', 'Sub'], weapons or []):
            if norm(w) in by_name:
                held[slot] = by_name[norm(w)]
        return carried, held
    bit = 1 << (JOBS.index(job))
    wearable = [i for i, it in sorted(items.items())
                if it['jobs'] & bit and it['level'] <= level and it['slot']]
    step = max(1, len(wearable) // SAMPLE_SIZE)
    picked = wearable[::step][:SAMPLE_SIZE]
    carried = [(items[i]['name'], i) for i in picked]
    # hold the highest-level main-hand weapon in the sample (lowest id breaks ties), nothing in Sub
    mains = [i for i in picked if items[i]['slot'] & SLOT_MAIN]
    held = {}
    if mains:
        held['Main'] = max(mains, key=lambda i: (items[i]['level'], -i))
    return carried, held


LAST_RUNTIME = None   # the Lua state of the last build, for bench/bench.py to time more calls in it


def build(fixture, items):
    global LAST_RUNTIME
    name, job, level, sub, sublevel, _, _ = fixture
    carried, held = gear_for(fixture, items)
    L = luajit21.LuaRuntime(unpack_returned_tuples=True)
    LAST_RUNTIME = L
    L.execute(PRELUDE, str(ADDON))
    g = L.globals()
    g.JOBNAMES = L.table_from({i + 1: j for i, j in enumerate(JOBS)})
    g.CARRIED = L.table_from({i + 1: L.table_from({'name': n, 'id': i_}) for i, (n, i_) in enumerate(carried)})
    g.HELD = L.table_from(held)
    g.WHO = L.table_from({'job': JOBS.index(job) + 1, 'level': level, 'sub': JOBS.index(sub) + 1,
                          'sublevel': sublevel})
    start = time.perf_counter()
    built = L.execute(BUILD, str(ADDON))
    secs = time.perf_counter() - start
    if job == 'BST':
        L.execute(r"""
            local who = { JobName = 'BST', Job = WHO.job, Level = WHO.level,
                SubName = 'DNC', Sub = WHO.sub, SubLevel = WHO.sublevel }
            local entries = require('vg.plan').For(who, {}, {})
            local rewards = 0
            for _, entry in ipairs(entries) do
                if entry.Name == 'Reward' then
                    rewards = rewards + 1
                    assert(entry.Mode.Stats.REWARD_HP_BONUS == 3, 'Reward lost its job-specific weight')
                end
            end
            assert(rewards == 1, 'Reward must be planned exactly once')
        """)
    sets = g.gVana.Sets
    lines = [f'# {name}: {job}{level}/{sub}{sublevel}, {len(carried)} pieces carried, '
             f'holding {", ".join(f"{k} {items[v]["name"]}" for k, v in sorted(held.items())) or "nothing"}']
    if not built:
        lines.append('BUILD DID NOT FINISH')
    for set_name in sorted(sets.keys(), key=lambda k: (k.lower(), k)):
        s = sets[set_name]
        lines.append('')
        lines.append(set_name)
        for slot in ORDER:
            e = s[slot]
            if e is not None:
                lines.append(f'  {slot:6} {e.Name}')
    names = set(sets.keys())
    problems = [f'{name}: {n} not built' for n in EXPECT.get(name, []) if n not in names]
    problems += [f'{name}: {n} built but should not be' for n in FORBID.get(name, []) if n in names]
    return '\n'.join(lines) + '\n', secs, len(carried), problems


def main(update):
    items = load_items()
    GOLDEN.mkdir(exist_ok=True)
    changed, problems = [], []
    for fixture in FIXTURES:
        name = fixture[0]
        text, secs, count, wrong = build(fixture, items)
        problems += wrong
        path = GOLDEN / f'{name}.txt'
        print(f'{name:<14} {count:4} pieces  build {secs:5.2f}s', end='  ')
        if not update and not path.exists():
            print('NO GOLDEN FILE')
            changed.append(name)
            continue
        if update:
            path.write_text(text, encoding='utf-8', newline='\n')
            print('written')
            continue
        old = path.read_text(encoding='utf-8')
        if old == text:
            print('same')
            continue
        print('CHANGED')
        changed.append(name)
        sys.stdout.writelines(difflib.unified_diff(old.splitlines(True), text.splitlines(True),
                                                   f'golden/{name}.txt', 'now', n=2))
    for p in problems:
        print('MISSING/UNEXPECTED SET: ' + p)
    if problems:
        return 1
    if changed:
        print(f'\n{len(changed)} fixture(s) changed: {", ".join(changed)}. '
              'If that is intended, run with --update and commit tests/golden/.')
        return 1
    print('PASS')
    return 0


if __name__ == '__main__':
    sys.exit(main('--update' in sys.argv[1:]))
