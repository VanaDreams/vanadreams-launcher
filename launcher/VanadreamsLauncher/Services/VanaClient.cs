using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Vanadreams.Services
{
    /// <summary>
    /// VanaClient, the third way to play Vanadreams: a game program written from scratch that only reads the game's
    /// files. The rules are in Seeder, "VanaClient in the launcher: contract"; the examples are in
    /// launcher\contracts\vanaclient.
    ///
    /// Each profile has a folder of its own with VanaClient's settings, mods and a game folder made of links to the
    /// real one. VanaClient plays through those links, but its updater refuses to write through one, so the retail
    /// update its login screen offers cannot change the game Ashita and VanaCore use. It writes macros into the
    /// game's USER folder, so that one is a copy of its own and never a link.
    /// </summary>
    public static class VanaClient
    {
        public const string ClientId = "vanaclient";
        /// <summary>Only VanaClient's own release page; the hash then says it is the exact file that was tried.</summary>
        public const string OfficialReleases = "https://github.com/lenonk/vana-client/releases/download/";

        private const string FolderName = "VanaClient";
        private const string VersionFile = ".vanadreams-version";
        private const string LinkedFile = ".links-to";
        private const string UserFolder = "USER";
        // The game's own working folders: VanaClient gets its own, never a link to the player's
        private static readonly HashSet<string> NotLinked = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { UserFolder, "TEMP" };

        public static string Root => Path.Combine(LauncherSettings.DataFolder, FolderName);
        public static string Exe(string root) => Path.Combine(root, "vana-client.exe");
        public static string ProfileFolder(string root, Profile profile) => Path.Combine(root, "profiles", profile.Id);
        public static string SettingsPath(string root, Profile profile) => Path.Combine(ProfileFolder(root, profile), "config.json");

        /// <summary>The installed version, or null when it is not there, not finished, or antivirus took it.</summary>
        public static string InstalledVersion(string root)
        {
            try
            {
                var marker = Path.Combine(root, VersionFile);
                if (!File.Exists(marker) || !File.Exists(Exe(root))) return null;
                var v = File.ReadAllText(marker).Trim();
                return v.Length == 0 ? null : v;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        /// <summary>True when a VanaClient started from this folder is still open. Windows keeps a running program's file from being written.</summary>
        public static bool IsRunning(string root)
        {
            if (!File.Exists(Exe(root))) return false;
            try { using (File.Open(Exe(root), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite)) { } }
            catch (IOException) { return true; }
            catch (UnauthorizedAccessException) { return true; }
            return false;
        }

        // ---- install and remove ----

        /// <summary>Put this release in VanaClient's folder, unless that exact file is there already. Settings, mods and macros stay.</summary>
        public static async Task InstallAsync(Downloader downloader, string downloadsFolder, string root, ClientRelease release,
            IProgress<DownloadProgress> progress = null, CancellationToken ct = default(CancellationToken))
        {
            // the file itself is checked, not only the version: VanaClient can replace its own program
            if (InstalledVersion(root) == release.Version && await Task.Run(() => release.Matches(Exe(root))).ConfigureAwait(false)) return;
            if (IsRunning(root)) throw new IOException(UiText.T(CloseFirst));
            var file = Path.Combine(downloadsFolder, "vana-client-" + release.Version + ".exe");
            if (!await Task.Run(() => release.Matches(file)).ConfigureAwait(false))
            {
                await downloader.DownloadFileAsync(release.Url, file, progress, "VanaClient " + release.Version, release.Size, ct).ConfigureAwait(false);
                if (!await Task.Run(() => release.Matches(file)).ConfigureAwait(false))
                {
                    File.Delete(file);
                    throw new InvalidDataException(UiText.T(WrongFile));
                }
            }
            ct.ThrowIfCancellationRequested();
            await Task.Run(() =>
            {
                Directory.CreateDirectory(root);
                var marker = Path.Combine(root, VersionFile);
                if (File.Exists(marker)) File.Delete(marker);   // back only once the program is in place
                File.Copy(file, Exe(root), true);
                File.WriteAllText(marker, release.Version, new UTF8Encoding(false));
            }).ConfigureAwait(false);
            try { File.Delete(file); } catch (Exception ex) { Log.Warn("VanaClient download not cleared: " + ex.Message); }
            Log.Info("VanaClient " + release.Version + " installed in " + root);
        }

        /// <summary>
        /// VanaClient's folder to the Recycle Bin, and nothing else. The links to the game are taken out first, so
        /// emptying the folder can never reach the game itself.
        /// </summary>
        public static void Remove(string root)
        {
            if (!Directory.Exists(root)) return;
            if (!string.Equals(Path.GetFileName(root.TrimEnd('\\')), FolderName, StringComparison.OrdinalIgnoreCase) ||
                (!File.Exists(Path.Combine(root, VersionFile)) && !File.Exists(Exe(root))))
                throw new InvalidOperationException("Not a VanaClient folder: " + root);
            if (IsRunning(root)) throw new IOException(UiText.T(CloseFirst));
            Unlink(root);
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(root, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            Log.Info("VanaClient removed from " + root);
        }

        private static bool IsLink(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

        /// <summary>Take out every folder link below this folder, without going through one. Throws rather than leave one behind.</summary>
        public static void Unlink(string folder)
        {
            foreach (var dir in Directory.GetDirectories(folder))
            {
                if (IsLink(dir)) Directory.Delete(dir, false);   // the link only; what it points at stays
                else Unlink(dir);
            }
        }

        // ---- the game folder it plays from ----

        /// <summary>
        /// The folder VanaClient is told is the game: the real game's folders as links, and copies of the loose files
        /// beside them, brought up to date on every Play. The player's macros are copied in once, when it is made.
        /// </summary>
        public static string PrepareGame(string profileFolder, string gameRoot)
        {
            var mine = Path.Combine(profileFolder, "game");
            var real = ClientInstall.GameFolder(gameRoot);
            var front = ClientInstall.GameFolder(mine);
            var note = Path.Combine(profileFolder, LinkedFile);
            var target = Path.GetFullPath(gameRoot).TrimEnd('\\');
            if (Directory.Exists(mine) && (!File.Exists(note) || !string.Equals(File.ReadAllText(note), target, StringComparison.OrdinalIgnoreCase)))
                Unlink(mine);   // the profile plays another copy of the game now
            Directory.CreateDirectory(front);
            File.WriteAllText(note, target, new UTF8Encoding(false));

            var folders = Directory.GetDirectories(real).Select(Path.GetFileName).Where(n => !NotLinked.Contains(n)).ToList();
            foreach (var dir in Directory.GetDirectories(front))
                if (IsLink(dir) && !folders.Contains(Path.GetFileName(dir), StringComparer.OrdinalIgnoreCase)) Directory.Delete(dir, false);
            foreach (var name in folders) Link(Path.Combine(front, name), Path.Combine(real, name));
            if (Directory.Exists(ClientInstall.ViewerFolder(gameRoot))) Link(ClientInstall.ViewerFolder(mine), ClientInstall.ViewerFolder(gameRoot));

            var files = Directory.GetFiles(real);
            foreach (var file in files)
            {
                var copy = Path.Combine(front, Path.GetFileName(file));
                var a = new FileInfo(file);
                var b = new FileInfo(copy);
                if (!b.Exists || a.Length != b.Length || a.LastWriteTimeUtc != b.LastWriteTimeUtc)
                {
                    File.Copy(file, copy, true);
                    File.SetAttributes(copy, FileAttributes.Normal);   // a read-only one could not be brought up to date
                }
            }
            // what a refused update left beside them
            foreach (var extra in Directory.GetFiles(front).Where(f => !File.Exists(Path.Combine(real, Path.GetFileName(f))))) File.Delete(extra);

            var user = Path.Combine(front, UserFolder);
            if (!Directory.Exists(user))
            {
                // finished under another name first, so a copy that stops half way is made again
                var half = user + ".new";
                if (Directory.Exists(half)) Directory.Delete(half, true);
                CopyFolder(Path.Combine(real, UserFolder), half);
                Directory.Move(half, user);
            }
            return mine;
        }

        private static void CopyFolder(string from, string to)
        {
            Directory.CreateDirectory(to);
            if (!Directory.Exists(from)) return;
            foreach (var file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)), true);
            foreach (var dir in Directory.GetDirectories(from)) CopyFolder(dir, Path.Combine(to, Path.GetFileName(dir)));
        }

        /// <summary>A folder link (a junction, which needs no administrator). An ordinary folder in its place is an error: VanaClient's updater could write there.</summary>
        private static void Link(string link, string target)
        {
            if (Directory.Exists(link))
            {
                if (IsLink(link)) return;
                throw new IOException("Expected a link, found a folder: " + link);
            }
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c mklink /J \"" + link + "\" \"" + target + "\"")
            { UseShellExecute = false, CreateNoWindow = true };
            using (var p = Process.Start(psi)) p.WaitForExit();
            if (!Directory.Exists(link) || !IsLink(link)) throw new IOException("Windows could not link " + link + " to " + target);
        }

        // ---- settings ----

        /// <summary>
        /// Write the lines the launcher owns: the server, the name and the game folder. Never a password. The window is
        /// written once, when the file is made. False when nothing needed changing.
        /// </summary>
        public static bool ApplySettings(Dictionary<string, object> config, bool isNew, Profile profile, string user, string gameFolder)
        {
            var before = Json.Stringify(config);
            var server = LoaderCommand.Current(profile.Command.Server);
            user = (user ?? "").Trim();
            if (user.Length == 0) user = Json.Str(config, "username", "");
            if (!string.Equals(Json.Str(config, "server", "").Trim(), server, StringComparison.OrdinalIgnoreCase) || Json.Str(config, "username", "") != user)
            {
                // a remembered password belongs to one server and name: take the one VanaClient kept for these, or none
                var kept = Json.List(config.ContainsKey("logins") ? config["logins"] : null).Select(Json.Obj).FirstOrDefault(l => l != null &&
                    string.Equals(Json.Str(l, "server", "").Trim(), server, StringComparison.OrdinalIgnoreCase) && Json.Str(l, "username", "") == user);
                config["server"] = server;
                config["username"] = user;
                config["remember_password"] = Json.Bool(kept, "remember_password");
                config["saved_password"] = Json.Str(kept, "saved_password", "");
                config["trust_computer"] = Json.Bool(kept, "trust_computer");
                config["trust_token"] = Json.Str(kept, "trust_token", "");
            }
            config["game_dir"] = gameFolder;
            if (isNew)
            {
                // the same numbered window settings the game itself keeps in Windows
                var tool = new Dictionary<string, object>();
                if (profile.Mode != WindowMode.Registry) tool["0034"] = (int)profile.Mode;
                if (profile.Width > 0 && profile.Height > 0) { tool["0001"] = profile.Width; tool["0002"] = profile.Height; }
                if (profile.MenuWidth > 0 && profile.MenuHeight > 0) { tool["0037"] = profile.MenuWidth; tool["0038"] = profile.MenuHeight; }
                if (tool.Count > 0) config["tool"] = tool;
            }
            return Json.Stringify(config) != before;
        }

        /// <summary>Everything one Play needs in the profile's folder. Returns the settings file VanaClient is pointed at.</summary>
        public static string Prepare(string root, Profile profile, string user, string gameRoot)
        {
            var folder = ProfileFolder(root, profile);
            Directory.CreateDirectory(Path.Combine(folder, "mods"));   // there, or VanaClient shares the mods of one the player has already
            var game = PrepareGame(folder, gameRoot);
            var path = SettingsPath(root, profile);
            var config = File.Exists(path) ? Json.ParseObject(File.ReadAllText(path)) : null;
            if (config == null && File.Exists(path)) File.Copy(path, path + ".bad", true);   // unreadable: kept aside, as VanaClient does
            var isNew = config == null;
            if (isNew) config = new Dictionary<string, object>();
            if (ApplySettings(config, isNew, profile, user, game)) File.WriteAllText(path, Json.Stringify(config), new UTF8Encoding(false));
            return path;
        }

        // ---- start ----

        /// <summary>
        /// Start VanaClient at its login screen and wait for its window. False when it closed or never showed one. It
        /// writes only in its own folder, so it never needs to run as administrator.
        /// </summary>
        public static async Task<bool> StartAsync(string root, string settings, string version)
        {
            var psi = new ProcessStartInfo(Exe(root)) { WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true };
            psi.EnvironmentVariables["FFXI_CONFIG"] = settings;
            // "the newest release" is the one we chose, so it does not offer to replace itself
            psi.EnvironmentVariables["VANA_RELEASE_API"] = "https://api.github.com/repos/lenonk/vana-client/releases/tags/v" + version;
            using (var p = Process.Start(psi))
            {
                for (var i = 0; i < 120; i++)
                {
                    await Task.Delay(500).ConfigureAwait(false);
                    p.Refresh();
                    if (p.HasExited)
                    {
                        Log.Warn("VanaClient closed with " + p.ExitCode.ToString(CultureInfo.InvariantCulture));
                        return false;
                    }
                    if (p.MainWindowHandle != IntPtr.Zero) return true;
                }
            }
            return false;
        }

        // ---- what the player is told (Seeder contract, "What the player sees") ----

        public const string WrongFile = "VanaClient didn't download correctly, so it was not installed. Try again.";
        public const string CloseFirst = "VanaClient is still running. Close it, then try again.";
        public const string Starting = "Starting VanaClient… Type your password there to log in.";
        public const string GameFiles = "VanaClient could not open the game files. Use Install game to check them.";
        public const string DidNotOpen = "VanaClient did not open. You can switch this profile back to Ashita.";
    }
}
