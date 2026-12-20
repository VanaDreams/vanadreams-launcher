# LuAshitacast patch inventory

The 12 Lua modules under `lac/` come from [ThornyFFXI/LuAshitacast v2.14](https://github.com/ThornyFFXI/LuAshitacast/tree/7ed398edd3ebbdc8af86a79e5d3427da42e3a34a).
The original [MIT license](../LICENSE-LuAshitacast) applies. Keep that file with the addon.
VanaGear supplies its own entrypoint in place of upstream `luashitacast.lua`.
The VanaGear entrypoint initializes the engine in its existing order, exports the profile
globals and aliases the original module names to the same loaded tables. New code should
use `require('lac.equip')` and other qualified names.

## Local changes by upstream file

All modules have provenance headers. Several use VanaGear's localized chat or UI wrappers.

| Module | Changes to preserve |
|---|---|
| constants.lua, encoding.lua | Attribution only. |
| data.lua | Qualified imports of constants and encoding. |
| commandhandlers.lua | VanaGear command routing, profile creation, loading and paths. |
| config.lua, setdisplay.lua | Localized controls, VanaGear naming and shared window styling. |
| equip.lua | Subjob eligibility, missing-item fallbacks, weapon permissions, conflicting armor slots, zoning guards, outgoing equipment tracking and packet cache. |
| filetools.lua | Profile backup paths, multi-set writes, deletion and preservation of Lua text. |
| func.lua | Generated and explicit gear precedence, equip ordering, profile file loading and diagnostics. |
| integration.lua | Guard the plugin event callback. |
| packethandlers.lua | Zone waits, Bard song timing, change detection and handling injected equipment. |
| state.lua | Profile migration and search paths, delayed autoload, GearSwap underlay, locks, script lifecycle and competing swapper detection. |

## Comparing an upstream update

From the launcher root, point `$upstream` at a clean LuAshitacast checkout.
Compare against the pinned revision first, then repeat on the candidate revision.
These PowerShell commands only read the two trees. Git returns 1 for expected differences.

```powershell
git -C $upstream rev-parse HEAD
Get-ChildItem -LiteralPath addons/vanagear/lac -Filter '*.lua' | ForEach-Object {
    git diff --no-index --ignore-space-at-eol -- (Join-Path $upstream $_.Name) $_.FullName
}
git diff --no-index --ignore-space-at-eol -- (Join-Path $upstream 'luashitacast.lua') addons/vanagear/vanagear.lua
```

Review new upstream files as well. Port relevant edits into the matching modules,
update the pinned revision and inventory, then run `python addons/vanagear/tests/run_all.py`
and `python addons/_shared/test_vdstyle.py`. Check a migrated profile, gear changes,
zone transitions and commands in Ashita before release.
