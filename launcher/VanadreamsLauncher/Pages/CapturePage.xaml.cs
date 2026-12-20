using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Vanadreams.Services;

namespace Vanadreams.Pages
{
    public sealed class CaptureRow
    {
        public CaptureSummary Summary { get; set; }
        public string Fingerprint { get; set; }
        public string Title => Summary.Name + "  " + JobName(Summary.MainJob) + Summary.MainLevel;
        public string Detail => UiText.F("{0} · {1} · {2} items · {3:N0} gil · {4} spells · {5} key items", Summary.CapturedOn, Summary.CapturedAt, Summary.Items, Summary.Gil, Summary.Spells, Summary.KeyItems);
        public static string JobName(int id)
        {
            var names = new[] { "", "WAR", "MNK", "WHM", "BLM", "RDM", "THF", "PLD", "DRK", "BST", "BRD", "RNG", "SAM", "NIN", "DRG", "SMN", "BLU", "COR", "PUP", "DNC", "SCH", "GEO", "RUN" };
            return id > 0 && id < names.Length ? names[id] : "";
        }
    }

    public partial class CapturePage : UserControl
    {
        private readonly MainWindow _win;
        private readonly List<CaptureRow> _rows = new List<CaptureRow>();
        private string Folder => Path.Combine(App.State.AshitaRoot, "config", "charcapture");
        private CaptureRow Current => List.SelectedItem as CaptureRow;

        public CapturePage(MainWindow win)
        {
            InitializeComponent();
            _win = win;
            Load();
        }

        private void Load()
        {
            var accounts = CaptureSelection.Accounts(App.State.Profiles.LoadAll(), id => App.State.Credentials.Get(id)?.User);
            Account.ItemsSource = accounts;
            Account.Visibility = accounts.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
            if (accounts.Length == 1) Account.SelectedIndex = 0;
            _rows.Clear();
            if (Directory.Exists(Folder))
                foreach (var f in Directory.GetFiles(Folder, "*.json").OrderByDescending(File.GetLastWriteTime))
                {
                    try
                    {
                        using (CaptureSelection.ReadLock(f))
                        {
                            var s = CaptureSummary.Read(f);
                            if (s != null) _rows.Add(new CaptureRow { Summary = s, Fingerprint = ClientInstall.Sha256Of(f) });
                        }
                    }
                    catch (Exception ex) { Log.Warn("snapshot unreadable " + f + ": " + ex.Message); }
                }
            List.ItemsSource = null; List.ItemsSource = _rows;
            Heading.Text = _rows.Count == 0 ? UiText.T("✦ Snapshots · none yet") : UiText.T("✦ Snapshots · ") + _rows.Count;
            if (_rows.Count > 0) List.SelectedIndex = 0; else Show(null);
        }

        private void List_SelectionChanged(object sender, SelectionChangedEventArgs e) => Show(Current);

        private void Show(CaptureRow row)
        {
            Result.Text = "";
            if (row == null) { UploadState.Text = ""; SelName.Text = UiText.T("Nothing to send"); SelMeta.Text = UiText.T("Take a snapshot in game first."); SelUser.Text = ""; SendButton.IsEnabled = false; ImportButton.IsEnabled = false; StatusButton.IsEnabled = false; return; }
            var s = row.Summary;
            SelName.Text = s.Name;
            SelMeta.Text = UiText.F("Captured on {0}, {1}. {2} KB.", s.CapturedOn, s.CapturedAt, s.Bytes / 1024);
            var user = Account.SelectedItem as string;
            SelUser.Text = user != null ? UiText.T("Files under Vanadreams login ") + user + "." :
                Account.Items.Count > 1 ? UiText.T("Choose a VanaDreams login.") :
                UiText.T("No Vanadreams login remembered: set one on the Profiles page, it's what the snapshot is filed under.");
            SelUser.Foreground = (Brush)FindResource(user == null ? "Warn" : "Cream");
            SendButton.IsEnabled = StatusButton.IsEnabled = user != null;
            ImportButton.IsEnabled = _selection.CanImport(user, s.Name, row.Fingerprint, App.State.Settings.CaptureUrl);
            UploadState.Text = user == null ? "" : ImportButton.IsEnabled
                ? UiText.T("Import uses the last upload for this character and login.")
                : UiText.T("Send this snapshot before requesting import.");
        }

        private CaptureSelection _selection => App.State.CaptureReceipt;
        private enum ActionKind { Send, Import, Status }
        private async void Send_Click(object sender, RoutedEventArgs e) => await Run(ActionKind.Send);
        private async void Import_Click(object sender, RoutedEventArgs e) => await Run(ActionKind.Import);
        private async void Status_Click(object sender, RoutedEventArgs e) => await Run(ActionKind.Status);

        private async System.Threading.Tasks.Task Run(ActionKind action)
        {
            var row = Current;
            var user = Account.SelectedItem as string;
            if (row == null || user == null || !List.IsEnabled) return;
            var s = row.Summary;
            var uploader = new CaptureUploader { Url = App.State.Settings.CaptureUrl };
            List.IsEnabled = Account.IsEnabled = SendButton.IsEnabled = ImportButton.IsEnabled = StatusButton.IsEnabled = false;
            Result.Text = action == ActionKind.Send ? UiText.T("Sending…") :
                action == ActionKind.Import ? UiText.T("Asking…") : UiText.T("Checking…");
            Result.Foreground = (Brush)FindResource("Mist");
            UploadResult result;
            try
            {
                if (action == ActionKind.Status)
                    result = await uploader.StatusAsync(s.Name, user);
                else
                {
                    // Ensure the bytes read by SendAsync match the displayed capture.
                    System.Threading.Tasks.Task<UploadResult> request;
                    using (CaptureSelection.ReadLock(s.Path))
                    {
                        if (row.Fingerprint != ClientInstall.Sha256Of(s.Path))
                            throw new IOException(UiText.T("Snapshot changed. Reopen Capture before sending."));
                        if (action == ActionKind.Send)
                        {
                            _selection.Record(null, null, null, null);
                            request = uploader.SendAsync(s.Path, user);
                        }
                        else
                        {
                            if (!_selection.CanImport(user, s.Name, row.Fingerprint, uploader.Url))
                                throw new InvalidOperationException(UiText.T("Send this snapshot before requesting import."));
                            request = uploader.RequestImportAsync(s.Name, user);
                        }
                    }
                    result = await request;
                    if (action == ActionKind.Send && result.Ok)
                    {
                        _selection.Record(user, s.Name, row.Fingerprint, uploader.Url);
                        result.Message = UiText.F("Sent. Reference {0}.", result.Reference);
                    }
                }
            }
            catch (Exception ex) { result = new UploadResult { Message = ex.Message }; }
            finally
            {
                Account.IsEnabled = List.IsEnabled = true;
                Show(Current);
            }
            Result.Text = result.Message;
            Result.Foreground = (Brush)FindResource(result.Ok ? "Ok" :
                action == ActionKind.Status && result.State != null && result.State != "refused" && result.State != "failed" ? "Mist" : "Bad");
        }

        private void Folder_Click(object sender, RoutedEventArgs e)
        {
            try { Directory.CreateDirectory(Folder); Process.Start(new ProcessStartInfo("explorer.exe", "\"" + Folder + "\"") { UseShellExecute = true }); } catch (Exception ex) { Log.Warn(ex.Message); }
        }
    }
}
