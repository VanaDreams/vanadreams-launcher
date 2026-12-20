-- Server units are not the units players think in: haste and damage taken are kept in hundredths
-- of a percent. Weights and caps in the job files are written per point as players read them
-- (1% haste, 1% damage taken), and this converts.
local unit = {
    HASTE_GEAR = 100, HASTE_MAGIC = 100,
    DMG = 100, DMGPHYS = 100, DMGPHYS_II = 100, DMGMAGIC = 100, DMGMAGIC_II = 100, DMGBREATH = 100, DMGRANGE = 100,
    UDMGPHYS = 100, UDMGMAGIC = 100,
    PDT = 100, MDT = 100,
};

-- Stats that are a sum of server mods and share one cap: physical damage taken is general
-- damage taken plus physical damage taken, both against the same -50%.
local virtual = {
    PDT = { 'DMG', 'DMGPHYS' },
    MDT = { 'DMG', 'DMGMAGIC' },
};
return { Unit = unit, Virtual = virtual };
