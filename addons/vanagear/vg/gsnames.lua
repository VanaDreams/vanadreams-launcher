--[[
    vanagear: GearSwap's set names and vanagear's.

    The launcher's From Windower page writes a player's GearSwap sets under GearSwap's own
    names (precast.FC, midcast.Cure, engaged.Acc, precast.WS.Savage Blade). This reads those
    names as vanagear's sets, for /gs equip and for showing which of a player's sets stands in
    for which built one.
]]--

local gsnames = {};

-- Names players know from other swappers, for the built set that does that job. "Engaged" is
-- what LuAshitacast and GearSwap profiles call the fighting set.
gsnames.Aliases = { engaged = 'Tp_Default', tp = 'Tp_Default', melee = 'Tp_Default', engagedhybrid = 'Tp_Hybrid',
    hybrid = 'Tp_Hybrid', engagedacc = 'Tp_Acc', acc = 'Tp_Acc', ws = 'Ws_Default', weaponskill = 'Ws_Default',
    fastcast = 'Precast', midcast = 'Interim', rest = 'Resting', dt = 'Dt', pdt = 'Dt', kite = 'Movement', idledt = 'Dt' };

-- Motenten's F9-F12 keys, bound to the same /gs c commands GearSwap players already use
-- (Mote-Globals.lua binds). Off until the player asks; bound once, after the zone wait, one
-- command at a time.
gsnames.MoteKeys = {
    { 'F9', '/gs c cycle OffenseMode' },
    { '^F9', '/gs c cycle HybridMode' },
    { '!F9', '/gs c cycle RangedMode' },
    { '@F9', '/gs c cycle WeaponskillMode' },
    { 'F10', '/gs c set DefenseMode Physical' },
    { '^F10', '/gs c cycle PhysicalDefenseMode' },
    { '!F10', '/gs c toggle Kiting' },
    { 'F11', '/gs c set DefenseMode Magical' },
    { '^F11', '/gs c cycle CastingMode' },
    { 'F12', '/gs c update user' },
    { '^F12', '/gs c cycle IdleMode' },
    { '!F12', '/gs c reset DefenseMode' },
};

-- Checked in order; the first pattern that matches the lower-cased name wins.
local map = {
    { '^precast%.ws%.(.+)$', function(ws) return (string.gsub(ws, '[^%w]', '')); end },
    { '^precast%.ws$', 'Ws_Default' },
    { '^ws$', 'Ws_Default' },
    { '^precast%.fc%.cure', 'Cure_Precast' },
    { '^precast%.fc%.healing magic$', 'Cure_Precast' },
    { '^precast%.fc%.bardsong', 'Song_Precast' },
    { '^precast%.fc', 'Precast' },
    { '^precast%.fastcast', 'Precast' },
    { '^fastcast$', 'Precast' },
    { '^precast%.ra', 'Preshot' },
    { '^midcast%.ra', 'Midshot' },
    { '^midcast%.cure', 'Cure' },
    { '^midcast%.cursna', 'Cursna' },
    { '^midcast%.healing magic', 'Cure' },
    { '^midcast%.stoneskin', 'Stoneskin' },
    { '^midcast%.phalanx', 'Phalanx' },
    { '^midcast%.regen', 'Regen' },
    { '^midcast%.refresh', 'Refresh' },
    { '^midcast%.enhancing magic', 'Enhancing' },
    { '^midcast%.enfeebling magic', 'Enfeebling' },
    { '^midcast%.elemental magic%.mb', 'Burst' },
    { '^midcast%.elemental magic%.resistant', 'NukeACC' },
    { '^midcast%.elemental magic', 'Nuke' },
    { '^midcast%.drain', 'Drain' },
    { '^midcast%.aspir', 'Drain' },
    { '^midcast%.dark magic', 'Dark' },
    { '^midcast%.divine magic', 'Divine' },
    { '^midcast%.ninjutsu', 'Ninjutsu' },
    { '^midcast%.bardsong', 'Song' },
    { '^midcast%.singing', 'Song' },
    { '^midcast%.blue magic%.physical', 'BluePhysical' },
    { '^midcast%.blue magic', 'BlueMagical' },
    { '^midcast%.geomancy', 'Geomancy' },
    { '^midcast%.fastrecast', 'Interim' },
    { '^engaged%.acc', 'Tp_Acc' },
    { '^engaged%.dt', 'Tp_Hybrid' },
    { '^engaged%.hybrid', 'Tp_Hybrid' },
    { '^engaged%.pdt', 'Tp_Hybrid' },
    { '^engaged', 'Tp_Default' },
    { '^idle%.regen', 'Idle_Regen' },
    { '^idle%.refresh', 'Idle_Refresh' },
    { '^idle', 'Idle' },
    { '^resting', 'Resting' },
    { '^defense%.', 'Dt' },
    { '^pdt$', 'Dt' },
    { '^dt$', 'Dt' },
    { '^kiting$', 'Movement' },
    { '^treasurehunter$', 'TH' },
    { '^th$', 'TH' },
};

-- vanagear's name for a GearSwap set name, or nil.
gsnames.ToVanagear = function(name)
    local lower = string.lower(name or '');
    lower = string.gsub(lower, '^sets%.', '');
    for _, m in ipairs(map) do
        local captured = string.match(lower, m[1]);
        if (captured ~= nil) then
            if (type(m[2]) == 'function') then
                -- keep the weaponskill's own capitals from the original name
                local original = string.match(name, '[Ww][Ss]%.(.+)$') or captured;
                return m[2](original);
            end
            return m[2];
        end
    end
    return nil;
end

return gsnames;
