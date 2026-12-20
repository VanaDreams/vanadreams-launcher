"""Lets the off-game tests run on Linux and macOS as well as Windows.

VanaGear only runs in game on Windows, so the addon and the tests build paths with backslashes
(`addons\\vanagear\\jobs\\WAR.lua`) and shell out with Windows commands (`mkdir "..." 2>nul`).
Importing this module wraps lupa's LuaRuntime so every Lua state a test creates first gets a small
shim, on non-Windows systems only: file functions turn backslashes into slashes, and os.execute
turns `mkdir` into `mkdir -p`, `nul` into `/dev/null` and `dir` into `ls`. On Windows nothing changes.

tests/run_all.py imports this before running each test, so use that to run the suite anywhere:

    python addons/vanagear/tests/run_all.py
"""
import os

from lupa import luajit21

SHIM = r"""
if package.config:sub(1, 1) ~= '/' then return end
local function fix(p)
    if type(p) ~= 'string' then return p end
    p = p:gsub('\\', '/'):gsub('//+', '/')
    return p
end
local loadfile_, dofile_, open_, lines_, remove_, rename_, execute_ =
    loadfile, dofile, io.open, io.lines, os.remove, os.rename, os.execute
loadfile = function(p, ...) return loadfile_(fix(p), ...) end
dofile = function(p) return dofile_(fix(p)) end
io.open = function(p, mode, ...)
    p = fix(p)
    local f, err = open_(p, mode, ...)
    -- Some tests stub ashita.fs.create_directory; on Windows the backslash path then still opens
    -- as one flat file name, so make the folder here instead of failing.
    if f == nil and type(p) == 'string' and type(mode) == 'string' and mode:find('[wa]') then
        local dir = p:match('^(.*)/[^/]*$')
        if dir and dir ~= '' then
            execute_("mkdir -p '" .. dir:gsub("'", "'\\''") .. "' 2>/dev/null")
            f, err = open_(p, mode, ...)
        end
    end
    return f, err
end
io.lines = function(p, ...) if p == nil then return lines_() end return lines_(fix(p), ...) end
os.remove = function(p) return remove_(fix(p)) end
os.rename = function(a, b) return rename_(fix(a), fix(b)) end
-- encoding.lua converts Shift-JIS through Windows' kernel32; elsewhere pass text through unchanged
-- (the fixtures are ASCII; tests/localization.py checks the real CP932 bytes on Windows).
package.preload['lac.encoding'] = function()
    local pass = {}
    function pass:ShiftJIS_To_UTF8(s) return s end
    function pass:UTF8_To_ShiftJIS(s) return s end
    return pass
end
os.execute = function(cmd)
    if type(cmd) == 'string' then
        cmd = cmd:gsub('\\', '/')
        cmd = cmd:gsub('%f[%w]nul%f[%W]', '/dev/null')
        cmd = cmd:gsub('^%s*mkdir%s', 'mkdir -p ')
        cmd = cmd:gsub('^%s*dir%s', 'ls ')
    end
    local ok, how, code = execute_(cmd)
    -- Lua 5.1 callers expect 0 on success
    if ok == true then return 0 end
    if type(ok) == 'number' then return ok end
    return code or 1
end
"""

if os.name != 'nt' and not getattr(luajit21, '_vanagear_portable', False):
    _Runtime = luajit21.LuaRuntime

    def _portable_runtime(*args, **kwargs):
        runtime = _Runtime(*args, **kwargs)
        runtime.execute(SHIM)
        return runtime

    luajit21.LuaRuntime = _portable_runtime
    luajit21._vanagear_portable = True
