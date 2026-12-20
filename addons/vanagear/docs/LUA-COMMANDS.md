# Lua commands

Open **Your commands**, press **Use** beside an example, change the code or set names, and save. The first line must be `lua` by itself. The remaining lines are a Lua function body with `vg` and `args` supplied. Only run code you trust. It has the same access as your Lua profile.

For example, save this as `myshot` and run `/vg myshot Shooting`. Create Shooting in Your sets with the Range and Ammo choices you want.

```lua
lua
vg.saveEquipment('Range', 'Ammo')
vg.equipSet(args[1] or 'Shooting')
vg.waitEquipped()
vg.command('/ra <t>')
vg.waitAction('Ranged')
vg.restoreEquipment()
```

Your saved command replaces the example for that word. Delete the saved command to return to the default. Other command lines and chains keep their usual syntax. Use `/vg stop` to cancel a running script and release its temporary locks.

## Examples in Your commands

- `fishing` holds armour from Fishing. `fishing off` releases it. `fish` also saves equipment and starts VanaFish. Choose rod and bait in VanaFish. Run `fishoff` to stop and restore, including after VanaFish stops itself.
- `call`, `loyal` and `reward` take jug or food arguments. `petcall` shows how to use a Lizard set with your chosen jug. `petfight` holds PetTP when a pet is present and `petoff` releases it.
- `ammo` equips Shooting or a set named in the first argument. `shoot` saves Range and Ammo, uses Shooting for a ranged attack and restores those slots. Keep Shooting limited to those slots.
- `warp`, `endorsement`, `xp` and `holla` use the item's equip delay from the item data.

## Function reference

| Function | Behavior |
|---|---|
| `vg.equipSet(name)`, `vg.equip(slot, item)` | Request a set or single slot and keep the request active while the script runs. |
| `vg.waitEquipped(name, seconds)` | Check confirmed inventory, including bag and augment constraints. Omit the name for the pending set. Use resolved single items or remove. Failure stops the script after eight seconds by default. |
| `vg.command(line)`, `vg.wait(seconds)` | Queue a game command or pause the script. |
| `vg.waitAction(kind, seconds)` | Watch an action start and end. Optional kinds include Ability, Ranged, Spell, Item, Weaponskill and Pet. Returns false after 15 seconds by default. This cannot prove an action succeeded. |
| `vg.saveEquipment(...)`, `vg.restoreEquipment()` | Save named slots or all slots and request restoration in the same profile. Empty slots are saved too. `vg.snapshot(key)` selects a separate save for related commands. |
| `vg.lock(...)`, `vg.unlock(...)` | Disable named slots after equipping. Unlock with no arguments releases all locks acquired by this script. Existing locks are preserved. |
| `vg.restore()` | Release pending requests and temporary locks. Normal completion, errors and cancellation also release them. Saved equipment requires explicit restoration. |
| `vg.hold(name, armourOnly)`, `vg.release(name)` | Hold a set across commands or release it. A true second argument leaves weapons alone and protects Range and Ammo from idle swaps. |
| `vg.hasItem(name)`, `vg.hasBuff(nameOrId)`, `vg.hasPet()` | Check carried equipment, a buff or a summoned pet. |
| `vg.call(jug, loyal)`, `vg.reward(food)` | Wait for the BST equipment helper. Pass true for Bestial Loyalty. |
| `vg.use(word)` | Wait for a usable item to equip and its delay to pass. Returns whether the item command was sent. |

## Editing a profile directly

Add functions to `profile.Scripts` near the end of your VanaGear job profile.
The function receives `vg` and a list of arguments. For example

```lua
profile.Scripts = {
    warpout = function(vg, args)
        if not vg.use('warp') then return end
        vg.command('/echo Warp item sent')
    end,
    pauseexample = function(vg)
        vg.command('/echo Starting')
        vg.wait(2)
        vg.command('/echo Finished')
    end,
};
```

Run these with `/vg warpout` or `/vg pauseexample`. A profile script can
override a shared default such as `warp`. Saved commands from the Your commands
tab take precedence over Lua scripts with the same word.

The supplied functions are `vg.use(word)`, `vg.wait(seconds)`,
`vg.command(line)` and `vg.equip(slot, item)`. `vg.use` waits for the
selected item to be equipped and its use delay to pass. It returns whether the
item command was sent. `vg.equip` requests an equip and returns immediately.
Lua functions may also use the normal LuAshitacast profile APIs. Use `vg.wait`
to pause a script without blocking the game.

Shared defaults live in `vg/default_commands.lua`. Put personal changes in
your profile so addon updates leave them intact. Retemplating a profile
preserves its `profile.Scripts` block.
