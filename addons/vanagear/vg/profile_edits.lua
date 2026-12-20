local ctx = require('vg.context');
-- Player set edits, including the per-set undo history.
local files = require('vg.profile_files');
local base, backup = files.Folder, files.Backup;
local readFile, write = files.Read, files.Write;
local run, copy = files.Run, files.Copy;
local profile = {};

-- ---------------------------------------------------------------- writing your sets and the built ones

-- The name your file gives a set (Engaged for the built Tp_Default), or the name itself.
profile.FileName = function(name)
    return (ctx.vana.FileNames and ctx.vana.FileNames[name]) or name;
end

local setsOpeners = { 'local sets = {', 'local Sets = {', 'profile.Sets = {', 'local sets = T{', 'local Sets = T{', 'profile.Sets = T{' };

local function quote(piece)
    return string.format('%q', piece);
end

-- ---------------------------------------------------------------- undo

--[[
    Each change to one of your sets keeps that set's text from just before it, newest last, in
    profiles\<Name>_<id>\undo\<file> (at most 50). Undo puts the newest one for that set back, exactly as
    it was written, and takes it off the list, so a second Undo goes one change further back. Lee, 24
    Oct 2026: "make Undo undo only my last change" (the button had deleted the whole set).
]]--
local undoMax = 50;
local undoCache = {};

local function undoPath(path)
    return string.format('%s\\undo\\%s', base(), string.match(path, '[^\\]+$'));
end

local function readUndo(path)
    if (undoCache[path] == nil) then
        local chunk = loadfile(undoPath(path));
        local ok, list = false, nil;
        if (chunk ~= nil) then ok, list = pcall(chunk); end
        undoCache[path] = (ok and type(list) == 'table') and list or {};
    end
    return undoCache[path];
end

local function writeUndo(path, list)
    undoCache[path] = list;
    local lines = { 'return {' };
    for _, h in ipairs(list) do
        lines[#lines + 1] = string.format('    { set = %q, text = %s },', h.set, h.text and quote(h.text) or 'false');
    end
    lines[#lines + 1] = '};';
    return write(undoPath(path), table.concat(lines, '\n') .. '\n');
end

-- The set's own text in the file (Idle = { ... }), or false when the file has no such set.
local function setText(text, setName)
    for _, opener in ipairs(setsOpeners) do
        local _, e = string.find(text, opener, 1, true);
        if (e ~= nil) then
            for _, k in ipairs(ctx.files.ParseTable(text, e + 1)) do
                if (k.Name == setName) then return string.sub(text, k.StartIndex, k.EndIndex); end
            end
            return false;
        end
    end
    return false;
end

local function remember(path, text, setName)
    local list = readUndo(path);
    list[#list + 1] = { set = setName, text = setText(text, setName) };
    while (#list > undoMax) do table.remove(list, 1); end
    writeUndo(path, list);
end

profile.CanUndo = function(path, setName)
    for _, h in ipairs(readUndo(path)) do
        if (h.set == setName) then return true; end
    end
    return false;
end

-- Your last change to the set taken back. false when there is none to take back.
profile.Undo = function(path, setName)
    local list = readUndo(path);
    for i = #list, 1, -1 do
        if (list[i].set == setName) then
            local h = table.remove(list, i);
            writeUndo(path, list);
            backup(path);
            return ctx.files.SaveSets(path, { [setName] = h.text or false });
        end
    end
    return false;
end

--[[
    One slot of one of your sets in the file. piece nil takes the slot out (built fills it again). Only that
    slot's text changes. noBackup: during the pull-over, which is the first write of a new file.
]]--
profile.SetSlot = function(path, setName, slot, piece, noBackup)
    local text = readFile(path);
    if (text == nil) then
        return false;
    end
    local s, e;
    for _, opener in ipairs(setsOpeners) do
        s, e = string.find(text, opener, 1, true);
        if (s ~= nil) then break; end
    end
    if (s == nil) then
        return false;
    end
    local keys = ctx.files.ParseTable(text, e + 1);
    local entry = nil;
    for _, k in ipairs(keys) do
        if (k.Name == setName) then entry = k; end
    end
    if (entry == nil) and (piece == nil) then
        return true;
    end
    if (not noBackup) then
        backup(path);
        remember(path, text, setName);
    end
    if (entry == nil) then
        return ctx.files.SaveSets(path, { [setName] = { [slot] = piece } });
    end
    local open = string.find(text, '=', entry.StartIndex, true);
    open = open and string.find(text, '{', open, true) or nil;
    if (open == nil) or (open > entry.EndIndex) then
        -- the set is not written out as a table (Idle = sets.Base): written whole from what it reads as
        local p = run(path);
        local set = copy((p and p.Sets and p.Sets[setName]) or {});
        set[slot] = piece;
        return ctx.files.SaveSets(path, { [setName] = set });
    end
    local inner, innerEnd = ctx.files.ParseTable(text, open + 1);
    local found = nil;
    for _, k in ipairs(inner) do
        if (string.lower(k.Name) == string.lower(slot)) then found = k; end
    end
    if (found ~= nil) then
        if (piece == nil) then
            local after = found.EndIndex + 1;
            if (string.sub(text, after, after) == ',') then after = after + 1; end
            text = string.sub(text, 1, found.StartIndex - 1) .. string.gsub(string.sub(text, after), '^[ \t]*\r?\n', '', 1);
        else
            text = string.sub(text, 1, found.StartIndex - 1) .. slot .. ' = ' .. quote(piece) .. string.sub(text, found.EndIndex + 1);
        end
    elseif (piece ~= nil) then
        local last = inner[#inner];
        local head;
        if (last ~= nil) and (string.sub(text, last.EndIndex + 1, last.EndIndex + 1) ~= ',') then
            head = string.sub(text, 1, last.EndIndex) .. ',' .. string.sub(text, last.EndIndex + 1, innerEnd - 1);
        else
            head = string.sub(text, 1, innerEnd - 1);
        end
        text = head .. '    ' .. slot .. ' = ' .. quote(piece) .. ',\n    ' .. string.sub(text, innerEnd);
    end
    return write(path, text);
end

-- A whole set of yours into the file (Save what I'm wearing to this set), or out of it with set = false.
profile.SaveSet = function(path, setName, set)
    backup(path);
    local text = readFile(path);
    if (text ~= nil) then remember(path, text, setName); end
    return ctx.files.SaveSets(path, { [setName] = set });
end

return profile;
