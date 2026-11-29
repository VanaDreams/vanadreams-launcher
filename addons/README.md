# Addons

One folder per addon, laid out the way Ashita v4 expects:

```
addons/
  <name>/
    <name>.lua
```

Each addon's folder is copied whole into `Ashita-v4beta\addons\`.

## The Vanadreams window look

Every addon window here (and in vanatunes and grampsshop) uses `vdstyle.lua`: the launcher's
night-and-gold box, gold buttons for the main action, a gold pointer on the picked row, a moon in
the title bar and a **see-through / solid** switch beside it, remembered per window in
`config\addons\<addon>\vdstyle.txt`.

The one to edit is `_shared/vdstyle.lua`. Each addon folder carries a copy, because the launcher
installs addon folders one by one. After a change:

```
python scripts/sync-vdstyle.py ../vanatunes/vanatunes ../grampsshop/grampsshop
python addons/_shared/test_vdstyle.py
```

then bump each addon's version in `catalog.json` and `launcher/VanadreamsLauncher/assets/catalog.json`.

## Addons Vanadreams does not allow

Before every Vanadreams Play the launcher (`Services/AddonGuard.cs`) moves these out of
`Ashita-v4beta\addons\` and `config\addons\luashitacast\` into `Ashita-v4beta\blocked-addons\`
(moved, never deleted, and silently: the player is not told; the launcher log records each move):

- **NPC and monster collision removal**, such as Casper2: a Lua file that writes `Render.Flags0`
  and handles packet `0x000E`. The original `casper` (players only, `0x000D`) stays allowed.
- **Automatic weaponskills**, such as AutoWS: a Lua file with a `/ws` or `/weaponskill` command
  where a TP test is followed, in the same function, by a command or packet being sent. A profile
  that only picks gear by TP, or a WS bound to the player's own key, is allowed.
- **By name**: `casper2`, `autows`, `autoweaponskill` built in, plus `blockedAddons` in
  `catalog.json` (read again before every Play, so a name can be added without a launcher release).
