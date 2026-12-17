using System.Text.Json;

namespace MSFSBlindAssist.SimConnect
{
    /// <summary>
    /// Reads the debugger's page list for the sim's toolbar and panel pages: every one of them is a
    /// <c>coui://html_UI/Global/Panel.html</c> page (the URL's case varies), told apart only by what
    /// runs in it, never by its title, which the sim translates.
    /// </summary>
    internal static class SimToolbarPageList
    {
        private const string PanelUrlNeedle = "Global/Panel.html";

        /// <summary>
        /// The <c>Panel.html</c> pages in list order; null for a list that cannot be read, so a
        /// caller never takes "could not tell" for "no page".
        /// </summary>
        public static IReadOnlyList<SimPanelPage>? PanelPages(string pagelistJson)
        {
            try
            {
                using var doc = JsonDocument.Parse(pagelistJson);
                if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;
                var pages = new List<SimPanelPage>();
                foreach (var view in doc.RootElement.EnumerateArray())
                {
                    if (view.ValueKind != JsonValueKind.Object) continue;
                    if (!view.TryGetProperty("url", out var u) || u.ValueKind != JsonValueKind.String) continue;
                    if ((u.GetString() ?? "").IndexOf(PanelUrlNeedle, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (!TryReadId(view, out int id)) continue;
                    string title = view.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String
                        ? t.GetString() ?? "" : "";
                    pages.Add(new SimPanelPage(id, title));
                }
                return pages;
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException) { return null; }
        }

        /// <summary>A page's id, written as a number or as a string.</summary>
        internal static bool TryReadId(JsonElement view, out int id)
        {
            id = 0;
            if (!view.TryGetProperty("id", out var idEl)) return false;
            if (idEl.ValueKind == JsonValueKind.Number) return idEl.TryGetInt32(out id);
            return idEl.ValueKind == JsonValueKind.String
                && int.TryParse(idEl.GetString(), System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture, out id);
        }
    }
}
