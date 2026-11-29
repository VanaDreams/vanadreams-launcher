using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vanadreams.Services;

namespace Vanadreams.Tests
{
    [TestClass]
    public class AddonGuardTests
    {
        private string _dir;

        [TestInitialize]
        public void Setup()
        {
            _dir = Path.Combine(Path.GetTempPath(), "vdl-guard-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [TestCleanup]
        public void Cleanup() { try { Directory.Delete(_dir, true); } catch { } }

        // atom0s' casper v1.0 (Ashita-v4beta addons/casper/casper.lua): players only.
        private const string Casper1 = @"addon.name = 'casper';
require 'common';
ashita.events.register('packet_in', 'packet_in', function (e)
    if (e.id ~= 0x000D) then return; end
    local ent = GetEntity(struct.unpack('H', e.data_modified, 0x08 + 1));
    if (ent ~= nil) then
        ent.Render.Flags0 = bit.bor(ent.Render.Flags0, 0x40);
    end
end);";

        // The parts of Casper2 1.0 that matter: the same bit, set on NPC and monster updates too.
        private const string Casper2 = @"addon.name = 'Casper2';
local FLAG_NOCOLLIDE = 0x40;
local PKT_CHAR_PC   = 0x000D;
local PKT_CHAR_NPC  = 0x000E;
local function ghost_npc(index)
    local ent = GetEntity(index);
    local flags = ent.Render.Flags0;
    if (bit.band(flags, FLAG_NOCOLLIDE) == 0) then
        ent.Render.Flags0 = bit.bor(flags, FLAG_NOCOLLIDE);
    end
end
ashita.events.register('packet_in', 'casper2_packet_in', function (e)
    if (e.id == PKT_CHAR_NPC) then ghost_npc(struct.unpack('H', e.data, 0x08 + 1)); end
end);";

        // lorand-ffxi/addons AutoWS.lua: the WS command is built in one place and sent after a TP test in another.
        private const string LorandAutoWs = @"ws_cmd = ('/ws ""%s"" <t>'):format(arg_str)
windower.register_event('prerender', function()
    local player = windower.ffxi.get_player()
    if player.status == 1 then
            if player.vitals.tp > 999 then
                local mob = windower.ffxi.get_mob_by_target('t')
                if mob and mob.hpp < hp_lt then
                            windower.send_command(('input %s'):format(ws_cmd))
                end
            end
    end
end)";

        private const string AshitaAutoWs = @"addon.name = 'wsbot';
ashita.events.register('d3d_present', 'present', function ()
    local party = AshitaCore:GetMemoryManager():GetParty();
    if (party:GetMemberTP(0) >= 1000) then
        AshitaCore:GetChatManager():QueueCommand(1, '/ws ""Savage Blade"" <t>');
    end
end);";

        // A LuAshitacast profile that picks gear by TP and has a manual WS macro: allowed.
        private const string NormalProfile = @"local profile = {};
profile.HandleDefault = function()
    local player = gData.GetPlayer();
    if (player.TP >= 1000) then gFunc.EquipSet(sets.TP_High); end
end
profile.HandleCommand = function(args)
    if (args[1] == 'ws') then AshitaCore:GetChatManager():QueueCommand(1, '/ws ""Savage Blade"" <t>'); end
end
return profile;";

        private const string AutoProfile = @"local profile = {};
profile.HandleDefault = function()
    local player = gData.GetPlayer();
    if (player.Status == 'Engaged' and player.TP >= 1000) then
        AshitaCore:GetChatManager():QueueCommand(-1, '/ws ""Savage Blade"" <t>');
    end
end
return profile;";

        private void Addon(string name, string text)
        {
            var dir = Path.Combine(_dir, "addons", name);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, name + ".lua"), text);
        }

        [TestMethod]
        public void Casper2_is_caught_by_what_it_does_and_casper_is_not()
        {
            int line;
            Assert.IsNull(AddonGuard.Check(Casper1, out line));
            Assert.AreEqual(AddonGuard.NpcCollision, AddonGuard.Check(Casper2, out line));
            Assert.AreEqual(4, line);
        }

