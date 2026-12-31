using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Vanadreams.Services
{
    public static class InstallationSafety
    {
        // OtherGameRoot is a registration history entry. Only profile selections
        // identify which games belong to another server.
        public static string[] ProtectedRoots(IEnumerable<Profile> profiles, string installRoot, string pinned)
        {
            return profiles.Where(p => !p.IsExample && !p.IsVanadreams)
                // A player may deliberately use the same existing client on two private servers.
                // A retail profile is always protected, even when a stale setting points at it.
                .Where(p => p.IsRetail || !GameRegistration.SameFolder(GameRegistration.RootOf(p.GameFolder),
                    string.IsNullOrWhiteSpace(installRoot) ? pinned : installRoot))
                .Select(p => p.IsRetail ? RetailClientIsolation.ProfileRoot(p) : GameRegistration.RootOf(p.GameFolder))
                .Where(r => !string.IsNullOrWhiteSpace(r) && Path.IsPathRooted(r))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        public static string[] OtherVersions(IEnumerable<Profile> profiles, Func<string, string> readVersion)
        {
            return profiles.Where(p => !p.IsExample && !p.IsVanadreams)
                .Select(p => new { p.Name, Root = p.IsRetail ? RetailClientIsolation.ProfileRoot(p) : GameRegistration.RootOf(p.GameFolder) })
                .Where(p => !string.IsNullOrWhiteSpace(p.Root) && Path.IsPathRooted(p.Root))
                .GroupBy(p => p.Root, StringComparer.OrdinalIgnoreCase)
                .Select(group => new { Version = readVersion(group.Key), Name = string.Join(", ", group.Select(p => p.Name).Distinct()) })
                .Where(p => !string.IsNullOrEmpty(p.Version))
                .Select(p => p.Name + " · " + p.Version).ToArray();
        }

        public static bool Separate(string root, IEnumerable<string> protectedRoots, bool checkTree = false) =>
            protectedRoots.All(other => RetailClientIsolation.IsSeparate(root, other, checkTree));

        public static string Choose(string registered, string installed, string pinned, IEnumerable<string> fallback,
            string[] protectedRoots, Func<string, bool> hasGame, Func<string, bool> fits)
        {
            // An explicit folder choice takes precedence over automatic install selection.
            if (!string.IsNullOrWhiteSpace(pinned) && hasGame(pinned) && Separate(pinned, protectedRoots))
                return pinned;
            // A missing or unsafe install needs repair, never a fallback to retail.
            if (!string.IsNullOrWhiteSpace(installed))
                return hasGame(installed) && Separate(installed, protectedRoots) ? installed : null;
            return GameRegistration.Choose(registered, fallback,
                root => hasGame(root) && Separate(root, protectedRoots), fits);
        }

        // Leave another game's registration in place. Play handles a temporary switch and restore.
        public static bool DeferRegistration()
        {
            return RetailClientIsolation.GameProcessActive() || GameRegistration.HasExistingRegistration();
        }
    }
}
