using System;
using System.IO;

namespace Vanadreams.Services
{
    public static class ProfileClient
    {
        // A missing explicit selection must not display the version of a different installation.
        public static string SelectedRoot(Profile profile, Func<string> vanadreams,
            Func<Profile, string> other, Func<string> registered)
        {
            if (profile == null || profile.IsVanadreams) return vanadreams();
            if (profile.IsRetail) return RetailClientIsolation.ProfileRoot(profile);
            return GameRegistration.RootOf(profile.GameFolder) ?? other(profile) ?? registered();
        }

        public static string OtherGameRoot(Profile profile, string remembered)
        {
            var selected = GameRegistration.RootOf(profile?.GameFolder);
            if (GameRegistration.HasGame(selected)) return selected;
            return GameRegistration.HasGame(remembered) ? remembered : null;
        }

        public static bool Different(string play, string target) =>
            !string.IsNullOrWhiteSpace(play) && !GameRegistration.SameFolder(play, target);

        public static void RequirePatchTarget(string play, string target, ClientUpdate update)
        {
            // An external Chapter I update follows Play and never targets the main game archives.
            if (update?.ChapterOnlyExternal == true)
            {
                if (GameRegistration.SameFolder(play, update.Root)) return;
                throw new InvalidOperationException(UiText.T("The game folder changed. Refresh the update before patching."));
            }
            if (Different(play, target))
                throw new InvalidOperationException(UiText.F("Play uses {0}.\nPatch targets {1}.\nCheck the game folder in Profiles or use Install game to choose a destination.", play, target));
            if (update != null && !GameRegistration.SameFolder(update.Root, target))
                throw new InvalidOperationException(UiText.T("The game folder changed. Refresh the update before patching."));
        }
    }
}
