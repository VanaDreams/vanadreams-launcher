using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Vanadreams.Services
{
    public enum WindowMode { Registry = -1, Fullscreen = 0, Windowed = 1, Borderless = 2, FullscreenWindowed = 3 }

    /// <summary>One Ashita v4 boot profile: a config\boot\*.ini file.</summary>
    public sealed class Profile
    {
        public string Path { get; set; }
        public string FileName => System.IO.Path.GetFileName(Path);
        public string Id => System.IO.Path.GetFileNameWithoutExtension(Path);
        public bool IsExample => Id.StartsWith("example", StringComparison.OrdinalIgnoreCase);
        /// <summary>A retail profile: PlayOnline's own quick-play command, launched through PlayOnline Viewer.</summary>
        public bool IsRetail => (Command.Extra ?? "").IndexOf("/game", StringComparison.OrdinalIgnoreCase) >= 0
                                || BootFile.EndsWith(@"PlayOnlineViewer\pol.exe", StringComparison.OrdinalIgnoreCase);
        /// <summary>A Vanadreams profile: it always plays the game this launcher installed.</summary>
        public bool IsVanadreams => !IsRetail && Command.IsVanadreams;

        /// <summary>What Play starts a Vanadreams profile with: "ashita", or "vanacore" (Services\VanaCore.cs). Missing means ashita.</summary>
        public string Client { get; set; } = "ashita";
        public bool UsesVanaCore => IsVanadreams && string.Equals(Client, VanaCore.ClientId, StringComparison.OrdinalIgnoreCase);

        public string Name { get; set; } = "";
        public bool AutoClose { get; set; } = true;
        /// <summary>Start Ashita as administrator, behind Windows' permission prompt. Off: it runs as the player, with no prompt.</summary>
        public bool RunAsAdmin { get; set; }
        public string BootFile { get; set; } = "";
        public string Script { get; set; } = "";
        public LoaderCommand Command { get; set; } = new LoaderCommand();
        public int Width { get; set; } = -1;
        public int Height { get; set; } = -1;
        /// <summary>
        /// Menu resolution (registry 0037/0038): the canvas the game draws its menus on, then stretches to the window.
        /// The same as the window draws them at 1:1, which is tiny on a big screen; half the window draws them twice as big.
        /// </summary>
        public int MenuWidth { get; set; } = -1;
        public int MenuHeight { get; set; } = -1;

        /// <summary>The menu scales a player picks from: how many times bigger than 1:1 the menus are drawn.</summary>
        public static readonly double[] MenuScales = { 1, 1.25, 1.5, 2, 2.5, 3 };

        /// <summary>How many times the game stretches its menus to fill the window; 1 when either size is unknown.</summary>
        public double MenuScale => Width > 0 && MenuWidth > 0 ? (double)Width / MenuWidth : 1;

        /// <summary>The menu set to the window's size divided by the scale, so the menus are drawn that many times bigger.</summary>
        public void SetMenuScale(double scale)
        {
            if (scale <= 0) scale = 1;
            MenuWidth = Width > 0 ? (int)Math.Round(Width / scale) : -1;
            MenuHeight = Height > 0 ? (int)Math.Round(Height / scale) : -1;
        }

        /// <summary>The smallest scale that keeps the menu at most 1200 tall: 1x up to 1200, 1.5x for 1600, 2x for 2160 (4K).</summary>
        public static double DefaultMenuScale(int windowHeight)
        {
            foreach (var s in MenuScales) if (windowHeight / s <= 1200) return s;
            return MenuScales[MenuScales.Length - 1];
        }
        /// <summary>Background resolution (registry 0003/0004): the size the game draws the world at. -1 uses automatic sizing on private servers.</summary>
        public int BackgroundWidth { get; set; } = -1;
        public int BackgroundHeight { get; set; } = -1;
        public bool HasAutomaticBackground => !IsRetail && (BackgroundWidth <= 0 || BackgroundHeight <= 0);

        /// <summary>
        /// Apply automatic dimensions to a per-launch INI, never to the saved profile. Prefer the game's window
        /// size over the selected display. Keep the aspect ratio when limiting the automatic render size, and
        /// leave explicitly set dimensions (even 4096) alone. Ashita accepts even, non-power-of-two sizes.
        /// </summary>
        public bool ApplyAutomaticBackground(IniFile launchIni, int displayWidth, int displayHeight)
        {
            if (!HasAutomaticBackground) return false;
            var w = Width > 0 && Height > 0 ? Width : displayWidth;
            var h = Width > 0 && Height > 0 ? Height : displayHeight;
            if (w <= 0 || h <= 0) return false;
            const int maxAutomaticDimension = 4096;
            var scale = Math.Min(2.0, (double)maxAutomaticDimension / Math.Max(w, h));
            int EvenPixels(int pixels) => Math.Max(2, (int)Math.Round(pixels * scale / 2) * 2);
            if (BackgroundWidth <= 0) launchIni.Set("ffxi.registry", "0003", EvenPixels(w).ToString());
            if (BackgroundHeight <= 0) launchIni.Set("ffxi.registry", "0004", EvenPixels(h).ToString());
            return true;
        }

        public WindowMode Mode { get; set; } = WindowMode.Registry;
        /// <summary>
        /// The copy of the game this profile plays, for any server but Vanadreams: the folder holding FINAL FANTASY XI
        /// and PlayOnlineViewer, or FINAL FANTASY XI itself. Blank means the copy Windows had before this launcher
        /// pointed it at its own. Ashita does not read [ashita.launcher], so the key is the launcher's alone.
        /// </summary>
        public string GameFolder { get; set; } = "";
        public Dictionary<string, bool> PolPlugins { get; } = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        // The Graphics page, kept per profile in [ashita.launcher] (Graphics). Empty or 0: never picked.
        public string GfxPreset { get; set; } = "";
        public int Fps { get; set; }
        /// <summary>The display the game opens on, by its Windows device name (\\.\DISPLAY2); empty for the main one.</summary>
        public string Monitor { get; set; } = "";
        /// <summary>Ashita's [ashita.window.startpos]: where the game window opens. -1 lets Windows choose.</summary>
        public int StartX { get; set; } = -1;
        public int StartY { get; set; } = -1;

        private const string InputSection = "ashita.input";
        private const string BlockBindsDuringInput = "keyboard.blockbindsduringinput";
        public IniFile Ini { get; private set; }

        // Ashita's global input block overrides even the chat-only $ modifier in /bind $^v /paste.
        // Put this in the boot INI; removing $ would neither bypass the block nor restrict paste to chat.
        private static bool SetChatPaste(IniFile ini)
        {
            if (ini.Get(InputSection, BlockBindsDuringInput) == "0") return false;
            ini.Set(InputSection, BlockBindsDuringInput, "0");
            return true;
        }

        public static void EnableChatPaste(string path)
        {
            var ini = IniFile.Load(path);
            if (SetChatPaste(ini)) ini.Save();
        }

        public void PrepareChatPasteForLaunch()
        {
            if (IsVanadreams) EnableChatPaste(Path);
        }

        public static Profile Load(string path)
        {
            var ini = IniFile.Load(path);
            var p = new Profile { Path = path, Ini = ini };
            p.Name = ini.Get("ashita.launcher", "name", "");
            if (string.IsNullOrWhiteSpace(p.Name)) p.Name = p.Id;
            p.AutoClose = ini.Get("ashita.launcher", "autoclose", "1") != "0";
            p.RunAsAdmin = ini.Get("ashita.launcher", "admin", "0") == "1";
            p.Client = ini.Get("ashita.launcher", "client", "ashita");
            p.GameFolder = UnescapePath(ini.Get("ashita.launcher", "game", ""));
            p.BootFile = UnescapePath(ini.Get("ashita.boot", "file", ""));
            p.Script = ini.Get("ashita.boot", "script", "");
            p.Command = LoaderCommand.Parse(ini.Get("ashita.boot", "command", ""));
            p.Width = ReadInt(ini, "0001"); p.Height = ReadInt(ini, "0002");
            p.MenuWidth = ReadInt(ini, "0037"); p.MenuHeight = ReadInt(ini, "0038");
            p.BackgroundWidth = ReadInt(ini, "0003"); p.BackgroundHeight = ReadInt(ini, "0004");
            var mode = ReadInt(ini, "0034");
            p.Mode = Enum.IsDefined(typeof(WindowMode), mode) ? (WindowMode)mode : WindowMode.Registry;
            foreach (var kv in ini.Section("ashita.polplugins")) p.PolPlugins[kv.Key] = kv.Value.Trim() == "1";
            p.GfxPreset = ini.Get("ashita.launcher", "graphics", "");
            int n;
            p.Fps = int.TryParse(ini.Get("ashita.launcher", "fps", ""), out n) ? n : 0;
            p.Monitor = ini.Get("ashita.launcher", "monitor", "");
            p.StartX = int.TryParse(ini.Get("ashita.window.startpos", "x", "-1"), out n) ? n : -1;
            p.StartY = int.TryParse(ini.Get("ashita.window.startpos", "y", "-1"), out n) ? n : -1;
            return p;
        }

        /// <summary>Write the profile back into its ini, touching only the keys the launcher owns.</summary>
        public void Save(string path = null)
        {
            if (Ini == null) Ini = IniFile.FromText("");
            if (IsVanadreams) SetChatPaste(Ini);
            Ini.Set("ashita.launcher", "name", Name);
            Ini.Set("ashita.launcher", "autoclose", AutoClose ? "1" : "0");
            if (RunAsAdmin || Ini.Has("ashita.launcher", "admin")) Ini.Set("ashita.launcher", "admin", RunAsAdmin ? "1" : "0");
            if (Client != "ashita" || Ini.Has("ashita.launcher", "client")) Ini.Set("ashita.launcher", "client", Client);
            if (!string.IsNullOrWhiteSpace(GameFolder) || Ini.Has("ashita.launcher", "game")) Ini.Set("ashita.launcher", "game", EscapePath(GameFolder));
            Ini.Set("ashita.boot", "file", EscapePath(BootFile));
            Ini.Set("ashita.boot", "command", Command.ToIniCommand());
            Ini.Set("ashita.boot", "script", Script ?? "");
            if (!Ini.Has("ashita.boot", "gamemodule")) Ini.Set("ashita.boot", "gamemodule", "ffximain.dll");
            Ini.Set("ffxi.registry", "0001", Width.ToString());
            Ini.Set("ffxi.registry", "0002", Height.ToString());
            Ini.Set("ffxi.registry", "0037", MenuWidth.ToString());
            Ini.Set("ffxi.registry", "0038", MenuHeight.ToString());
            Ini.Set("ffxi.registry", "0003", BackgroundWidth.ToString());
            Ini.Set("ffxi.registry", "0004", BackgroundHeight.ToString());
            Ini.Set("ffxi.registry", "0034", ((int)Mode).ToString());
            foreach (var kv in PolPlugins) Ini.Set("ashita.polplugins", kv.Key, kv.Value ? "1" : "0");
            // the Graphics page's keys only once it has been used, so an untouched profile reads as it always has
            if (!string.IsNullOrEmpty(GfxPreset) || Ini.Has("ashita.launcher", "graphics")) Ini.Set("ashita.launcher", "graphics", GfxPreset ?? "");
            if (Fps > 0 || Ini.Has("ashita.launcher", "fps")) Ini.Set("ashita.launcher", "fps", Fps > 0 ? Fps.ToString() : "");
            if (!string.IsNullOrEmpty(Monitor) || Ini.Has("ashita.launcher", "monitor")) Ini.Set("ashita.launcher", "monitor", Monitor ?? "");
            if (StartX != -1 || StartY != -1 || Ini.Has("ashita.window.startpos", "x"))
            {
                Ini.Set("ashita.window.startpos", "x", StartX.ToString());
                Ini.Set("ashita.window.startpos", "y", StartY.ToString());
            }
            Ini.Save(path ?? Path);
            if (path != null) Path = path;
        }

        /// <summary>A copy of this profile written to a new file, ready to be edited on its own.</summary>
        public Profile DuplicateTo(string newPath, string newName)
        {
            File.Copy(Path, newPath, false);
            var copy = Load(newPath);
            copy.Name = newName;
            copy.Save();
            return copy;
        }

        /// <summary>
        /// A Vanadreams profile boots the xiloader in the Ashita folder it lives in, the one Setup, Repair and Play keep
        /// at the version the server takes. Its file= is a full path, so an install moved or copied to another drive
        /// still names the old one, and Ashita closes without a word when that file is gone. Point it back at this
        /// folder's loader. True when the profile changed; the caller saves it.
        /// </summary>
        public bool PointLoaderAt(string ashitaRoot)
        {
            if (!IsVanadreams || string.IsNullOrWhiteSpace(ashitaRoot)) return false;
            var loader = Loader.PathIn(ashitaRoot);
            if (!File.Exists(loader) || string.Equals(BootFile, loader, StringComparison.OrdinalIgnoreCase)) return false;
            BootFile = loader;
            return true;
        }

        public static string EscapePath(string p) => string.IsNullOrWhiteSpace(p) ? "" : p.Replace("\\", "\\\\");
        public static string UnescapePath(string p) => string.IsNullOrWhiteSpace(p) ? "" : p.Replace("\\\\", "\\");

        private static int ReadInt(IniFile ini, string key)
        {
            int v; return int.TryParse(ini.Get("ffxi.registry", key, "-1"), out v) ? v : -1;
        }
    }

    /// <summary>All the profiles in an Ashita folder.</summary>
    public sealed class ProfileStore
    {
        public string AshitaRoot { get; }
        public string BootDir => System.IO.Path.Combine(AshitaRoot, "config", "boot");

        public ProfileStore(string ashitaRoot) { AshitaRoot = ashitaRoot; }

        public IList<Profile> LoadAll()
        {
            if (!Directory.Exists(BootDir)) return new List<Profile>();
            return Directory.GetFiles(BootDir, "*.ini")
                .Where(f => !System.IO.Path.GetFileName(f).StartsWith(".launch-", StringComparison.OrdinalIgnoreCase))   // GameLauncher's temp copies carry a login
                .Select(Profile.Load)
                .OrderBy(p => p.IsExample ? 1 : 0)
                .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(p => p.FileName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>
        /// Every profile in config\boot whose --server is an address the server has moved from is pointed at where
        /// it is now (LoaderCommand.Repoint): only the command line's server changes, --hairpin and the rest stay.
        /// 19 Oct 2026: after the move to the new server PC, players stuck at "mbedtls_net_connect failed" had to edit
        /// vanadreams.ini (and Hogdog.ini, Peepa.ini...) by hand. Run at start, when the catalogue arrives, and on Play.
        /// Returns the files changed.
        /// </summary>
        public IList<string> RepointMoved()
        {
            var changed = new List<string>();
            if (!Directory.Exists(BootDir)) return changed;
            foreach (var f in Directory.GetFiles(BootDir, "*.ini"))
            {
                if (System.IO.Path.GetFileName(f).StartsWith(".launch-", StringComparison.OrdinalIgnoreCase)) continue;   // gone within the minute, and they carry a login
                try
                {
                    var ini = IniFile.Load(f);
                    var was = ini.Get("ashita.boot", "command");
                    var now = LoaderCommand.Repoint(was);
                    if (now == null) continue;
                    ini.Set("ashita.boot", "command", now);
                    ini.Save();
                    changed.Add(f);
                    Log.Info("profile " + System.IO.Path.GetFileName(f) + ": server moved, " + LoaderCommand.Parse(was).Server + " -> " + LoaderCommand.Parse(now).Server);
                }
                catch (Exception ex) { Log.Warn("profile " + System.IO.Path.GetFileName(f) + " not repointed: " + ex.Message); }
            }
            return changed;
        }

        public string PathFor(string id) => System.IO.Path.Combine(BootDir, id + ".ini");

        public bool Exists(string id) => File.Exists(PathFor(id));

        /// <summary>The file the launcher copies when a player asks for a new profile.</summary>
        public string TemplatePath()
        {
            var preferred = PathFor("example-privateserver");
            if (File.Exists(preferred)) return preferred;
            var any = Directory.Exists(BootDir) ? Directory.GetFiles(BootDir, "*.ini").FirstOrDefault() : null;
            return any;
        }

        public static bool IsValidId(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            return id.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) < 0;
        }
    }
}
