using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Vanadreams.Services;

namespace Vanadreams.Pages
{
    public sealed class ProfileRow
    {
        public Profile Profile { get; set; }
        public string Name => Profile.IsExample ? Profile.Id : Profile.Name;
        public double Opacity => Profile.IsExample ? 0.45 : 1.0;
    }

    public partial class ProfilesPage : UserControl, IBusyPage
    {
        private readonly MainWindow _win;
        private readonly List<ProfileRow> _rows = new List<ProfileRow>();
        private Profile Current => (List.SelectedItem as ProfileRow)?.Profile;

        public ProfilesPage(MainWindow win, string selectId = null)
        {
            InitializeComponent();
            _win = win;
            Reload(selectId);
        }

        private void Reload(string selectId)
        {
            _rows.Clear();
            foreach (var p in App.State.Profiles.LoadAll()) _rows.Add(new ProfileRow { Profile = p });
            List.ItemsSource = null;
            List.ItemsSource = _rows;
            var sel = _rows.FirstOrDefault(r => string.Equals(r.Profile.Id, selectId, StringComparison.OrdinalIgnoreCase)) ?? _rows.FirstOrDefault(r => !r.Profile.IsExample) ?? _rows.FirstOrDefault();
            List.SelectedItem = sel;
        }

        private void List_SelectionChanged(object sender, SelectionChangedEventArgs e) => Show(Current);

        private void Show(Profile p)
        {
            var enabled = p != null;
            Form.IsEnabled = enabled;
            Note.Text = "";
            ShowClient(p);
            if (!enabled) return;
            NameBox.Text = p.Name;
            ServerBox.Text = p.Command.Server;
            _filling = true;   // setting the box while the form is filled must not rewrite the boxes beside it
            TailscaleBox.IsChecked = p.Command.IsTailscale;
            _filling = false;
            var cred = App.State.Credentials.Get(p.Id);
            UserBox.Text = cred?.User ?? p.Command.User;
            PassBox.Password = cred?.Password ?? p.Command.Password;
            BootBox.Text = p.BootFile;
            ShowGameFolder(p);
            ExtraBox.Text = p.Command.Extra + (p.Command.Hairpin ? (p.Command.Extra.Length > 0 ? " " : "") + "--hairpin" : "");
            ShowMenuScale(p);
            BgWBox.Text = p.BackgroundWidth > 0 ? p.BackgroundWidth.ToString() : ""; BgHBox.Text = p.BackgroundHeight > 0 ? p.BackgroundHeight.ToString() : "";
            AutoCloseBox.IsChecked = p.AutoClose;
            AdminBox.IsChecked = p.RunAsAdmin;
            if (p.IsExample) Note.Text = UiText.T("A shipped example. Duplicate it, then edit the copy.");
            else if (!string.IsNullOrEmpty(p.BootFile))
            {
                var bf = Path.IsPathRooted(p.BootFile) ? p.BootFile : Path.Combine(App.State.AshitaRoot, p.BootFile);
                if (!File.Exists(bf)) Note.Text = UiText.T("Boot file not found. Run Setup or browse to xiloader.");
            }
        }

        private System.Threading.CancellationTokenSource _downloading;

        private OtherClient _downloadingClient;

        /// <summary>"Play with": for a Vanadreams profile, Ashita and each client the catalogue offers now.</summary>
        private void ShowClient(Profile p)
        {
            var offered = p != null && p.IsVanadreams && !p.IsExample
                ? OtherClient.All.Where(c => c.Offered(App.State.Catalog) != null).ToList() : new List<OtherClient>();
            ClientLabel.Visibility = ClientRow.Visibility = offered.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            ClientBox.Items.Clear();
            ClientBox.Items.Add(new ComboBoxItem { Content = "Ashita" });
            foreach (var c in offered) ClientBox.Items.Add(new ComboBoxItem { Content = UiText.T(c.Title), Tag = c });
            ClientBox.SelectedIndex = offered.IndexOf(OtherClient.For(p)) + 1;
            RemoveButtons.Children.Clear();
            foreach (var c in offered.Where(c => c.IsInstalled))
            {
                var remove = new Button { Style = (Style)FindResource("GhostButton"), Content = UiText.T(c.RemoveTitle), FontSize = 12.5, Padding = new Thickness(10, 1, 10, 1), Margin = new Thickness(0, 2, 8, 0), Tag = c };
                remove.Click += RemoveClient_Click;
                RemoveButtons.Children.Add(remove);
            }
        }

        public bool CanLeave()
        {
            if (_downloading == null) return true;
            Note.Text = UiText.T(_downloadingClient.Wait);
            return false;
        }

        private void CancelDownload_Click(object sender, RoutedEventArgs e) => _downloading?.Cancel();

