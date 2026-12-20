# VanaGear architecture

Start at [vanagear.lua](vanagear.lua). It loads the equipment engine, connects the VanaGear
modules and registers the Ashita callbacks. The profile, the chat commands and the window
all work with the same character state.

## Where to make a change

| Concern | Owner |
|---|---|
| Ashita events, startup order and error isolation | [vanagear.lua](vanagear.lua) |
| Inventory and action APIs, equipment packets, profile lifecycle | [lac/](lac/) and the [LuAshitacast patch inventory](lac/PATCHES.md) |
| Engine references and current job state | [vg/context.lua](vg/context.lua) |
| Zone wait, rebuild queue, preferences, locks, appearance and performance | [vg/core.lua](vg/core.lua) |
| Inventory, augments, wearable slots, main and support job checks | [vg/bags.lua](vg/bags.lua) |
| Server tables and lazy loading | [vg/data.lua](vg/data.lua) and [data/](data/) |
| Job overrides, shared modes and level bands | [jobs/](jobs/), [vg/roles.lua](vg/roles.lua), [vg/plan.lua](vg/plan.lua) |
| Unit conversion and virtual stats | [vg/stats.lua](vg/stats.lua) |
| Candidate rankings, caps, set bonuses and slot conflicts | [vg/score.lua](vg/score.lua) |
| When gear is worn | [templates/](templates/), [vg/include.lua](vg/include.lua), [vg/stock.lua](vg/stock.lua) |
| User profiles, generated tables and migration | [vg/profile.lua](vg/profile.lua) |
| Paths, file reads, backups and loading | [vg/profile_files.lua](vg/profile_files.lua) |
| Slot edits, saved sets and undo | [vg/profile_edits.lua](vg/profile_edits.lua) |
| Set names, precedence and refresh | [vg/profile_merge.lua](vg/profile_merge.lua) and [vg/gsnames.lua](vg/gsnames.lua) |
| Command routing and help | [vg/commands.lua](vg/commands.lua) |
| User words, chains and the set editor's save operations | [vg/mine.lua](vg/mine.lua) |
| Lua command bodies, waits, equipment confirmation and cleanup | [vg/default_commands.lua](vg/default_commands.lua), [vg/scripts.lua](vg/scripts.lua) |
| Timed item use and held equipment | [vg/use.lua](vg/use.lua) |
| First use, full window and shared controls | [vg/simple.lua](vg/simple.lua), [vg/window.lua](vg/window.lua), [vg/window_ui.lua](vg/window_ui.lua) |
| Your sets, Your commands, Settings | [vg/window_sets.lua](vg/window_sets.lua), [vg/window_commands.lua](vg/window_commands.lua), [vg/window_settings.lua](vg/window_settings.lua) |
| Language selection, labels and fonts | [vg/i18n.lua](vg/i18n.lua), [vg/locales/](vg/locales/), [vg/locale_font.lua](vg/locale_font.lua) |

Trust controls live in [VanaTrust](../vanatrust/README.md). The server chooses Trust gear
and runs gambits. See [the chat protocol](docs/TRUST-PROTOCOL.md). When changing a mode used
by Trusts, check the paired server's tools/vanadreams/export_trust_weights.py and rerun its
weight comparison tests against this addon.

## Lifetime and dependencies

Each Lua state has one context, obtained with `local ctx = require('vg.context')`.
The entrypoint passes stable engine services to `ctx.Attach`. For example, `ctx.data` is
LuAshitacast's live game API. The separate `vg.data` module reads generated server data.
The engine replaces the active profile and settings on job changes. Read `ctx.profile` and
`ctx.settings` at the point of use. Storing either in a module-level local would retain the
previous job.

`ctx.Start` publishes the builder's state as `ctx.vana` and keeps `gVana` pointing to the same
table for existing profiles. The entrypoint also keeps the engine globals and original
unqualified engine imports available. New engine imports use the `lac.` prefix.

