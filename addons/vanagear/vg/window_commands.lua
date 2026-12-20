local ctx = require('vg.context');
local ui = require('vg.window_ui');
local imgui, vd = ui.imgui, ui.vd;
local mine = require('vg.mine');
local commands = require('vg.commands');

local newWord = { '' };
local newLines = { '' };
local everyJob = { false };
-- The "Your commands" tab: one word that runs several game commands in order. Laid out as
-- numbered steps with examples to fill the form from (Ferrin, 18 Oct 2026: "the write your own
-- lines is confusing", "a tab of the whole screen with instructions and examples").
local examples = {
    { word = 'pull', lines = '/ja "Provoke" <t>', every = false,
      what = 'Provoke whatever you have targeted.' },
    { word = 'buffs', lines = '/ma "Haste" <me>\nwait 4\n/ma "Refresh" <me>', every = false,
      what = 'Cast Haste on yourself, wait 4 seconds, then Refresh.' },
    { word = 'warpout', lines = '/vg warp', every = true,
      what = 'Put on your Warp Ring, use it and give the slot back (any job).' },
    { word = 'lizard', lines = '/vg with lizard /ja "Bestial Loyalty" <me>', every = false,
      what = 'BST: wear your set called lizard (the jug) and use Bestial Loyalty.' },
    { word = 'chain', lines = '/pet "Brain Crush" <t>\nthen /pet "Tail Blow" <t>\nthen /ws "Cloudsplitter" <t>\nburst /pet "Fireball" <t>', every = false,
      what = 'BST skillchain: each step goes when the one before has landed; the burst goes at once.' },
    { word = 'foursong', lines = '/ja "Nightingale" <me>\nthen /ja "Troubadour" <me>\nthen /ma "Victory March" <me>\nthen /ma "Advancing March" <me>\nthen /ma "Blade Madrigal" <me>\nthen /ma "Valor Minuet IV" <me>', every = false,
      what = 'BRD: Nightingale, Troubadour, then four songs, each as soon as the one before has finished. Change the songs to yours.' },
    { word = 'sc', lines = '/ws "Savage Blade" <t>\nthen /ws "Savage Blade" <t>', every = true,
      what = 'Two weaponskills, the second as soon as the first has finished and the link gap has passed.' },
};
local defaults = require('vg.default_commands');
for _, word in ipairs({'fishing','fish','fishoff','petcall','petfight','petoff','call','loyal','reward','ammo','shoot','warp','endorsement','xp','holla'}) do
    examples[#examples+1] = { word=word, lines='lua\n' .. defaults[word], every=false,
        what='Lua: ' .. defaults[word]:match('[^\n]+') };
end


-- The "How to" tab (M402): what a command word's lines can do, chains, and for people who want
-- Lua, what a LuAshitacast profile can do on top. Plain text, no form.
local function renderHowTo()
    vd.Eyebrow('How to: your commands, chains and going further');
    imgui.TextWrapped('Everything here is done in the Your commands tab, which writes your commands into your job\'s profile '
        .. '(config\\addons\\vanagear\\profiles\\<Name>_<id>\\<JOB>.lua, its commands table; ALL.lua beside it for every job). '
        .. 'You never need Lua for a chain. Every /vg command is listed in the Your sets tab, under Commands.');
    imgui.Separator();

    vd.Eyebrow('1. A command word');
    imgui.TextWrapped('A word you choose runs its lines in order. Any game command is a line: /ja "Provoke" <t>, '
        .. '/ma "Cure IV" <stpc>, /ws "Savage Blade" <t>, /pet "Tail Blow" <t>, /vg wear Idle. Type /vg <word> or just /<word>.');
    imgui.BulletText('wait 3          pause three seconds before the next line');
    imgui.BulletText('/vg with <set> <command>   put one of your sets on, send the command, keep the set on until it lands');
    imgui.BulletText('/vg wear <set>  put one of your sets on and leave it on (/vg wear off)');
    imgui.Separator();

    vd.Eyebrow('2. A chain: steps that wait for each other');
    imgui.TextWrapped('A line that starts with "then" does not go until the action on the line before it has been seen to '
        .. 'start and then finish, plus the gap the server wants between links (3.3 seconds). A line that starts with '
        .. '"burst" goes the moment it finishes, with no gap. That is how a skillchain is timed without guessing waits.');
    imgui.Text('    /pet "Brain Crush" <t>');
    imgui.Text('    then /pet "Tail Blow" <t>');
    imgui.Text('    then /ws "Cloudsplitter" <t>');
    imgui.Text('    burst /pet "Fireball" <t>');
    imgui.TextWrapped('Brain Crush, then Tail Blow once it has landed (Fusion), then Cloudsplitter once that has landed '
        .. '(Light), then Fireball the moment Cloudsplitter finishes (the burst). The lines "then" can wait on are '
        .. '/ws, /ja, /ma and /pet. If a step never starts (no TP, no charges, out of range) or the target dies or '
        .. 'changes, the command stops and says why. /vg stop stops one by hand.');
    imgui.TextWrapped('What it does not do: it does not check TP, Ready charges or finishing moves before it starts. '
        .. 'Start it when you have them.');
    imgui.Separator();

    vd.Eyebrow('3. Your own sets in a command');
    imgui.TextWrapped('Make a set in the Your sets tab (or /vg save <name> from what you wear), then "/vg with <name> <command>" '
        .. 'wears it for that one action. For Beastmaster: /vg call <jug> and /vg loyal <jug> put the jug in the ammo '
        .. 'slot and call it; /vg jugs lists the ones you carry.');
    imgui.Separator();

    vd.Eyebrow('4. Going further: your profile in Lua');
    imgui.TextWrapped('Each job runs a profile file at config\\addons\\vanagear\\profiles\\<Name>_<id>\\<JOB>.lua (/vg edit opens it). '
        .. 'It holds the built sets (rewritten at each rebuild), your sets (what the window and /vg addset write), your commands, '
        .. 'and these functions, each called at that moment:');
    imgui.BulletText('OnLoad / OnUnload          when the profile starts and stops');
    imgui.BulletText('HandleDefault              every time nothing is in flight: idle, engaged, resting; chains tick here');
    imgui.BulletText('HandleCommand(args)        /vg fwd <word> ... reaches here: your own commands in Lua');
    imgui.BulletText('HandlePrecast / HandleMidcast   a spell: gear before it starts, gear while it casts');
    imgui.BulletText('HandleWeaponskill / HandleAbility / HandleItem   a weaponskill, job ability or item, as it goes off');
    imgui.BulletText('HandlePreshot / HandleMidshot   a ranged attack, before and during');
    imgui.TextWrapped('Inside them: gFunc.Equip(slot, item), gFunc.EquipSet(set), gFunc.ForceEquip, gFunc.LockSet, '
        .. 'gFunc.Disable/Enable(slot), gFunc.Message(text); and gData.GetPlayer() (job, level, TP, HPP), '
        .. 'gData.GetTarget(), gData.GetPet(), gData.GetAction() and gData.GetPetAction() (what is going off right now, '
        .. 'nil when nothing is), gData.GetBuffCount(id), gData.GetEquipment(), gData.GetAugment(). '
        .. 'A chain in Lua is a step list, a send, then watching GetAction until it comes back nil before the next send; '
        .. 'the "then" line above is exactly that, done for you.');
    imgui.TextWrapped('AshitaCore:GetChatManager():QueueCommand(1, "/ws \\"Savage Blade\\" <t>") sends any command from Lua.');
end

local function renderMine()
    vd.Eyebrow('Your commands: one word that runs several game commands, in order');
    imgui.TextWrapped('Make your own short command. You pick a word, then write the game commands it runs, one per line. '
        .. 'Afterwards typing /vg <word> (or just /<word>) runs them for you.');
    imgui.Separator();

    imgui.Text('1. The word you will type');
    imgui.SameLine(260);
    imgui.PushItemWidth(160);
    imgui.InputText('##vg_mine_word', newWord, 32);
    imgui.PopItemWidth();
    imgui.SameLine();
    imgui.TextDisabled(newWord[1] ~= '' and ('you will type /vg ' .. newWord[1]) or 'for example: pull');

    imgui.Text('2. The commands it runs, one per line');
    imgui.InputTextMultiline('##vg_mine_lines', newLines, 8192, { -1, 145 });
    imgui.TextWrapped('Any game command works: /ja "Provoke" <t>, /ma "Cure IV" <stpc>, /vg wear Idle. '
        .. 'A line "wait 3" waits 3 seconds before the next line. <t> is your target, <me> is you.');
    imgui.TextWrapped('A line "then /ws ..." goes once the action before it has finished (plus the link gap); '
        .. '"burst /pet ..." goes the moment it finishes. The How to tab explains chains.');

    imgui.TextWrapped('Start with lua on its own line to write a Lua command using vg and args. Only run code you trust.');
    imgui.Text('3. Which jobs can use it');
    imgui.SameLine(260);
    imgui.Checkbox('every job (leave it off for ' .. ((ctx.vana.Who and ctx.vana.Who.JobName) or 'this job') .. ' only)##vg_mine_all', everyJob);

    if (vd.Button('4. Save it', nil, true)) then
        local ok, word, file, err = mine.Add(newWord[1], mine.Split(newLines[1]), everyJob[1]);
        if (ok) then
            ui.note = (string.format('Saved. Type /vg %s to run it (kept in %s). It is listed in the Your sets tab under Commands.', word,
                (file == 'ALL') and 'ALL.lua, for every job' or ('your ' .. file .. ' profile')));
            newWord[1] = '';
            newLines[1] = '';
        else
            ui.note = (err or 'Give it a word (step 1) and at least one command (step 2).');
        end
    end
    if (ui.note ~= nil) then
        imgui.SameLine();
        imgui.TextDisabled(ui.note);
    end

    imgui.Separator();
    vd.Eyebrow('Examples');
    imgui.TextDisabled('Press Use to put an example in the boxes above, change it if you like, then Save.');
    for i, ex in ipairs(examples) do
        if (vd.SmallButton('Use##vg_ex_' .. i)) then
            newWord[1] = ex.word;
            newLines[1] = ex.lines;
            everyJob[1] = ex.every;
        end
        imgui.SameLine();
        imgui.Text('/vg ' .. ex.word);
        imgui.SameLine(170);
        imgui.TextDisabled(ex.what);
    end

    imgui.Separator();
    vd.Eyebrow('Your saved commands');
    local list = mine.List();
    local words = {};
    for word in pairs(list) do words[#words + 1] = word; end
    table.sort(words);
    if (#words == 0) then
        imgui.TextDisabled('None yet.');
    end
    for _, word in ipairs(words) do
        local entry = list[word];
        if (vd.SmallButton('Run##run_' .. word)) then
            mine.Run(word);
        end
        imgui.SameLine();
        if (vd.SmallButton('Change##edit_' .. word)) then
            newWord[1] = word;
            newLines[1] = table.concat(entry.lines, '\n');
            everyJob[1] = (entry.file == 'ALL');
        end
        imgui.SameLine();
        if (vd.SmallButton('Delete##del_' .. word)) then
            mine.Remove(word);
        end
        imgui.SameLine();
        imgui.Text('/vg ' .. word);
        imgui.SameLine();
        imgui.TextDisabled(table.concat(entry.lines, '  then  ') .. ((entry.file == 'ALL') and '   (every job)' or ''));
    end
    imgui.Separator();
    if (vd.Button('Open the folder')) then
        mine.OpenFolder();
    end
    imgui.SameLine();
    if (vd.Button('Read your profile again')) then
        commands.Vg({ 'reload' });
        ui.note = ('Read your profile again.');
    end
    imgui.SameLine();
    imgui.TextDisabled('Your commands are in your job\'s profile (its commands table), if you would rather write them by hand.');
    imgui.TextWrapped('Use a Lua example above or edit profile.Scripts in your job profile. See docs/LUA-COMMANDS.md for all functions.');
end

-- A /vg command chosen in the side bar: what it does, and for one of yours its lines and Run.
local function renderCommand(entry)
    vd.Eyebrow(entry[1]);
    imgui.TextWrapped(entry[2]);
    local own = mine.List()[string.match(entry[1], '^/vg (%S+)$') or ''];
    if (own ~= nil) then
        imgui.Separator();
        imgui.Text('Its lines:');
        for _, line in ipairs(own.lines) do imgui.BulletText(line); end
        if (vd.Button('Run it', nil, true)) then mine.Run(string.match(entry[1], '^/vg (%S+)$')); end
        imgui.SameLine();
        imgui.TextDisabled('Change or delete it in the Your commands tab.');
    else
        imgui.Separator();
        imgui.TextDisabled('Type it in chat or put it in a macro. Words in <> are yours to fill in; a | means pick one.');
    end
end


return { render = renderMine, help = renderHowTo, detail = renderCommand };
