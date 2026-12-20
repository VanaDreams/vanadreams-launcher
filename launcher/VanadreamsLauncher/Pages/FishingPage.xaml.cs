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
    public sealed class CatchRow
    {
        public string When { get; set; }
        public string Kind { get; set; }
        public string What { get; set; }
        public string Bite { get; set; }
        public string Skill { get; set; }
        public Brush Brush => (Brush)Application.Current.FindResource(Kind == "catch" || Kind == "skillup" ? "Ok" : Kind == "lost" || Kind == "break" ? "Bad" : "Mist");
    }

    public partial class FishingPage : UserControl
    {
        private readonly MainWindow _win;
        private string LogPath => Path.Combine(App.State.AshitaRoot, "config", "vanafish", "catchlog.csv");

        private readonly AddonsPage _parent;
        private void Back_Click(object sender, RoutedEventArgs e)
        {
            var page = _parent ?? new AddonsPage(_win);
            _win.Navigate(page);
            page.ShowItem("vanafish");
        }

        public FishingPage(MainWindow win, AddonsPage parent = null)
        {
            InitializeComponent();
            _win = win;
            _parent = parent;
            var state = App.State;
            var item = state.Catalog.Find("vanafish");
            var installed = item != null && item.IsInstalled(state.AshitaRoot);
            State.Text = item == null ? UiText.T("Not in the catalogue yet.") : installed ? UiText.T("✓ Installed") : UiText.T("VanaFish is not installed. Saved catches are still available.");
            State.Foreground = (Brush)FindResource(installed ? "Ok" : "Warn");
            if (!string.IsNullOrWhiteSpace(state.AshitaRoot)) LoadLog();
            else Heading.Text = UiText.T("Choose the Ashita folder in Settings to view catches.");
        }

        private void LoadLog()
        {
            var rows = new List<CatchRow>();
            try
            {
                if (File.Exists(LogPath))
                    foreach (var entry in CatchLog.Latest(LogPath))
                        rows.Add(new CatchRow
                        {
                            When = entry.When, Kind = entry.Kind, What = entry.What,
                            Bite = string.Join(" · ", new[] { entry.Bite, entry.Feeling }.Where(x => x.Length > 0)),
                            Skill = (entry.Tenths / 10).ToString("0.0")
                        });
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Services.Log.Warn(ex.Message);
                Heading.Text = UiText.T("Catch log unavailable. Reopen this page to retry.");
                return;
            }
            Log.ItemsSource = rows;
            Heading.Text = rows.Count == 0 ? UiText.T("✦ Catch log · nothing yet") : UiText.F("✦ Catch log · latest {0} entries", rows.Count);
            var catches = rows.Count(r => r.Kind == "catch");
            var top = rows.Where(r => r.Kind == "catch").GroupBy(r => r.What).OrderByDescending(g => g.Count()).Take(3).Select(g => g.Key + " ×" + g.Count());
            Totals.Text = rows.Count == 0 ? "" : UiText.F("{0} caught · {1} lost · {2} skill-ups\n", catches, rows.Count(r => r.Kind == "lost"), rows.Count(r => r.Kind == "skillup")) + string.Join(", ", top);
        }

        private void Folder_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(App.State.AshitaRoot)) return;
            try { var d = Path.GetDirectoryName(LogPath); Directory.CreateDirectory(d); Process.Start(new ProcessStartInfo("explorer.exe", "\"" + d + "\"") { UseShellExecute = true }); } catch (Exception ex) { Services.Log.Warn(ex.Message); }
        }
    }
}
