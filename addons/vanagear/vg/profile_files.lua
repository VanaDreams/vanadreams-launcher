local ctx = require('vg.context');
-- Character paths, file access, backup throttling and loading a profile.

local profile = {};

local function base()
    return string.format('%sconfig\\addons\\vanagear\\profiles\\%s_%u', AshitaCore:GetInstallPath(), ctx.state.PlayerName, ctx.state.PlayerId);
end
profile.Folder = base;

profile.Root = function()
    return string.format('%sconfig\\addons\\vanagear\\profiles', AshitaCore:GetInstallPath());
end

profile.Path = function(job)
    return string.format('%s\\%s.lua', base(), job);
end


-- Is this file one of vanagear's profiles (anything under config\addons\vanagear\profiles)?
profile.IsOurs = function(path)
    local root = string.lower(profile.Root() .. '\\');
    return (type(path) == 'string') and (string.sub(string.lower(path), 1, #root) == root);
end

local function readFile(path)
    local f = io.open(path, 'r');
    if (f == nil) then return nil; end
    local text = f:read('*all');
    f:close();
    return text;
end

local function write(path, text)
    ctx.files.CreateDirectories(path);
    local f = io.open(path, 'w');
    if (f == nil) then
        return false;
    end
    f:write(text);
    f:close();
    return true;
end

-- ---------------------------------------------------------------- backups

local lastBackup = {};

-- A copy of the profile into backups\ before your sets change, as /vg addset makes one; at most one a
-- minute per file, so a run of drop-down picks is one backup.
local function backup(path)
    if (ctx.settings ~= nil) and (ctx.settings.AddSetBackups == false) then
        return;
    end
    if (lastBackup[path] ~= nil) and (os.clock() - lastBackup[path] < 60) then
        return;
    end
    local text = readFile(path);
    if (text == nil) then
        return;
    end
    lastBackup[path] = os.clock();
    local name = string.match(path, '[^\\]+$');
    write(string.format('%s\\backups\\%s_%s', base(), os.date('%Y.%m.%d_%H.%M.%S'), name), text);
end
profile.Backup = backup;

-- The file run as a profile is run, for its tables. nil when it will not load.
local function run(path)
    local chunk = loadfile(path);
    if (chunk == nil) then
        return nil;
    end
    local ok, p = pcall(chunk);
    if (ok) and (type(p) == 'table') then
        return p;
    end
    return nil;
end
profile.Run = run;

profile.ReadSets = function(path)
    local p = run(path);
    return p and p.Sets;
end

profile.ReadCommands = function(path)
    local p = run(path);
    return p and (type(p.Commands) == 'table') and p.Commands or nil;
end

local function copy(t)
    local c = {};
    for k, v in pairs(t) do c[k] = v; end
    return c;
end

profile.Read = readFile;
profile.Write = write;
profile.Copy = copy;
return profile;