Use top-level imports for ordinary dependencies. The planner and scorer share stat definitions.
The profile merger and command editor share set aliases. Key binding data lives in
`vg.gsnames`, so the builder can bind keys without importing the command dispatcher.
For callbacks back into the application, `ctx.core` supplies rebuild and preference operations
and `ctx.commands` routes nested player commands. Use them after initialization. The offline
architecture test checks for import cycles and exercises job changes.

## From a bag to a worn set

1. A zone, job or equipment change or `/vg build` requests a rebuild. The frame callback
   advances `core.Tick` after the zone wait. The builder reads the character, equipment and
   bags and asks `plan.For` for the sets to build.
2. The planner combines role defaults, job tweaks and the applicable level band. The scorer
   reuses wearable pieces per slot within that build. It scores each mode separately and
   keeps the rankings for `/vg why`. Main, Sub, Range and Ammo are left for explicit choices.
3. `core.ApplyOwn` writes the generated `built` table and refreshes the active profile.
   The player controls `sets`. With underlay enabled, an explicit player slot wins and built
   gear fills gaps. Refresh updates existing table references so handlers see edits immediately.
4. The job handlers select gear for the current action. The embedded engine resolves pieces
   and sends equipment changes. A held item or running script can reserve a slot until use
   completes.

Character files live under `config/addons/vanagear/profiles/<Name>_<id>/`. Job files contain
generated and personal sets, commands and handlers. `ALL.lua` holds shared commands.
A template edit affects newly created profiles. Preserve existing player code during upgrades.

## Change a job weight

For a WAR-only change, edit the existing `Tweaks.Tp_Default.Stats` entry in [jobs/WAR.lua](jobs/WAR.lua).

```lua
Tp_Default = { Stats = { DOUBLE_ATTACK = 2.2, STORETP = 1.5 } },
```

A value replaces that stat's role weight. Zero turns it off. Check the selected band's
`Tweaks` for a later override. Caps use player units, so gear haste at 25 percent is 25.
Check `tests/bands.py`, `tests/stat_names.py` and the affected golden snapshots.

## Add a set kind

1. Define a named mode in `roles.Modes`, for example
   `Guard = { Stats = { PDT = -2, HP = 0.05 }, Caps = { PDT = -50 } },`.
2. Add `'Guard'` to the desired job's `Modes` array or to a level band's `Modes`.
   Use the shared role lists only if every job in that role needs it.
3. Select the set in the relevant job handler when its condition is active. To test the
   built set independently, use `/vg wear Guard`, then `/vg wear off`. Automatic selection
   requires a handler. For a new spell family, also check the classification in `vg.plan`.
4. Exercise the active and inactive condition in a fixture. Review each changed slot before
   accepting an updated golden file.

## Add an editable command

Use **Your commands** for a personal script. For a shared example, add a body to
`vg/default_commands.lua` using the [Lua command API](docs/LUA-COMMANDS.md).

```lua
guardgear = [[vg.equipSet('Guard')]],
```

Add the word to the examples in `vg/window_commands.lua`. Built-in verbs are routed first.
A saved player word can override a shared example. Script lookup checks `profile.Scripts`,
the defaults and usable item names. Unhandled words reach the profile's command handler.
For a new engine operation, expose the function in `vg/scripts.lua` and test cancellation
as well as completion. For a new built-in verb, update `commands.Vg`, `commands.Lines`
and the localized help together.

## Run the checks

From the launcher repository, point `VANAGEAR_SERVER_ROOT` at the paired server checkout.
See [the data refresh instructions](README.md#updating-the-equipment-data) for prerequisites.

```powershell
python addons/vanagear/tests/run_all.py
python addons/_shared/test_vdstyle.py
python addons/vanatrust/tests/controls.py $env:VANAGEAR_SERVER_ROOT
```

Offline tests use simulated Ashita APIs. In game, load a previous profile, switch jobs,
open each tab, edit and undo a slot, execute a saved command, zone and verify equipment.
