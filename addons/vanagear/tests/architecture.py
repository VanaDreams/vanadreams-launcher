"""The VanaGear import graph stays acyclic and the live profile follows job changes."""
from graphlib import TopologicalSorter
from pathlib import Path
import re

from lupa import luajit21

addon = Path(__file__).resolve().parents[1]
graph = {}
for file in (addon / "vg").glob("*.lua"):
    source = file.read_text(encoding="utf-8")
    graph[file.stem] = set(re.findall(r"""require\(['"]vg\.(\w+)['"]\)""", source))
    for line in source.splitlines():
        assert not re.match(r"""\s+.*require\(['"]vg\.""", line), (file, line)
assert not set().union(*graph.values()).difference(graph)
list(TopologicalSorter(graph).static_order())

lua = luajit21.LuaRuntime()
lua.execute(r"""
local root, modules = ...
package.path = root .. '/?.lua;' .. package.path
local events = {}
addon = {}
ashita = { addons_version=4, events={ register=function(kind, key, fn) events[kind]=fn end } }
AshitaCore = { GetInstallPath=function() return root .. '/../../' end }
function T(t) return t end
package.loaded.common = {}
package.loaded.chat = {header=function() return '' end, error=function(s) return s end}
package.loaded.imgui = {}
package.loaded.vdstyle = {}
for _, name in ipairs(modules) do package.loaded['lac.' .. name] = {} end
package.loaded['lac.data'], package.loaded['lac.constants'] = nil, nil
function AshitaCore:GetConfigurationManager() return {GetInt32=function() return 2 end} end
dofile(root .. '/vanagear.lua')
local ctx = require('vg.context')
assert(ctx.vana == gVana and ctx.core == gVanaCore and ctx.commands == gVanaCommands)
assert(ctx.window == gVanaWindow and ctx.mine == gVanaMine and ctx.stock == gVanaStock)
assert(ctx.vana.Window == ctx.window and ctx.data == require('data'))
for _, key in ipairs({'load','unload','command','d3d_present','packet_in','packet_out'}) do
    assert(events[key], key)
end
for _, name in ipairs({'WAR','WHM'}) do
    gProfile, gSettings = {VgJob=name}, {EquipBags={0,8}}
    assert(ctx.profile == gProfile and ctx.settings == gSettings)
    ctx.vana.Prefs.Underlay[name] = (name=='WHM')
    assert(ctx.core.Underlay() == (name=='WHM'))
end
gProfile = nil
assert(ctx.profile == nil and not ctx.core.Underlay())
-- Profiles can still use their public globals. The application can receive an adapter.
local injected = { data = {}, equip = {}, state = {}, func = {}, files = {}, handlers = {} }
ctx.Attach(injected)
assert(ctx.data == injected.data and ctx.data ~= gData)
assert(ctx.state == injected.state and ctx.handlers == injected.handlers)
""", addon.as_posix(), lua.table_from([p.stem for p in (addon / "lac").glob("*.lua")]))
print(f"{len(graph)} modules, acyclic imports, startup and live context passed")
