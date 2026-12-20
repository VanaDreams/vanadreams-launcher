"""Check the embedded engine boundary and compatibility imports without running Ashita."""
from pathlib import Path

from lupa import luajit21

root = Path(__file__).resolve().parents[1]
names = sorted(p.stem for p in (root / 'lac').glob('*.lua'))
assert len(names) == 12
entry = (root / 'vanagear.lua').read_text(encoding='utf-8')
loader = entry[entry.index("gConfigGUI "):entry.index("gPreservedGlobalKeys")]
lua = luajit21.LuaRuntime()
lua.execute("""
local names, loader = ...
for _, name in ipairs(names) do
    package.preload['lac.' .. name] = function()
        if name == 'data' then require('lac.encoding'); require('lac.constants') end
        return { name = name }
    end
    package.preload[name] = function() error('loaded stale root file: ' .. name) end
end
assert(loadstring(loader))()
for _, name in ipairs(names) do
    assert(require(name) == require('lac.' .. name))
end
assert(gData == require('lac.data') and gEquip == require('lac.equip'))
""", lua.table_from(names), loader)
print("LuAshitacast compatibility imports reuse all 12 embedded modules")
