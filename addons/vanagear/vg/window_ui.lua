-- Shared localized controls and feedback for the /vg tabs.
local locale = require('vg.i18n');
local imgui = locale.ImGui(require('imgui'));
local vd = locale.Style(require('vdstyle'));

return { imgui = imgui, vd = vd, locale = locale };
