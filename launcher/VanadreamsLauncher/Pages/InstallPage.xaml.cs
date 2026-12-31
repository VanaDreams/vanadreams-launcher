using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Vanadreams.Services;

namespace Vanadreams.Pages
{
    public partial class InstallPage : UserControl, IBusyPage
    {
        private readonly MainWindow _win;
        // Where the game went last time, so the page opens on the real folder rather than the default.
        // Without this the launcher did not know where it had installed, and a player who moved the
        // install could not be put right without finding the folder himself.
        private string _root = string.IsNullOrWhiteSpace(App.State.Settings.GameInstallRoot)
            ? ClientInstall.DefaultRoot
            : App.State.Settings.GameInstallRoot;
        private string _externalUpdateRoot;
        private ClientManifest _manifest;
        private CancellationTokenSource _cancel;

        private readonly bool _asNewPlayer;

        /// <param name="asNewPlayer">Snapshot hook: show the page as a PC with no game on it sees it.</param>
        public InstallPage(MainWindow win, bool asNewPlayer = false)
        {
            InitializeComponent();
            _win = win;
            _asNewPlayer = asNewPlayer;
            var update = App.State.PendingClientUpdate;
            if (!asNewPlayer && update?.ChapterOnlyExternal == true &&
                GameRegistration.SameFolder(update.Root, App.State.VanadreamsGameRoot()))
                _externalUpdateRoot = _root = update.Root;
            Loaded += async (s, e) => { Refresh(); await LoadManifestAsync(); };
        }

        private static string Gb(long bytes) => (bytes / 1073741824.0).ToString("0.0") + " GB";
        private string Expected => App.State.Version.ExpectedIsPublished ? App.State.Version.Expected : null;
        /// <summary>The update found at start, when it is for the folder this page installs to.</summary>
        private ClientUpdate Pending
        {
            get
            {
                var u = App.State.PendingClientUpdate;
                return u != null && !_asNewPlayer && GameRegistration.SameFolder(u.Root, _root) ? u : null;
            }
        }
        private string AshitaFolder => App.State.HasAshita ? App.State.AshitaRoot : null;

        private void Refresh()
        {
            var found = _asNewPlayer ? null : App.State.FfxiFolder;   // the copy Vanadreams plays, not whatever Windows has registered
            var have = ClientVersion.ReadInstalled(found);
            var want = Expected;
            FolderText.Text = ClientInstall.GameFolder(_root);
            VersionText.Text = want == null ? UiText.T("the server hasn't published its version yet") : want + UiText.T(" · the version the server runs");
            // Describe other installations without changing the VanaDreams download target.
            if (!_asNewPlayer && App.State.HasAshita)
            {
                var versions = InstallationSafety.OtherVersions(App.State.Profiles.LoadAll(), App.State.InstalledVersion);
                if (versions.Length > 0)
                    VersionText.Text = "VanaDreams · " + (want ?? have ?? UiText.T("version unknown")) + Environment.NewLine + string.Join(Environment.NewLine, versions);
            }
            FoundText.Text = found == null ? UiText.T("none on this PC") : (have ?? UiText.T("version unknown")) + " · " + found.TrimEnd('\\');
            var version = ClientVersion.Compare(have, want, App.State.Version.Lock);
            version.ExpectedIsPublished = want != null;
            var ready = version.Verdict == VersionVerdict.Ready;
            State.Text = found == null ? UiText.T("Not installed yet.") :
                ready ? UiText.T("✓ Installed · matches the server") :
                version.Verdict == VersionVerdict.ClientTooOld ? UiText.T("Installed, but older than the server needs. Install game fetches the right one.") :
                version.Sentence;
            State.Foreground = (Brush)FindResource(ready ? "Ok" : "Warn");
            if (Pending != null && _cancel == null)
            {
                State.Text = UiText.T("Update ready · ") + Pending.Words + UiText.T(". Only these are downloaded.");
                State.Foreground = (Brush)FindResource("Warn");
            }
            InstallButton.Content = _cancel != null ? UiText.T("Stop") : Pending != null ? UiText.T("Update game") : found == null ? UiText.T("Install game") : UiText.T("Install a fresh copy");

        }

        private void ShowSize()
        {
            var left = ClientInstall.Remaining(_manifest, ClientInstall.Done(_root, _manifest.Version, AshitaFolder));
            SizeText.Text = left.Count > 0 && left.Count < _manifest.Chunks.Count
                ? Gb(left.Sum(c => c.Size)) + UiText.T(" still to fetch, of ") + Gb(_manifest.TotalSize)
                : Gb(_manifest.TotalSize) + " · " + Gb(_manifest.TotalUnpacked) + UiText.T(" on disk");
        }

        private async Task LoadManifestAsync()
        {
            if (Expected == null) { SizeText.Text = UiText.T("known once the server's version is published"); return; }
            SizeText.Text = UiText.T("checking…");
            try
            {
                _manifest = ClientManifest.Parse(await App.State.Downloader.GetStringAsync(ClientInstall.ManifestUrl(Expected)));
                if (_manifest.Version != Expected)
                {
                    _manifest = null;
                    throw new InvalidDataException("The manifest belongs to a different client version.");
                }
                ShowSize();
            }
            catch (Exception ex)
            {
                Log.Warn("client manifest: " + ex.Message);
                SizeText.Text = UiText.T("the download isn't available right now");
            }
        }

