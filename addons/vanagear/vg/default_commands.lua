-- The same Lua bodies run directly and appear in Your commands for editing.
return {
    fishing = [[if args[1] == 'off' then
    vg.release('Fishing')
else
    vg.hold('Fishing', true)
end]],
    fish = [[vg.snapshot('fishing')
vg.saveEquipment()
vg.hold('Fishing', true)
vg.command('/vanafish start')]],
    fishoff = [[vg.snapshot('fishing')
vg.command('/vanafish stop')
vg.wait(0.3)
vg.release('Fishing')
vg.restoreEquipment()]],
    call = [[vg.call(table.concat(args, ' '))]],
    loyal = [[vg.call(table.concat(args, ' '), true)]],
    reward = [[vg.reward(table.concat(args, ' '))]],
    petcall = [[vg.equipSet('Lizard')
vg.waitEquipped('Lizard')
vg.command('/ja "Call Beast" <me>')
vg.waitAction('Ability')
vg.restore()]],
    petoff = [[vg.release('PetTP')]],
    petfight = [[if vg.hasPet() then vg.hold('PetTP') end]],
    ammo = [[vg.equipSet(args[1] or 'Shooting')
vg.waitEquipped(args[1] or 'Shooting')]],
    shoot = [[vg.saveEquipment('Range', 'Ammo')
vg.equipSet('Shooting')
vg.waitEquipped('Shooting')
vg.command('/ra <t>')
vg.waitAction('Ranged')
vg.restoreEquipment()]],
    warp = [[vg.use('warp')]],
    endorsement = [[vg.use('endorsement')]],
    xp = [[vg.use('xp')]],
    holla = [[vg.use('holla')]],
}
