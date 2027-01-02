using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Vanadreams.Services
{
    /// <summary>The one VanaCore version the catalogue names, and whether players are offered it ("vanacore" in catalog.json).</summary>
    public sealed class VanaCoreRelease
    {
        /// <summary>Only VanaCore's own release page; the hash then says it is the exact file that was tried.</summary>
        public const string OfficialReleases = "https://github.com/CatsAndBoats/VanaCore/releases/download/";

        public bool Enabled { get; set; }
        public string Version { get; set; }
        public string Url { get; set; }
        public string Sha256 { get; set; }
        public long Size { get; set; }

        /// <summary>The catalogue's entry, or null when it is missing or not complete enough to install from.</summary>
        public static VanaCoreRelease Parse(Dictionary<string, object> d)
        {
            if (d == null) return null;
            var r = new VanaCoreRelease
            {
                Enabled = Json.Bool(d, "enabled"),
                Version = (Json.Str(d, "version") ?? "").Trim(),
                Url = (Json.Str(d, "url") ?? "").Trim(),
                Sha256 = (Json.Str(d, "sha256") ?? "").Trim(),
                Size = Json.Long(d, "size"),
            };
            var usable = r.Version.Length > 0 && r.Version.All(c => char.IsLetterOrDigit(c) || c == '.' || c == '-') &&
                         r.Url.StartsWith(OfficialReleases, StringComparison.Ordinal) &&
                         r.Sha256.Length == 64 && r.Sha256.All(Uri.IsHexDigit) && r.Size > 0;
            return usable ? r : null;
        }
    }

    public enum VanaCoreOutcome { GameOpened, LoginRefused, ServerUnreachable, GameFiles, DidNotOpen }

    /// <summary>
    /// VanaCore, the second way to play Vanadreams (VL-21). The rules are in Seeder, "VanaCore in the launcher: contract";
    /// the examples are in launcher\contracts\vanacore.
    ///
    /// It lives in a folder of its own beside the launcher's settings and runs the game straight from the folder it is
    /// told, so Windows' registration, Ashita and its settings are never touched. The launcher owns only the lines
    /// WriteSettings sets; everything else in VanaCore's settings is the player's.
    /// </summary>
    public static class VanaCore
    {
        public const string ClientId = "vanacore";
        private const string VersionFile = ".vanadreams-version";
        private const string FolderName = "VanaCore";

        // Files the release ships that the player also edits: written once, never again by an update.
        private static readonly HashSet<string> PlayersOwn = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"scripts\boot.txt", "vanacore.ini" };

        public static string Root => Path.Combine(LauncherSettings.DataFolder, FolderName);
        public static string Exe(string root) => Path.Combine(root, "VanaCore.exe");

        /// <summary>The installed version, or null when it is not there, not finished, or antivirus took a file it needs.</summary>
        public static string InstalledVersion(string root)
        {
            try
            {
                var marker = Path.Combine(root, VersionFile);
                if (!File.Exists(marker) || !File.Exists(Exe(root)) || !File.Exists(Path.Combine(root, "VanaCore.Core.dll")) ||
                    !File.Exists(Path.Combine(root, "LuaCore.dll"))) return null;
                var v = File.ReadAllText(marker).Trim();
                return v.Length == 0 ? null : v;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        /// <summary>True when a game or a login started from this folder is still running, so its files cannot be replaced or removed.</summary>
        public static bool IsRunning(string root)
        {
            // Windows keeps a loaded program's file from being opened for writing
            foreach (var name in new[] { "VanaCore.exe", "VanaCore.Core.dll" })
            {
                var path = Path.Combine(root, name);
                if (!File.Exists(path)) continue;
                try { using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite)) { } }
                catch (IOException) { return true; }
                catch (UnauthorizedAccessException) { return true; }
            }
            return false;
        }

        // ---- install and remove ----

        /// <summary>
        /// Put this release in VanaCore's folder, unless it is there already. The download is checked against the
        /// catalogue before anything is unpacked. The player's settings, addons and boot script stay as they are.
        /// </summary>
        public static async Task InstallAsync(Downloader downloader, string downloadsFolder, string root, VanaCoreRelease release,
            IProgress<DownloadProgress> progress = null, CancellationToken ct = default(CancellationToken))
        {
            if (InstalledVersion(root) == release.Version) return;
            var zip = Path.Combine(downloadsFolder, "VanaCore-" + release.Version + ".zip");
            if (!await Task.Run(() => Matches(zip, release)).ConfigureAwait(false))
            {
                await downloader.DownloadFileAsync(release.Url, zip, progress, "VanaCore " + release.Version, release.Size, ct).ConfigureAwait(false);
                if (!await Task.Run(() => Matches(zip, release)).ConfigureAwait(false))
                {
                    File.Delete(zip);
                    throw new InvalidDataException(UiText.T(WrongFile));
                }
            }
            ct.ThrowIfCancellationRequested();
            await Task.Run(() => Unpack(zip, root, release.Version)).ConfigureAwait(false);
            try { File.Delete(zip); } catch (Exception ex) { Log.Warn("VanaCore download not cleared: " + ex.Message); }
            Log.Info("VanaCore " + release.Version + " installed in " + root);
        }

        private static bool Matches(string file, VanaCoreRelease release) =>
            File.Exists(file) && new FileInfo(file).Length == release.Size &&
            string.Equals(ClientInstall.Sha256Of(file), release.Sha256, StringComparison.OrdinalIgnoreCase);

        /// <summary>Unpack beside the folder first, so a full disk or a broken zip never leaves half a VanaCore behind.</summary>
        public static void Unpack(string zip, string root, string version)
        {
            if (IsRunning(root)) throw new IOException(UiText.T(CloseFirst));
            var staging = root + ".new";
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            try
            {
                var files = Downloader.ExtractZipOverwrite(zip, staging, stripTopFolder: true);
                if (!File.Exists(Exe(staging))) throw new InvalidDataException(UiText.T(WrongFile));
                var marker = Path.Combine(root, VersionFile);
                if (File.Exists(marker)) File.Delete(marker);   // back only once every file is in place
                foreach (var rel in files)
                {
                    var target = Path.Combine(root, rel);
                    if (PlayersOwn.Contains(rel) && File.Exists(target)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Copy(Path.Combine(staging, rel), target, true);
                }
                File.WriteAllText(marker, version, new UTF8Encoding(false));
            }
            finally
            {
                try { if (Directory.Exists(staging)) Directory.Delete(staging, true); }
                catch (Exception ex) { Log.Warn("VanaCore staging folder not cleared: " + ex.Message); }
            }
        }

        /// <summary>VanaCore's folder to the Recycle Bin, and nothing else. Only ever a folder this launcher installed.</summary>
        public static void Remove(string root)
        {
            if (!Directory.Exists(root)) return;
            if (!string.Equals(Path.GetFileName(root.TrimEnd('\\')), FolderName, StringComparison.OrdinalIgnoreCase) ||
                (!File.Exists(Path.Combine(root, VersionFile)) && !File.Exists(Exe(root))))
                throw new InvalidOperationException("Not a VanaCore folder: " + root);
            if (IsRunning(root)) throw new IOException(UiText.T(CloseFirst));
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(root, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            Log.Info("VanaCore removed from " + root);
        }

        // ---- settings ----

        /// <summary>The profile's own settings file, in VanaCore's folder.</summary>
        public static string SettingsPath(string root, Profile profile) => Path.Combine(root, "vanadreams." + profile.Id + ".ini");

        /// <summary>
        /// Our packs in the order Ashita loads them: pivot.ini's list while the profile has XIPivot on, then the
        /// Chapter I pack that fits this game, which Ashita also adds last (ChapterOnePatch.ConfigureLaunch).
        /// </summary>
        public static List<string> Packs(string ashitaRoot, Profile profile, string gameFolder)
        {
            bool pivot;
            var packs = profile.PolPlugins.TryGetValue("pivot", out pivot) && pivot
                ? PivotConfig.ReadOverlays(ashitaRoot).Where(n => !ChapterOnePatch.IsManagedOverlay(n)).ToList() : new List<string>();
            var chapter = ChapterOnePatch.OverlayFor(ashitaRoot, gameFolder);
            if (chapter != null) packs.Add(chapter);
            return packs;
        }

        /// <summary>
        /// Write the lines the launcher owns. The login is never one of them. The window is written once, when the
        /// file is made; after that it is the player's, like every line not named here.
        /// </summary>
        public static void ApplySettings(IniFile ini, bool isNew, Profile profile, string gameRoot, string packsFolder, IList<string> packs)
        {
            ini.Set("client", "pol", ClientInstall.ViewerFolder(gameRoot));
            ini.Set("client", "ffxi", ClientInstall.GameFolder(gameRoot));
            ini.Set("server", "server", LoaderCommand.Current(profile.Command.Server));
            ini.Set("server", "hairpin", profile.Command.Hairpin ? "1" : "0");
            ini.Remove("server", "user");
            ini.Remove("server", "password");
            // VanaCore's tool server can write the game's memory and send packets
            ini.Set("mcp", "available", "0");
            ini.Set("mcp", "enabled", "0");
            ini.Set("pivot", "enabled", packs.Count > 0 ? "1" : "0");
            ini.Set("pivot", "rootfolder", packsFolder);
            foreach (var old in ini.Section("pivot.order").ToList()) ini.Remove("pivot.order", old.Key);
            for (var i = 0; i < packs.Count; i++) ini.Set("pivot.order", i.ToString(CultureInfo.InvariantCulture), packs[i]);
            if (!isNew) return;
            if (profile.Mode != WindowMode.Registry) ini.Set("ffxi", "mode", ((int)profile.Mode).ToString(CultureInfo.InvariantCulture));
            if (profile.Width > 0 && profile.Height > 0) ini.Set("ffxi", "resolution.game", profile.Width + "x" + profile.Height);
            if (profile.MenuWidth > 0 && profile.MenuHeight > 0) ini.Set("ffxi", "resolution.ui", profile.MenuWidth + "x" + profile.MenuHeight);
        }

        public static string WriteSettings(string root, string ashitaRoot, Profile profile, string gameRoot)
        {
            var path = SettingsPath(root, profile);
            var isNew = !File.Exists(path);
            var ini = isNew ? new IniFile() : IniFile.Load(path);
            ApplySettings(ini, isNew, profile, gameRoot, PivotConfig.OverlaysRoot(ashitaRoot), Packs(ashitaRoot, profile, ClientInstall.GameFolder(gameRoot)));
            ini.Save(path);
            return path;
        }

        // ---- start ----

        public static string Arguments(string server, string user, string password, string settings) =>
            "--server " + Quote(server) + " --user " + Quote(user) + " --password " + Quote(password) + " --ini " + Quote(settings);

        /// <summary>One argument, quoted the way Windows programs take it apart, so a password may hold spaces and quotes.</summary>
        public static string Quote(string arg)
        {
            var sb = new StringBuilder("\"");
            var slashes = 0;
            foreach (var c in arg ?? "")
            {
                if (c == '\\') { slashes++; continue; }
                sb.Append('\\', c == '"' ? slashes * 2 + 1 : slashes).Append(c);
                slashes = 0;
            }
            return sb.Append('\\', slashes * 2).Append('"').ToString();
        }

        /// <summary>
        /// Start VanaCore and wait until the game's window is up, or say why it is not. VanaCore.exe logs in, starts
        /// the game as a program of its own and exits with 0; any other code is the reason it gave up.
        /// </summary>
        public static async Task<VanaCoreOutcome> StartAsync(string root, string arguments, bool asAdmin)
        {
            var before = PlayCheck.GameWindows();
            // hidden, with nothing to read from: with a console it would wait for a key after an error and hide ours
            var psi = new ProcessStartInfo(Exe(root), arguments) { WorkingDirectory = root, UseShellExecute = asAdmin };
            if (asAdmin) psi.Verb = "runas";
            else { psi.CreateNoWindow = true; psi.RedirectStandardInput = true; }
            int code;
            try
            {
                using (var p = Process.Start(psi))
                {
                    if (!asAdmin) p.StandardInput.Close();
                    await Task.Run(() => p.WaitForExit()).ConfigureAwait(false);
                    code = p.ExitCode;
                }
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                throw new InvalidOperationException(UiText.T("Windows asked for permission and the prompt was cancelled. Press Play again and choose Yes."));
            }
            Log.Info("VanaCore exited with " + code);
            if (code != 0) return OutcomeOf(code);
            for (var i = 0; i < 90; i++)
            {
                if (PlayCheck.GameWindows().Except(before).Any()) return VanaCoreOutcome.GameOpened;
                await Task.Delay(1000).ConfigureAwait(false);
            }
            return VanaCoreOutcome.DidNotOpen;
        }

        public static VanaCoreOutcome OutcomeOf(int exitCode)
        {
            switch (exitCode)
            {
                case 3: return VanaCoreOutcome.LoginRefused;
                case 4: case 7: return VanaCoreOutcome.ServerUnreachable;
                case 5: return VanaCoreOutcome.GameFiles;
                default: return VanaCoreOutcome.DidNotOpen;
            }
        }

        // ---- what the player is told (Seeder contract, "What the player sees") ----

        public const string FirstTime = "VanaCore is a beta with newer graphics. It is a 110 MB download and has its own addons. Ashita stays installed.";
        public const string WrongFile = "VanaCore didn't download correctly, so it was not installed. Try again.";
        public const string SwitchedOff = "VanaCore is switched off for now, so this profile plays with Ashita.";
        public const string CloseFirst = "VanaCore is still running. Close the game, then try again.";
        public const string NeedsLogin = "VanaCore needs your username and password. Type them in, then press Play again.";
        public const string OwnAddons = "This profile plays with VanaCore, which has its own addons. Type /vana in the game to choose them. The list here is for Ashita.";

        public static string Sentence(VanaCoreOutcome outcome)
        {
            switch (outcome)
            {
                case VanaCoreOutcome.GameOpened: return null;
                case VanaCoreOutcome.LoginRefused: return UiText.T("The server did not accept that name and password.");
                case VanaCoreOutcome.ServerUnreachable: return UiText.T("VanaCore could not reach the server.");
                case VanaCoreOutcome.GameFiles: return UiText.T("VanaCore could not open the game files. Use Install game to check them.");
                default: return UiText.T("The game did not open in VanaCore. You can switch this profile back to Ashita.");
            }
        }
    }
}
