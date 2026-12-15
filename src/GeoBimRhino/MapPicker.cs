// geoBIM.app for Rhino
// © 2026 Christof Lorenz
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Threading.Tasks;
using GeoBim.Core;

namespace GeoBimRhino
{
    /// <summary>
    /// The map window: an Eto WebView around the core's map page (<see cref="MapPage"/>: maps, search box,
    /// model outline, Mapterhorn terrain). Pick mode: a click places the marker, OK returns
    /// latitude/longitude. Show mode: just the map.
    /// </summary>
    public static class MapPicker
    {
        /// <summary>Shows the map; in pick mode the clicked position, else null</summary>
        public static MapPage.Pick Show(MapPage.Options o, Eto.Forms.Window owner = null)
        {
            MapPage.Pick picked = null;
            UI.Theme.Dark = Rhino.Runtime.HostUtils.RunningInDarkMode;
            var web = new Eto.Forms.WebView();
            var status = new UI.Theme.Status();
            status.Set(UI.Theme.Kind.Info, o.Pick ? "Click the point on the map, or search a place or address." : "Orange: the model's outline.");
            var ok = UI.Theme.Primary(o.Pick ? "OK" : "Close");
            var cancel = UI.Theme.Secondary("Cancel");
            ok.Enabled = !o.Pick;
            var dlg = new Eto.Forms.Dialog<bool> { Title = o.Title, Resizable = true, ClientSize = new Eto.Drawing.Size(1000, 700), Padding = 0 };
            web.DocumentTitleChanged += (s, e) =>
            {
                var m = MapPage.Parse(e.Title);
                if (m.Kind == MapPage.MessageKind.Search)
                {
                    RunSearch(web, m.SearchText);
                    return;
                }
                if (m.Kind != MapPage.MessageKind.Position) return;
                // the height arrives after the click; it only counts for the position it was read for
                if (m.Terrain != null && (picked == null || picked.Lat != m.Lat || picked.Lon != m.Lon)) return;
                picked = MapPage.Apply(picked, m);
                status.Set(UI.Theme.Kind.Success, MapPage.Describe(picked));
                ok.Enabled = true;
            };
            ok.Click += (s, e) => dlg.Close(true);
            cancel.Click += (s, e) => dlg.Close(false);
            dlg.KeyDown += (s, e) => { if (e.Key == Eto.Forms.Keys.Escape) { e.Handled = true; dlg.Close(false); } };

            // the frame in the dialogs' look (UI/Theme.cs): the map, the footer with what was picked and the buttons
            var layout = new Eto.Forms.TableLayout { BackgroundColor = UI.Theme.C(UI.Theme.P.Surface) };
            layout.Rows.Add(new Eto.Forms.TableRow(web) { ScaleHeight = true });
            layout.Rows.Add(new Eto.Forms.TableRow(o.Pick ? UI.Theme.Footer(status, cancel, ok) : UI.Theme.Footer(status, ok)));
            dlg.Content = layout;
            web.LoadHtml(MapPage.Html(o));
            bool result = dlg.ShowModal(owner ?? Rhino.UI.RhinoEtoApp.MainWindow);
            return o.Pick && result ? picked : null;
        }

        /// <summary>Search for the page off the UI thread; the hits go back as showHits(…)</summary>
        static void RunSearch(Eto.Forms.WebView web, string text)
        {
            Task.Run(async () =>
            {
                string js = await MapPage.SearchScript(text).ConfigureAwait(false);
                Eto.Forms.Application.Instance.AsyncInvoke(() =>
                {
                    try { web.ExecuteScriptAsync(js); } catch { /* window closed meanwhile */ }
                });
            });
        }
    }
}