        [TestMethod]
        public void Auto_weaponskill_is_caught_and_a_manual_ws_command_or_tp_gear_is_not()
        {
            int line;
            Assert.AreEqual(AddonGuard.AutoWeaponskill, AddonGuard.Check(LorandAutoWs, out line));
            Assert.AreEqual(5, line);
            Assert.AreEqual(AddonGuard.AutoWeaponskill, AddonGuard.Check(AshitaAutoWs, out line));
            Assert.AreEqual(AddonGuard.AutoWeaponskill, AddonGuard.Check(AutoProfile, out line));
            Assert.IsNull(AddonGuard.Check(NormalProfile, out line));
            Assert.IsNull(AddonGuard.Check("", out line));
        }

        [TestMethod]
        public void Scan_finds_renamed_copies_names_and_profiles_and_leaves_the_rest()
        {
            Addon("casper", Casper1);
            Addon("ghost", Casper2);                 // renamed Casper2
            Addon("AutoWS", "-- empty");             // blocked by name alone
            Addon("Casper-2", "-- empty");           // name compared without '-'
            Addon("wsbot", AshitaAutoWs);
            Addon("distance", "-- addon");
            Addon("mything", "-- mine");
            Directory.CreateDirectory(Path.Combine(_dir, "addons", "libs"));
            File.WriteAllText(Path.Combine(_dir, "addons", "libs", "x.lua"), AshitaAutoWs);
            var lac = Path.Combine(_dir, "config", "addons", "luashitacast", "Ferrin_123");
            Directory.CreateDirectory(lac);
            File.WriteAllText(Path.Combine(lac, "WAR.lua"), AutoProfile);
            File.WriteAllText(Path.Combine(lac, "WHM.lua"), NormalProfile);

            var found = AddonGuard.Scan(_dir, new Dictionary<string, string> { ["mything"] = "Test reason." });
            CollectionAssert.AreEquivalent(new[] { "AutoWS", "Casper-2", "ghost", "mything", "WAR.lua", "wsbot" }, found.Select(f => f.Name).ToList());
            Assert.AreEqual("Test reason.", found.Single(f => f.Name == "mything").Reason);
            Assert.IsTrue(found.Single(f => f.Name == "WAR.lua").IsProfile);
        }

        [TestMethod]
        public void Quarantine_moves_without_deleting_and_never_overwrites()
        {
            Addon("Casper2", Casper2);
            var lac = Path.Combine(_dir, "config", "addons", "luashitacast", "Ferrin_123");
            Directory.CreateDirectory(lac);
            File.WriteAllText(Path.Combine(lac, "WAR.lua"), AutoProfile);
            Directory.CreateDirectory(Path.Combine(_dir, AddonGuard.QuarantineFolderName, "Casper2"));   // left from an earlier Play

            var found = AddonGuard.Scan(_dir);
            var stuck = AddonGuard.Quarantine(_dir, found, new DateTime(2026, 11, 29, 14, 0, 0));
            Assert.AreEqual(0, stuck.Count);
            Assert.IsFalse(Directory.Exists(Path.Combine(_dir, "addons", "Casper2")));
            Assert.IsTrue(File.Exists(Path.Combine(_dir, AddonGuard.QuarantineFolderName, "Casper2-20261129-140000", "Casper2.lua")));
            Assert.IsTrue(File.Exists(Path.Combine(_dir, AddonGuard.QuarantineFolderName, "luashitacast", "Ferrin_123", "WAR.lua")));
            Assert.IsTrue(File.Exists(Path.Combine(_dir, AddonGuard.QuarantineFolderName, "README.txt")));
            Assert.AreEqual(0, AddonGuard.Scan(_dir).Count);
            StringAssert.Contains(AddonGuard.Sentence(found, _dir), "Casper2");
            Assert.IsNull(AddonGuard.Sentence(new List<BlockedAddon>(), _dir));
        }

        [TestMethod]
        public void Catalog_reads_blocked_addon_names()
        {
            var cat = Catalog.Parse(@"{ ""schema"": 1, ""blockedAddons"": [ { ""name"": ""casper2"", ""reason"": ""No NPC ghosting."" }, ""autows"" ], ""items"": [] }");
            Assert.AreEqual("No NPC ghosting.", cat.BlockedAddons["Casper2"]);
            Assert.IsTrue(cat.BlockedAddons.ContainsKey("autows"));
        }
    }
}
