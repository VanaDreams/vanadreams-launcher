using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Vanadreams.Services
{
    /// <summary>The one version of a client the catalogue names, and whether players are offered it ("vanacore" and "vanaclient" in catalog.json).</summary>
    public sealed class ClientRelease
    {
        public bool Enabled { get; set; }
        public string Version { get; set; }
        public string Url { get; set; }
        public string Sha256 { get; set; }
        public long Size { get; set; }

        /// <summary>The catalogue's entry, or null when it is missing, not complete enough to install from, or not on the client's own release page.</summary>
        public static ClientRelease Parse(Dictionary<string, object> d, string officialReleases)
        {
            if (d == null) return null;
            var r = new ClientRelease
            {
                Enabled = Json.Bool(d, "enabled"),
                Version = (Json.Str(d, "version") ?? "").Trim(),
                Url = (Json.Str(d, "url") ?? "").Trim(),
                Sha256 = (Json.Str(d, "sha256") ?? "").Trim(),
                Size = Json.Long(d, "size"),
            };
            var usable = r.Version.Length > 0 && r.Version.All(c => char.IsLetterOrDigit(c) || c == '.' || c == '-') &&
                         r.Url.StartsWith(officialReleases, StringComparison.Ordinal) &&
                         r.Sha256.Length == 64 && r.Sha256.All(Uri.IsHexDigit) && r.Size > 0;
            return usable ? r : null;
        }

        /// <summary>True when this is exactly the file the catalogue names.</summary>
        public bool Matches(string file) =>
            File.Exists(file) && new FileInfo(file).Length == Size &&
            string.Equals(ClientInstall.Sha256Of(file), Sha256, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A client a Vanadreams profile can play with instead of Ashita: what the Profiles page, Play and the Addons page
    /// need to know about it, and its words. How each one installs and starts is in VanaCore.cs and VanaClient.cs.
    /// </summary>
    public sealed class OtherClient
    {
        public string Id { get; private set; }
        public string Root => Folder();
        private Func<string> Folder;
        /// <summary>It has no login screen of its own, so Play cannot go on without a name and password.</summary>
        public bool NeedsLogin { get; private set; }
        public Func<Catalog, ClientRelease> Release { get; private set; }
        public Func<string, string> Version { get; private set; }
        public Func<Downloader, string, string, ClientRelease, IProgress<DownloadProgress>, CancellationToken, Task> Install { get; private set; }
        public Action<string> Delete { get; private set; }
        public Func<string, IReadOnlyDictionary<string, string>, List<BlockedAddon>> Scan { get; private set; }

        public string Title, FirstTime, WrongFile, SwitchedOff, Downloading, Installing, Wait, Saved, NotInstalled, RemoveTitle, RemoveAsk, Removed, OwnAddons, InUse;

        public bool IsInstalled => Version(Root) != null;

        /// <summary>The release players are offered now, or null.</summary>
        public ClientRelease Offered(Catalog catalog)
        {
            var release = catalog == null ? null : Release(catalog);
            return release != null && release.Enabled ? release : null;
        }

        /// <summary>The client this profile plays with, or null for Ashita.</summary>
        public static OtherClient For(Profile p) =>
            p == null || !p.IsVanadreams ? null : All.FirstOrDefault(c => string.Equals(c.Id, p.Client, StringComparison.OrdinalIgnoreCase));

        public IEnumerable<string> Words() => new[] { Title, FirstTime, WrongFile, SwitchedOff, Downloading, Installing, Wait, Saved, NotInstalled, RemoveTitle, RemoveAsk, Removed, OwnAddons, InUse };

        /// <summary>In the order the Profiles page lists them, after Ashita.</summary>
        public static readonly IReadOnlyList<OtherClient> All = new[]
        {
            new OtherClient
            {
                Id = VanaCore.ClientId, Folder = () => VanaCore.Root, NeedsLogin = true,
                Release = c => c.VanaCore, Version = VanaCore.InstalledVersion, Install = VanaCore.InstallAsync, Delete = VanaCore.Remove,
                Scan = AddonGuard.ScanVanaCore,
                Title = "VanaCore (beta)",
                FirstTime = VanaCore.FirstTime,
                WrongFile = VanaCore.WrongFile,
                SwitchedOff = VanaCore.SwitchedOff,
                Downloading = "Downloading VanaCore · {0:0} of {1:0} MB",
                Installing = "Installing VanaCore…",
                Wait = "VanaCore is downloading. Wait for it to finish, or press Cancel.",
                Saved = "Saved. This profile plays with VanaCore.",
                NotInstalled = "VanaCore was not installed. This profile plays with Ashita.",
                RemoveTitle = "Remove VanaCore",
                RemoveAsk = "Remove VanaCore, with its settings and any addons you put in it? Profiles that play with it go back to Ashita.",
                Removed = "VanaCore removed. Its profiles play with Ashita.",
                OwnAddons = VanaCore.OwnAddons,
                InUse = "Some files in the VanaCore folder are in use, so the game cannot start yet. Close the game if it is open, then press Play again.",
            },
            new OtherClient
            {
                Id = VanaClient.ClientId, Folder = () => VanaClient.Root,
                Release = c => c.VanaClient, Version = VanaClient.InstalledVersion, Install = VanaClient.InstallAsync, Delete = VanaClient.Remove,
                Scan = AddonGuard.ScanVanaClient,
                Title = "VanaClient (beta)",
                FirstTime = "VanaClient is a beta. It is a new game program with its own addons, so Ashita addons and some Vanadreams looks don't work in it. It is a 60 MB download. Ashita stays installed.",
                WrongFile = VanaClient.WrongFile,
                SwitchedOff = "VanaClient is switched off for now, so this profile plays with Ashita.",
                Downloading = "Downloading VanaClient · {0:0} of {1:0} MB",
                Installing = "Installing VanaClient…",
                Wait = "VanaClient is downloading. Wait for it to finish, or press Cancel.",
                Saved = "Saved. This profile plays with VanaClient.",
                NotInstalled = "VanaClient was not installed. This profile plays with Ashita.",
                RemoveTitle = "Remove VanaClient",
                RemoveAsk = "Remove VanaClient, with its settings, macros and addons? Profiles that play with it go back to Ashita.",
                Removed = "VanaClient removed. Its profiles play with Ashita.",
                OwnAddons = "This profile plays with VanaClient, which has its own addons. Choose them in the game, under Settings, Mods. The list here is for Ashita.",
                InUse = "Some files in the VanaClient folder are in use, so the game cannot start yet. Close the game if it is open, then press Play again.",
            },
        };
    }
}