        private async void Install_Click(object sender, RoutedEventArgs e)
        {
            if (_cancel != null) { _cancel.Cancel(); return; }
            if (_manifest?.Version != Expected) _manifest = null;
            if (_manifest == null) { await LoadManifestAsync(); if (_manifest == null) { ProgressText.Text = UiText.T("The game download isn't available right now. Try again in a while."); return; } }

            var play = App.State.VanadreamsGameRoot();
            if (_externalUpdateRoot != null && (Pending?.ChapterOnlyExternal != true || !GameRegistration.SameFolder(_externalUpdateRoot, play)))
            {
                ProgressText.Text = UiText.T("The game folder changed. Refresh the update before patching.");
                return;
            }
            if (ProfileClient.Different(play, _root) &&
                MessageBox.Show(UiText.F("Play uses {0}.\nInstall game will write to {1}.\nContinue with this destination?", play, _root),
                    UiText.T("Install game"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            var drive = new DriveInfo(Path.GetPathRoot(_root));
            var todo = ClientInstall.Remaining(_manifest, ClientInstall.Done(_root, _manifest.Version, AshitaFolder));
            var pending = Pending;
            var chapterOnly = pending?.ChapterOnlyExternal == true;
            if (chapterOnly) todo = todo.Where(c => c.ChapterOne).ToList();
            var needed = todo.Sum(c => c.Size + c.Unpacked);
            // only new parts for a copy that is already registered: no permission prompt at the end
            var updateOnly = todo.Count < _manifest.Chunks.Count && ClientInstall.IsRegistered(_root);
            if (drive.AvailableFreeSpace < needed) { ProgressText.Text = UiText.F("{0} has {1} free and the install needs {2}. Pick another folder.", drive.Name, Gb(drive.AvailableFreeSpace), Gb(needed)); return; }

            var state = App.State;
            _cancel = new CancellationTokenSource();
            FolderButton.IsEnabled = false; Refresh();
            Progress.Visibility = Visibility.Visible; Progress.IsIndeterminate = false;
            var started = DateTime.UtcNow; long startedAt = -1;
            var progress = new Progress<InstallProgress>(p =>
            {
                Progress.Value = 100.0 * p.Done / Math.Max(1, p.Total);
                if (startedAt < 0) startedAt = p.Done;
                var secs = (DateTime.UtcNow - started).TotalSeconds;
                var rate = secs > 5 ? (p.Done - startedAt) / secs : 0;
                var left = rate > 0 ? UiText.T(" · about ") + Math.Max(1, (int)Math.Ceiling((p.Total - p.Done) / rate / 60)) + UiText.T(" min left") : "";
                ProgressText.Text = UiText.F("{0} part {1} of {2} · {3} of {4}{5}", UiText.T(p.Stage), p.Part, p.Parts, Gb(p.Done), Gb(p.Total), left);
            });
            try
            {
                var error = chapterOnly ? null : await Task.Run(() => state.CheckInstallTarget(_root, true));   // Chapter I only reads this copy
                if (error != null) { ProgressText.Text = error; return; }
                _cancel.Token.ThrowIfCancellationRequested();
                await ClientInstall.InstallFilesAsync(state.Downloader, _manifest, _root, state.Settings.DownloadsFolder, progress, _cancel.Token,
                    AshitaFolder, state.Settings.LowSpec, chapterOnly);
                if (!chapterOnly)
                {
                    state.Settings.RecordInstall(_root, fresh: pending == null);
                    state.Settings.Save();
                }
                // the look and title packs land as XIPivot overlays: XIPivot in place and the overlays listed, once
                XIPivotBundle.Ensure(AshitaFolder);
                if (state.GiveOverlays()) state.ApplyEnabledAddons();
                if (chapterOnly || updateOnly || InstallationSafety.DeferRegistration(_root)) ProgressText.Text = UiText.T("Updated. Press Play.");
                else
                {
                    ProgressText.Text = UiText.T("Files in place. Windows will ask for permission to register the game…");
                    var ok = await Task.Run(() => ClientInstall.RunRegister(_root, state.Settings.DownloadsFolder));
                    ProgressText.Text = ok ? UiText.T("Installed. Run Setup if you haven't, then press Play.")
                                           : UiText.T("The permission prompt was refused, so the game isn't registered yet. Press Install game again to finish; nothing downloads twice.");
                }
                await state.CheckClientUpdateAsync();
                if (chapterOnly)
                {
                    _externalUpdateRoot = null;
                    _root = state.GameInstallTarget;
                    ShowSize();
                }
                state.CheckVersion();
                state.Notify();
            }
            catch (OperationCanceledException) { ProgressText.Text = UiText.T("Stopped. Press Install game to carry on where it left off."); }
            catch (Exception ex) { Log.Error("client install", ex); ProgressText.Text = ex.Message; }
            finally
            {
                _cancel = null; FolderButton.IsEnabled = true; Progress.Visibility = Visibility.Collapsed;
                Refresh();
                Packs.Reload();   // an install brings the look and title packs
            }
        }




        private void Folder_Click(object sender, RoutedEventArgs e)
        {
            var d = new System.Windows.Forms.FolderBrowserDialog { Description = UiText.T("Pick the folder the game goes in (Final Fantasy XI and PlayOnlineViewer are made inside it)"), SelectedPath = _root };
            if (d.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            var error = App.State.CheckInstallTarget(d.SelectedPath);
            if (error != null) { ProgressText.Text = error; return; }
            _root = GameRegistration.RootOf(d.SelectedPath);
            _externalUpdateRoot = null;
            ProgressText.Text = "";
            Refresh();
            if (_manifest != null) ShowSize();
        }

        public bool CanLeave()
        {
            if (_cancel == null) return true;
            ProgressText.Text = UiText.T("Stop the install first.");
            return false;
        }
    }
}
