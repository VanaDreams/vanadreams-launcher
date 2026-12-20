using System;
using System.Collections.Generic;
using System.Linq;

namespace Vanadreams.Services
{
    public static class AddonActions
    {
        public static string Detail(string id) =>
            id == "vanafish" ? UiText.T("Catch log") : id == "vanatunes" ? UiText.T("Manage music") : null;

        // Preserve a disabled preference during updates, including music-only refreshes.
        public static void EnableOnInstall(List<string> enabled, CatalogItem item, bool wasInstalled)
        {
            if (!wasInstalled && item.HasV4 && string.IsNullOrEmpty(item.HeldBack) &&
                !enabled.Contains(item.Id, StringComparer.OrdinalIgnoreCase)) enabled.Add(item.Id);
        }

        public static List<string> Available(Catalog catalog, IEnumerable<string> enabled, string root) =>
            enabled.Where(id => catalog.Find(id)?.IsInstalled(root) == true).ToList();

        public static string Startup(bool installed, bool enabled, bool blocked)
        {
            if (blocked) return UiText.T("Startup blocked");
            if (!installed) return UiText.T("Install before enabling");
            return enabled ? UiText.T("Startup on") : UiText.T("Startup off");
        }
    }
}
