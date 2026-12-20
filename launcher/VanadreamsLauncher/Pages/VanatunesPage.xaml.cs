using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Vanadreams.Services;

namespace Vanadreams.Pages
{
    public partial class VanatunesPage : UserControl
    {
        private const string Id = "vanatunes";
        private static readonly string[] AudioExtensions = { ".mp3", ".wav", ".wma", ".m4a" };
        private readonly MainWindow _win;
        private bool _busy;

        private readonly AddonsPage _parent;
        private void Back_Click(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            var page = _parent ?? new AddonsPage(_win);
            _win.Navigate(page);
            page.ShowItem("vanatunes");
        }

        public VanatunesPage(MainWindow win, AddonsPage parent = null)
        {
            InitializeComponent();
            _win = win;
            _parent = parent;
            Refresh();
        }

        private static string Desktop => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        private static string MyFolder => Path.Combine(Desktop, "Vanadreams Music");
        private static string OurFolder => string.IsNullOrWhiteSpace(App.State.AshitaRoot) ? null : Path.Combine(App.State.AshitaRoot, "addons", Id, "music");

        private static int CountSongs(string folder) =>
            Directory.Exists(folder) ? Directory.EnumerateFiles(folder).Count(f => AudioExtensions.Contains(Path.GetExtension(f).ToLowerInvariant())) : 0;

        private void Refresh()
        {
            var state = App.State;
            var item = state.Catalog.Find(Id);
            var installed = item != null && item.IsInstalled(state.AshitaRoot);
            string version;
            state.Settings.InstalledVersions.TryGetValue(Id, out version);
            State.Text = item == null ? UiText.T("Not in the catalogue yet.") : installed ? UiText.T("✓ Installed") + (string.IsNullOrEmpty(version) ? "" : " · " + version) : UiText.T("Install VanaTunes from Addons to download music.");
            State.Foreground = (Brush)FindResource(installed ? "Ok" : "Warn");
            GetButton.IsEnabled = installed && !_busy;
            Songs.Text = UiText.F("{0} Vanadreams songs · {1} of yours", CountSongs(OurFolder), CountSongs(MyFolder));
        }

        private void Folder_Click(object sender, RoutedEventArgs e)
        {
            try { Directory.CreateDirectory(MyFolder); Process.Start(new ProcessStartInfo("explorer.exe", "\"" + MyFolder + "\"") { UseShellExecute = true }); }
            catch (Exception ex) { Log.Warn(ex.Message); }
        }

        // the same install the Addons page does: only missing or changed files come down, songs the repo dropped go
        private async void Get_Click(object sender, RoutedEventArgs e)
        {
            var state = App.State;
            var item = state.Catalog.Find(Id);
            if (_busy || item == null || !item.IsInstalled(state.AshitaRoot)) return;
            if (!state.HasAshita) { Note.Text = UiText.T("Set the Ashita folder on Settings first."); return; }
            _busy = true; GetButton.IsEnabled = false; Note.Text = UiText.T("Looking for new songs…");
            try
            {
                var plan = await AddonInstaller.InstallRepoFolderAsync(state.Downloader, state.Settings, state.AshitaRoot, item,
                    (name, n, of) => Dispatcher.Invoke(() => Note.Text = UiText.F("{0} ({1} of {2})", name, n, of)));
                // A music refresh changes files only. Startup preferences belong to Addons.
                state.Settings.Save();
                Note.Text = plan.Download.Count == 0 && plan.Delete.Count == 0 ? UiText.T("You have every song already.")
                    : UiText.F("{0} new or changed", plan.Download.Count) + (plan.Delete.Count > 0 ? UiText.F(", {0} removed", plan.Delete.Count) : "") + UiText.T(". In game, /vanatunes rescan picks them up.");
                Refresh();
            }
            catch (Exception ex) { Log.Error("vanatunes songs", ex); Note.Text = ex.Message; }
            finally { _busy = false; GetButton.IsEnabled = item.IsInstalled(state.AshitaRoot); }
        }
    }
}
