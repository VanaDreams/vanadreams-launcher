local ctx = require('vg.context');
local chat = require('vg.i18n').Chat(chat);
--[[
    vanagear: profile files, one per job, run the way LuAshitacast ran its own -
    vanagear carries that machinery as its own and never uses the luashitacast folder, except to pull
    a player's LuAshitacast profile over the first time a job loads. Lee, 24 Oct 2026: "make vg operate
    like lac"; "you cant store the gear in memory, hence why lac uses profile"; "vg should have lac
    machinery for itself and never have to touch lac".

    config\addons\vanagear\profiles\<Name>_<id>\<JOB>.lua            a job's profile
    config\addons\vanagear\profiles\<Name>_<id>\backups\             copies made before your sets change

    The profile file is the only store. It holds two tables of gear:
      built  the sets vanagear builds from your bags with the job template (jobs\<JOB>.lua, the band for
             your level); vanagear rewrites this table, and only this one, at each rebuild
      sets   yours: the /vg window's drop-downs, "Save what I'm wearing to this set", /vg addset, and the sets of a
             LuAshitacast profile pulled over
    What is worn is your sets with any empty slot filled from built. A set of yours named Engaged, WS,
    FastCast or DT (mine.Aliases) is the built set it means, so a pulled-over profile's own code wears
    the same gear vanagear's rules do. A drop-down changes only its own slot in the file, so a slot
    holding a list of pieces by level, a BaseSet or a _Priority set stays as written.
]]--

-- Public API for callers. Templates and migration compose the file, edit and merge operations.
local files = require('vg.profile_files');
local edits = require('vg.profile_edits');
local merge = require('vg.profile_merge');
local base, readFile, write = files.Folder, files.Read, files.Write;
local profile = {
    Folder = files.Folder, Root = files.Root, Path = files.Path, IsOurs = files.IsOurs,
    Backup = files.Backup, Run = files.Run, ReadSets = files.ReadSets, ReadCommands = files.ReadCommands,
    FileName = edits.FileName, CanUndo = edits.CanUndo, Undo = edits.Undo,
    SetSlot = edits.SetSlot, SaveSet = edits.SaveSet,
    PlayerBuilt = merge.PlayerBuilt, Merge = merge.Merge, MarkSources = merge.MarkSources,
};

profile.Refresh = function()
    return merge.Refresh(profile);
end

-- ---------------------------------------------------------------- what a new profile looks like

local handlers = { 'OnLoad', 'OnUnload', 'HandleCommand', 'HandleDefault', 'HandleAbility', 'HandleItem', 'HandlePrecast',
    'HandleMidcast', 'HandlePreshot', 'HandleMidshot', 'HandleWeaponskill' };

local builtHead = '-- Built by vanagear from your bags with the job template; rewritten at each rebuild. Change gear in sets below.';
local commandsHead = '-- Your commands: /vg <word> runs the lines in order; "wait 2" pauses two seconds.';

-- the job's template that ships with vanagear
profile.JobTemplatePath = function(job)
    return string.format('%saddons\\vanagear\\templates\\%s.lua', AshitaCore:GetInstallPath(), job);
end

