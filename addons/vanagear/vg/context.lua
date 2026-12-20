-- One context per addon Lua state. Keep LuAshitacast globals at this boundary.
-- In particular, loading a job replaces gProfile and gSettings. Never cache those.
local host = _G;
local names = {
    data = 'gData', func = 'gFunc', equip = 'gEquip', files = 'gFileTools',
    state = 'gState', profile = 'gProfile', settings = 'gSettings',
    handlers = 'gCommandHandlers', stock = 'gVanaStock', vana = 'gVana',
};
local context = {};
local function current(_, key)
    local name = names[key];
    if name then return host[name]; end
end

-- Bind stable services once. The host lookup also lets a standalone module run in
-- a profile environment before startup. Job-specific references stay live.
context.Attach = function(engine)
    context.data, context.func, context.equip = engine.data, engine.func, engine.equip;
    context.files, context.state, context.handlers = engine.files, engine.state, engine.handlers;
end

-- The engine and existing custom profiles still read the same public table.
context.Start = function(core, state)
    context.core, context.vana = core, state;
    host.gVana = state;
end

return setmetatable(context, { __index = current });
