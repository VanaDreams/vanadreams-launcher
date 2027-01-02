-- What the Gambits and Gear windows both draw with: a box in a list, a row of pills that wraps, and a hint.
local imgui = require('imgui');
local vd = require('vdstyle');

local controls = {};

local function tip(text)
    if text and imgui.IsItemHovered() then imgui.SetTooltip(text); end
end
controls.tip = tip;

-- Cut to fit, with dots, so long words never run into the next column.
local function fitted(text, width)
    if imgui.CalcTextSize(text) <= width then return text, false; end
    repeat text = text:sub(1, -2); until #text <= 1 or imgui.CalcTextSize(text .. '...') <= width;
    return text .. '...', true;
end
controls.fitted = fitted;

-- A box in a list: dark, gold when picked, faded when it does nothing now.
function controls.cell(label, key, width, picked, faded, hint, centred)
    local C = vd.colors;
    local back, words = picked and C.gold or C.boxmid, picked and C.ink or C.cream;
    imgui.PushStyleColor(ImGuiCol_Button, back);
    imgui.PushStyleColor(ImGuiCol_ButtonHovered, picked and C.goldsoft or C.velvet);
    imgui.PushStyleColor(ImGuiCol_ButtonActive, C.goldsoft);
    imgui.PushStyleColor(ImGuiCol_Text, { words[1], words[2], words[3], faded and 0.5 or 1 });
    imgui.PushStyleVar(ImGuiStyleVar_ButtonTextAlign, { centred and 0.5 or 0, 0.5 });
    imgui.PushStyleVar(ImGuiStyleVar_FramePadding, { 8, 4 });
    local text, short = fitted(label, width - 16);
    local clicked = imgui.Button(text .. '##' .. key, { width, 0 });
    imgui.PopStyleVar(2);
    imgui.PopStyleColor(4);
    tip(hint or (short and label) or nil);
    return clicked;
end

-- A row of pills that wraps, the picked one gold.
function controls.pills(options, current, key, width)
    local picked, used = nil, 0;
    for i, o in ipairs(options) do
        local w = imgui.CalcTextSize(o[2]) + 24;
        if i > 1 and used + w + 8 <= width then imgui.SameLine(); used = used + w + 8; else used = w; end
        if vd.Button(o[2] .. '##' .. key .. tostring(o[1]), nil, o[1] == current) then picked = o[1]; end
    end
    return picked;
end

return controls;
