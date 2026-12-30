using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace Vanadreams.Services
{
    /// <summary>
    /// The xiloader the server accepts, in one place.
    ///
    /// The connect server checks the loader's major.minor exactly (src/login/auth_session.h,
    /// SupportedXiloaderVersion) and answers anything else with "Your xiloader is too old" - a newer
    /// one included. LandSandBoat published xiloader v2.2.0 on 27 Sep 2026; it moves PlayOnline's
    /// profile connection through a TLS relay to a profile server, and it reports itself as 2.2.
    /// This launcher had been fetching "the latest release", so every install and repair from that
    /// day on put a loader in bootloader\ that the server turned away, and the server logs nothing
    /// for that refusal - the message goes only to the player's console.
    ///
    /// So the version is pinned here and moves when the server does. Setup and Repair always write
    /// this one; start-up and Play replace whatever is there when it is not one the server takes.
    /// It was 2.1.2 until the live update of 4 Oct 2026, when the server took the profile server
    /// and moved to 2.2.
    /// </summary>
    public static class Loader
    {
        public const string Repo = "LandSandBoat/xiloader";
        public const string Tag = "v2.2.0";
        // Asset metadata published with the pinned official release. Update these with Tag.
        public const long AssetSize = 1302016;
        public const string AssetSha256 = "aec6c0686cf3b2fe65247b818fe44f89fb18fc175e8ebd3ba3b7cf099988f504";
        public static string AssetUrl => "https://github.com/" + Repo + "/releases/download/" + Tag + "/xiloader.exe";
        public const int RequiredMajor = 2;
        public const int RequiredMinor = 2;

        public static string PathIn(string ashitaRoot) => Path.Combine(ashitaRoot, "bootloader", "xiloader.exe");

        /// <summary>The loader's own version from its resource block, or null when there is no loader.</summary>
        public static Version Installed(string ashitaRoot)
        {
            try
            {
                var p = PathIn(ashitaRoot);
                if (!File.Exists(p)) return null;
                // FileVersion, the string, is empty on xiloader's builds; the fixed parts are set.
                var v = FileVersionInfo.GetVersionInfo(p);
                return new Version(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart);
            }
            catch (Exception) { return null; }
        }

        /// <summary>True when the server would let this loader log in: the same major.minor, any patch.</summary>
        public static bool IsSupported(Version v) => v != null && v.Major == RequiredMajor && v.Minor == RequiredMinor;

        public static string Describe(Version v) => v == null ? "missing" : v.ToString();

        private static bool MatchesPinnedAsset(string path) => File.Exists(path) &&
            new FileInfo(path).Length == AssetSize &&
            string.Equals(ClientInstall.Sha256Of(path), AssetSha256, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Put the pinned loader in bootloader\. With force it is written regardless (Setup, Repair);
        /// without, only when what is there is not one the server accepts. True when a file was written.
        /// </summary>
        public static async Task<bool> InstallAsync(Downloader downloader, string downloadsFolder, string ashitaRoot, bool force, IProgress<DownloadProgress> progress = null)
        {
            if (!force && IsSupported(Installed(ashitaRoot))) return false;
            var tmp = Path.Combine(downloadsFolder, "xiloader-" + Tag + ".exe");
            // Setup must still fetch the required loader when GitHub's REST API allowance is exhausted.
            // Use the official pinned asset directly and verify it before replacing the installed loader.
            if (!MatchesPinnedAsset(tmp))
            {
                await downloader.DownloadFileAsync(AssetUrl, tmp, progress, "xiloader " + Tag, AssetSize).ConfigureAwait(false);
                if (!MatchesPinnedAsset(tmp))
                {
                    File.Delete(tmp);
                    throw new IOException("The xiloader " + Tag + " download did not match the pinned release. Retry Setup; your installed loader was not changed.");
                }
            }
            var dest = PathIn(ashitaRoot);
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            File.Copy(tmp, dest, true);
            Log.Info("xiloader " + Tag + " written to " + dest);
            return true;
        }
    }
}
