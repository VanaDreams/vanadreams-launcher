using System;
using System.Reflection;
using System.Runtime.Serialization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vanadreams.Services;

namespace Vanadreams.Tests
{
    [TestClass]
    public class PlayRefreshTests
    {
        [TestMethod]
        public void LoadingDuringPlayPreservesTheSelectedProfile()
        {
            // Exercise the actual event-handler destination without starting WPF or a game.
            // The guard must return before obtaining App.State or reading profiles from disk.
            var type = typeof(Profile).Assembly.GetType("Vanadreams.Pages.MenuPage", true);
            var page = FormatterServices.GetUninitializedObject(type);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var profile = new Profile { Path = @"C:\Games\profiles\current.ini" };
            type.GetField("_profile", flags).SetValue(page, profile);
            type.GetField("_playing", flags).SetValue(page, true);

            type.GetMethod("LoadProfile", flags).Invoke(page, null);

            Assert.AreSame(profile, type.GetField("_profile", flags).GetValue(page));
        }
    }
}