profile.JobTemplate = function(name, job)
    local out = {
        string.format('-- vanagear profile for %s, %s.', name, job),
        '-- vanagear\'s own rules (vg\\stock.lua) wear these sets; rules of your own go in the handlers below.',
        'local profile = {};',
        '',
        builtHead,
        'local built = {',
        '};',
        'profile.Built = built;',
        '',
        '-- Your sets: the /vg window, "Save what I\'m wearing to this set" and /vg addset write here. A slot you leave out is',
        '-- filled from built.',
        'local sets = {',
        '};',
        'profile.Sets = sets;',
        '',
        'profile.Packer = {',
        '};',
        '',
        'profile.IsVanagearStock = true;',
        '',
    };
    for _, h in ipairs(handlers) do
        if (h == 'OnLoad') then
            out[#out + 1] = 'profile.OnLoad = function()';
            out[#out + 1] = '    gSettings.AllowAddSet = true;';
        elseif (h == 'HandleCommand') then
            out[#out + 1] = 'profile.HandleCommand = function(args)';
        else
            out[#out + 1] = 'profile.' .. h .. ' = function()';
        end
        out[#out + 1] = 'end';
        out[#out + 1] = '';
    end
    out[#out + 1] = commandsHead;
    out[#out + 1] = 'local commands = {';
    out[#out + 1] = '};';
    out[#out + 1] = 'profile.Commands = commands;';
    out[#out + 1] = '';
    out[#out + 1] = '-- Lua commands: /vg <word> calls the matching function with (vg, args).';
    out[#out + 1] = 'profile.Scripts = {';
    out[#out + 1] = '};';
    out[#out + 1] = '';
    out[#out + 1] = 'return profile;';
    return table.concat(out, '\n') .. '\n';
end


-- ---------------------------------------------------------------- writing one table whole

local function setsText(var, sets)
    local names = {};
    for name in pairs(sets) do names[#names + 1] = name; end
    table.sort(names);
    local buffer = { string.format('local %s = {', var) };
    local out = { write = function(self, text) buffer[#buffer + 1] = text; end };
    for _, name in ipairs(names) do
        out:write('\n    ');
        ctx.files.WriteSet(out, name, sets[name]);
        out:write(',');
    end
    out:write('\n}');
    return table.concat(buffer);
end

local function commandsText(words)
    local keys = {};
    for word in pairs(words) do keys[#keys + 1] = word; end
    table.sort(keys);
    local block = { 'local commands = {' };
    for _, word in ipairs(keys) do
        local quoted = {};
        for _, line in ipairs(words[word]) do quoted[#quoted + 1] = string.format('%q', line); end
        block[#block + 1] = string.format('    [%q] = { %s },', word, table.concat(quoted, ', '));
    end
    block[#block + 1] = '}';
    return table.concat(block, '\n');
end

-- Writes `local <var> = { ... }` whole into the file: in place when it is there; otherwise just above the
-- file's return line, with <returned>.<field> = <var>. head: a comment line put above a new one.
local function replaceTable(path, var, block, field, head)
    local text = readFile(path);
    if (text == nil) then
        return false;
    end
    local opener = string.format('local %s = {', var);
    local s, e = string.find(text, opener, 1, true);
    if (s ~= nil) then
        local _, tableEnd = ctx.files.ParseTable(text, e + 1);
        text = string.sub(text, 1, s - 1) .. block .. string.sub(text, tableEnd + 1);
    else
        local rs, _, name = string.find(text, '\nreturn%s+([%w_]+)%s*;?%s*$');
        if (rs == nil) then
            return false;
        end
        text = string.sub(text, 1, rs) .. (head and (head .. '\n') or '') .. block .. ';\n' .. name .. '.' .. field .. ' = ' .. var .. ';\n\n'
            .. string.sub(text, rs + 1);
    end
    return write(path, text);
end

-- ---------------------------------------------------------------- pulling a LuAshitacast profile over

-- The sets and commands vanagear 0.1.20 and before kept beside the profile (config\addons\vanagear\sets
-- and commands), for this job.
local function oldFile(kind, job)
    local chunk = loadfile(string.format('%sconfig\\addons\\vanagear\\%s\\%s.lua', AshitaCore:GetInstallPath(), kind, job));
    if (chunk == nil) then return nil; end
    local ok, t = pcall(chunk);
    return (ok and type(t) == 'table') and t or nil;
end

-- The job's profile, made if it is not there yet: the player's LuAshitacast profile for the job pulled
-- over whole when there is one (its /lac commands now /vg), else the template. Then the sets and commands
-- vanagear kept beside it before go in. Returns the path and whether it was made now.
profile.Ensure = function(job, lacPath)
    local path = profile.Path(job);
    if (ashita.fs.exists(path)) then
        return path, false;
    end
    local text = (lacPath ~= nil) and readFile(lacPath) or nil;
    if (text ~= nil) then
        text = string.gsub(text, '/lac validate', '/vg packvalidate');
        text = string.gsub(text, '/luashitacast ', '/vg ');
        text = string.gsub(text, '/lac ', '/vg ');
    end
    -- no LuAshitacast profile to pull over: the job's template (templates\<JOB>.lua, its sections and
    -- handlers shaped for how the job plays), else the plain one
    local template = nil;
    if (text == nil) then
        template = readFile(profile.JobTemplatePath(job));
    end
    if (not write(path, text or template or profile.JobTemplate(ctx.state.PlayerName, job))) then
        return nil, false;
    end
    if (text ~= nil) then
        replaceTable(path, 'built', 'local built = {\n}', 'Built', builtHead);
        print(chat.header('vanagear') .. chat.message('Pulled your LuAshitacast profile for ' .. job .. ' over to ' .. path .. '.'));
    end
    -- your picks from vanagear 0.1.20 and before, slot by slot over whatever the profile has
    for setName, set in pairs(oldFile('sets', job) or {}) do
        if (type(setName) == 'string') and (type(set) == 'table') then
            for slot, piece in pairs(set) do
                profile.SetSlot(path, setName, slot, piece, true);
            end
        end
    end
    -- your commands from vanagear 0.1.20 and before
    local had = profile.ReadCommands(path) or {};
    local words = {};
    for word, lines in pairs(had) do words[word] = lines; end
    for word, lines in pairs(oldFile('commands', job) or {}) do
        if (type(lines) == 'string') then lines = { lines }; end
        if (type(word) == 'string') and (type(lines) == 'table') and (words[string.lower(word)] == nil) then
            words[string.lower(word)] = lines;
        end
    end
    replaceTable(path, 'commands', commandsText(words), 'Commands', commandsHead);
    return path, true;
end

-- ---------------------------------------------------------------- reading a profile

-- The job's profile written again from its template (/vg template): your sets and your commands carried
-- into the new file, everything else the template's (its sections, handlers and declared sets; built is
-- rewritten at the next rebuild). The old file is copied into backups\ first, every time, whatever the
-- backup setting; if anything after that fails the old file is put back. Returns the backup's path, or
-- nil and why. Lee, 24 Oct 2026.
profile.Retemplate = function(job)
    local path = profile.Path(job);
    local old = readFile(path);
    if (old == nil) then
        return nil, 'there is no ' .. job .. ' profile yet';
    end
    local template = readFile(profile.JobTemplatePath(job));
    if (template == nil) then
        return nil, 'vanagear has no template for ' .. job;
    end
    local p = profile.Run(path);
    if (p == nil) then
        return nil, 'your ' .. job .. ' profile does not load, so its sets cannot be read';
    end
    -- each of your sets as its own text in the old file, so it comes over exactly as written: lists of
    -- pieces by level, augments, comments (written out again, LuAshitacast's set writer would drop a list)
    local mine = {};
    for _, opener in ipairs({ 'local sets = {', 'local Sets = {', 'profile.Sets = {', 'local sets = T{', 'local Sets = T{', 'profile.Sets = T{' }) do
        local _, e = string.find(old, opener, 1, true);
        if (e ~= nil) then
            for _, key in ipairs(ctx.files.ParseTable(old, e + 1)) do
                if (mine[key.Name] == nil) then mine[key.Name] = string.sub(old, key.StartIndex, key.EndIndex); end
            end
            break;
        end
    end
    local words = (type(p.Commands) == 'table') and p.Commands or {};
    -- Keep Lua functions as source when replacing a template. Serializing the
    -- evaluated table would lose the functions and their comments.
    local scriptBlock = nil;
    local ss, se = string.find(old, 'profile.Scripts = {', 1, true);
    if (ss ~= nil) then
        local _, last = ctx.files.ParseTable(old, se + 1);
        if (last ~= nil) then scriptBlock = string.sub(old, ss, last); end
    end
    if (scriptBlock ~= nil) then
        local ts, te = string.find(template, 'profile.Scripts = {', 1, true);
        if (ts ~= nil) then
            local _, last = ctx.files.ParseTable(template, te + 1);
            if (last ~= nil) then template = string.sub(template, 1, ts - 1) .. scriptBlock .. string.sub(template, last + 1); end
        else
            local rs = string.find(template, '\nreturn profile', 1, true);
            if (rs ~= nil) then template = string.sub(template, 1, rs) .. scriptBlock .. ';\n' .. string.sub(template, rs + 1); end
        end
    end

    local saved = string.format('%s\\backups\\%s_%s.lua', base(), os.date('%Y.%m.%d_%H.%M.%S'), job);
    if (not write(saved, old)) then
        return nil, 'the backup could not be written, so nothing was changed';
    end
    local function undo(why)
        write(path, old);
        return nil, why .. '; your old profile is back';
    end
    if (not write(path, template)) then
        return undo('the template could not be written');
    end
    if (next(mine) ~= nil) and (not ctx.files.SaveSets(path, mine)) then
        return undo('your sets could not be written in');
    end
    if (next(words) ~= nil) and (not profile.WriteCommands(path, words)) then
        return undo('your commands could not be written in');
    end
    if (profile.Run(path) == nil) then
        return undo('the new file would not load');
    end
    return saved;
end

-- The built sets into the file's built table, whole. Only for the profile's own job: right after a job
-- change the sets in hand are still the last job's.
profile.WriteBuilt = function(built, job)
    if (ctx.profile == nil) or (not profile.IsOurs(ctx.profile.FilePath)) or (job ~= ctx.profile.VgJob) then
        return false;
    end
    if (not replaceTable(ctx.profile.FilePath, 'built', setsText('built', built), 'Built', builtHead)) then
        print(chat.header('vanagear') .. chat.error('Could not write the built sets into ' .. ctx.profile.FilePath .. '.'));
        return false;
    end
    return true;
end

-- ---------------------------------------------------------------- your commands

profile.WriteCommands = function(path, words)
    return replaceTable(path, 'commands', commandsText(words), 'Commands', commandsHead);
end

return profile;