        /// <summary>The first time a client is picked: say what it is, then fetch it. False leaves the profile on Ashita.</summary>
        private async System.Threading.Tasks.Task<bool> InstallClientAsync(OtherClient client, ClientRelease release)
        {
            if (client.IsInstalled) return true;   // Play brings an older one up to date
            if (MessageBox.Show(UiText.T(client.FirstTime) + UiText.T("\n\nDownload it now?"), UiText.T(client.Title),
                    MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK) return false;
            _downloadingClient = client;
            var source = _downloading = new System.Threading.CancellationTokenSource();
            List.IsEnabled = Form.IsEnabled = SaveButton.IsEnabled = false;
            DownloadPanel.Visibility = Visibility.Visible;
            DownloadBar.Value = 0;
            Note.Text = UiText.F(client.Downloading, 0, release.Size / 1048576.0);
            var progress = new Progress<DownloadProgress>(d =>
            {
                if (_downloading != source) return;
                DownloadBar.Value = 100 * d.Fraction;
                Note.Text = d.Fraction < 1 ? UiText.F(client.Downloading, d.Done / 1048576.0, release.Size / 1048576.0)
                                           : UiText.T(client.Installing);
            });
            try
            {
                await client.Install(App.State.Downloader, App.State.Settings.DownloadsFolder, client.Root, release, progress, source.Token);
                return true;
            }
            finally
            {
                _downloading = null;
                DownloadPanel.Visibility = Visibility.Collapsed;
                List.IsEnabled = Form.IsEnabled = SaveButton.IsEnabled = true;
            }
        }

        private void RemoveClient_Click(object sender, RoutedEventArgs e)
        {
            var client = (OtherClient)((Button)sender).Tag;
            if (MessageBox.Show(UiText.T(client.RemoveAsk), UiText.T(client.RemoveTitle), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            try
            {
                client.Delete(client.Root);
                foreach (var p in App.State.Profiles.LoadAll().Where(p => OtherClient.For(p) == client)) { p.Client = "ashita"; p.Save(); }
                Reload(Current?.Id);
                Note.Text = UiText.T(client.Removed);
                App.State.Notify();
            }
            catch (Exception ex) { Log.Error("remove " + client.Id, ex); Note.Text = ex.Message; }
        }

        /// <summary>One row of the Menu scale box. Scale 0 is a menu size typed on an older launcher, kept as it is.</summary>
        private sealed class MenuScaleChoice
        {
            public double Scale;
            public string Text;
            public override string ToString() => Text;
        }

        /// <summary>
        /// 18 Oct 2026: the box was "Menu size", and a player who typed their window size there (2560 x 1600) got the
        /// menus at 1:1, tiny. The game stretches the menu to the window, so the player picks how big, not a size.
        /// </summary>
        private void ShowMenuScale(Profile p)
        {
            MenuScaleBox.Items.Clear();
            var current = p.MenuScale;
            MenuScaleChoice picked = null;
            foreach (var s in Profile.MenuScales)
            {
                var c = new MenuScaleChoice { Scale = s, Text = s + "x" + (s == 1 ? UiText.T(" (smallest)") : "") + (p.Height > 0 ? UiText.T("   menu ") + Math.Round(p.Width / s) + " × " + Math.Round(p.Height / s) : "") };
                MenuScaleBox.Items.Add(c);
                if (Math.Abs(s - current) < 0.02) picked = c;
            }
            if (picked == null)
            {
                picked = new MenuScaleChoice { Scale = 0, Text = UiText.T("Custom   menu ") + p.MenuWidth + " × " + p.MenuHeight };
                MenuScaleBox.Items.Add(picked);
            }
            MenuScaleBox.SelectedItem = picked;
        }

        /// <summary>
        /// VanaDreams profiles share the recorded install, or the manual selection before installation.
        /// Each other server can select its own game folder.
        /// </summary>
        private void ShowGameFolder(Profile p)
        {
            var state = App.State;
            GameBox.IsReadOnly = false;
            GameBrowse.IsEnabled = true;
            if (p.IsVanadreams)
            {
                GameBox.Text = state.Settings.FfxiFolderOverride;
                var auto = state.VanadreamsGameRoot();
                GameBox.ToolTip = UiText.T("The copy of Final Fantasy XI every Vanadreams profile plays. Windows is pointed at it when you press Play.") +
                    (auto != null ? UiText.T("\nLeft blank, the launcher picks the copy that fits the server; right now that is ") + ClientInstall.GameFolder(auto) + "."
                                  : UiText.T("\nLeft blank, the launcher picks the copy that fits the server."));
                return;
            }
            GameBox.Text = p.GameFolder;
            if (p.IsRetail)
            {
                GameBox.ToolTip = UiText.T(RetailClientIsolation.PickCopy);
                return;
            }
            var fallback = GameRegistration.HasGame(state.Settings.OtherGameRoot) ? ClientInstall.GameFolder(state.Settings.OtherGameRoot) : null;
            GameBox.ToolTip = UiText.T("The copy of Final Fantasy XI that works with this server. Windows is pointed at it when you press Play.") +
                (fallback != null ? UiText.T("\nLeft blank, this profile plays ") + fallback + UiText.T(", the copy Windows had before Vanadreams.")
                                  : UiText.T("\nLeft blank, the game Windows already points at is used."));
        }

        private void GameBrowse_Click(object sender, RoutedEventArgs e)
        {
            var d = new System.Windows.Forms.FolderBrowserDialog { Description = UiText.T("Pick this server's FINAL FANTASY XI folder, or the folder that holds it and PlayOnlineViewer"), SelectedPath = GameBox.Text };
            if (d.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            GameBox.Text = d.SelectedPath;
            if (Current?.IsRetail == true)
                BootBox.Text = Path.Combine(ClientInstall.ViewerFolder(GameRegistration.RootOf(d.SelectedPath)), "pol.exe");
        }

        private bool _filling;

        /// <summary>
        /// Ticked: the server's Tailscale address and --hairpin go into the boxes. Unticked: the public name comes
        /// back and --hairpin goes. Only the boxes change here; Save writes them, the same as any other edit.
        /// </summary>
        private void Tailscale_Changed(object sender, RoutedEventArgs e)
        {
            if (_filling) return;
            var c = LoaderCommand.Parse(ExtraBox.Text);
            c.Server = ServerBox.Text.Trim();
            c.UseTailscale(TailscaleBox.IsChecked == true);
            ServerBox.Text = c.Server;
            ExtraBox.Text = c.Extra + (c.Hairpin ? (c.Extra.Length > 0 ? " " : "") + "--hairpin" : "");
            Note.Text = c.IsTailscale ? UiText.T("Over Tailscale: needs Tailscale running and the Vanadreams server shared with you. Press Save.") : UiText.T("Back to the public address. Press Save.");
        }

        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            var p = Current;
            if (p == null) return;
            if (p.IsExample) { Note.Text = UiText.T("Duplicate this example first."); return; }
            var extra = LoaderCommand.Parse(ExtraBox.Text);
            var command = new LoaderCommand { Server = ServerBox.Text.Trim(), Hairpin = extra.Hairpin, Extra = extra.Extra };
            var proposed = new Profile { Command = command, BootFile = BootBox.Text.Trim(), GameFolder = GameBox.Text.Trim() };
            if (proposed.IsRetail && !RetailClientIsolation.TryResolveProfile(proposed, App.State.Settings, out _, out var error))
            {
                Note.Text = UiText.T(error);
                return;
            }
            if (proposed.IsVanadreams)
            {
                var conflict = App.State.CheckInstallTarget(proposed.GameFolder, selectingGame: true);
                if (conflict != null) { Note.Text = conflict; return; }
            }
            p.Name = NameBox.Text.Trim();
            p.Command = command;
            p.BootFile = BootBox.Text.Trim();
            if (p.IsVanadreams) App.State.Settings.FfxiFolderOverride = GameBox.Text.Trim();
            else p.GameFolder = GameBox.Text.Trim();
            // the window's mode and size belong to the Graphics page, which saves them as they are picked
            // a size typed on an older launcher that matches no scale stays as it was until another scale is picked
            var scale = MenuScaleBox.SelectedItem as MenuScaleChoice;
            if (scale != null && scale.Scale > 0) p.SetMenuScale(scale.Scale);
            // blank or not a number: the game's own default
            int bw, bh;
            p.BackgroundWidth = int.TryParse(BgWBox.Text, out bw) && bw > 0 ? bw : -1;
            p.BackgroundHeight = int.TryParse(BgHBox.Text, out bh) && bh > 0 ? bh : -1;
            p.AutoClose = AutoCloseBox.IsChecked == true;
            p.RunAsAdmin = AdminBox.IsChecked == true;
            var client = (ClientBox.SelectedItem as ComboBoxItem)?.Tag as OtherClient;
            var choosing = ClientRow.Visibility == Visibility.Visible && p.IsVanadreams;
            var release = choosing ? client?.Offered(App.State.Catalog) : null;
            var ready = release != null && OtherClient.For(p) == client && client.IsInstalled;
            // a client that is switched off for now is not in the list, and saving something else must not forget it
            if (choosing && release == null && OtherClient.For(p)?.Offered(App.State.Catalog) != null) p.Client = "ashita";
            p.Save();
            App.State.Credentials.Set(p.Id, UserBox.Text.Trim(), PassBox.Password);
            App.State.Settings.LastProfile = p.Id;
            App.State.Settings.Save();
            Reload(p.Id);
            var picked = p.IsVanadreams ? GameBox.Text.Trim() : p.GameFolder;
            Note.Text = !string.IsNullOrWhiteSpace(picked) && !GameRegistration.HasGame(GameRegistration.RootOf(picked))
                ? UiText.T("Saved, but there is no game in that folder: pick FINAL FANTASY XI, with PlayOnlineViewer beside it.")
                : UiText.T("Saved.");
            App.State.Notify();
            if (release != null && !ready) await UseClientAsync(p.Id, client, release);
        }

        /// <summary>The rest of the form is saved by now, so a download that is cancelled or fails loses nothing else.</summary>
        private async System.Threading.Tasks.Task UseClientAsync(string id, OtherClient client, ClientRelease release)
        {
            var p = Current;
            if (p == null || p.Id != id) return;
            string failed = null;
            var ready = false;
            try { ready = await InstallClientAsync(client, release); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Log.Error("install " + client.Id, ex); failed = ex is InvalidDataException || ex is System.Net.Http.HttpRequestException ? UiText.T(client.WrongFile) : ex.Message; }
            p.Client = ready ? client.Id : "ashita";
            p.Save();
            Reload(id);
            if (ready && Note.Text.Length == 0) Note.Text = UiText.T(client.Saved);
            else if (!ready) Note.Text = failed ?? UiText.T(client.NotInstalled);
            App.State.Notify();
        }

        private void New_Click(object sender, RoutedEventArgs e)
        {
            var template = App.State.Profiles.TemplatePath();
            if (template == null) { Note.Text = UiText.T("No profile to copy from; run Setup first."); return; }
            CreateFrom(template, UiText.T("New profile"), automaticBackground: true);
        }

        private void Retail_Click(object sender, RoutedEventArgs e)
        {
            var retail = App.State.Profiles.PathFor("example-retail");
            if (!File.Exists(retail)) { Note.Text = UiText.T("Ashita's retail example is missing. Open Ashita setup and choose Check and update."); return; }
            CreateFrom(retail, UiText.T("New retail profile"), retail: true);
        }

        private void Duplicate_Click(object sender, RoutedEventArgs e)
        {
            if (Current == null) return;
            CreateFrom(Current.Path, UiText.T("Copy profile"));
        }

        private void CreateFrom(string sourcePath, string title, bool retail = false, bool automaticBackground = false)
        {
            var id = Prompt.Ask(_win, title, UiText.T("Profile name:"), "");
            if (string.IsNullOrWhiteSpace(id)) return;
            id = id.Trim();
            if (!ProfileStore.IsValidId(id)) { Note.Text = UiText.T("That name has characters a file name can't take."); return; }
            var store = App.State.Profiles;
            if (store.Exists(id)) { Note.Text = id + UiText.T(" already exists."); return; }
            var copy = Profile.Load(sourcePath).DuplicateTo(store.PathFor(id), id);
            if (copy.Client != "ashita") { copy.Client = "ashita"; copy.Save(); }   // every new profile starts on Ashita
            if (retail)
            {
                // Registration may currently point to a private server. Select retail explicitly.
                copy.GameFolder = "";
                copy.BootFile = "";
                copy.Command = new LoaderCommand { Extra = "/game eAZcFcB" };
                copy.Script = "vanadreams.txt";
                copy.Save();
                App.State.Settings.LastProfile = id;
                App.State.Settings.Save();
                App.State.Notify();
                Reload(id);
                Note.Text = UiText.T(RetailClientIsolation.PickCopy);
                return;
            }
            else if (Path.GetFileName(sourcePath).StartsWith("example", StringComparison.OrdinalIgnoreCase))
            {
                copy.Command = new LoaderCommand { Server = "" };
                copy.BootFile = Path.Combine(App.State.AshitaRoot, "bootloader", "xiloader.exe");
                copy.Script = "vanadreams.txt";
                copy.Save();
            }
            if (automaticBackground)
            {
                copy.BackgroundWidth = copy.BackgroundHeight = -1;
                copy.Save();
            }
            Reload(id);
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            var p = Current;
            if (p == null) return;
            if (p.IsExample) { Note.Text = UiText.T("The shipped examples stay."); return; }
            if (MessageBox.Show(UiText.T("Send ") + p.FileName + UiText.T(" to the Recycle Bin?"), UiText.T("Delete profile"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(p.Path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            App.State.Credentials.Remove(p.Id);
            Reload(null);
        }

        private void Browse_Click(object sender, RoutedEventArgs e)
        {
            var d = new OpenFileDialog { Filter = "Executables (*.exe)|*.exe|All files (*.*)|*.*", InitialDirectory = Path.Combine(App.State.AshitaRoot, "bootloader") };
            if (d.ShowDialog() == true) BootBox.Text = d.FileName;
        }
    }
}
