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
        public static MapPage.Pick Show(MapPage.Options o)
        {
            MapPage.Pick picked = null;
            var web = new Eto.Forms.WebView();
            var info = new Eto.Forms.Label { Text = o.Pick ? "Click the point on the map, or search a place or address." : "Orange: the model's outline." };
            var ok = new Eto.Forms.Button { Text = o.Pick ? "OK" : "Close", Enabled = !o.Pick };
            var cancel = new Eto.Forms.Button { Text = "Cancel", Visible = o.Pick };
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
                info.Text = MapPage.Describe(picked);
                ok.Enabled = true;
            };
            ok.Click += (s, e) => dlg.Close(true);
            cancel.Click += (s, e) => dlg.Close(false);
            dlg.DefaultButton = ok;
            dlg.AbortButton = o.Pick ? cancel : ok;

            var buttons = new Eto.Forms.StackLayout { Orientation = Eto.Forms.Orientation.Horizontal, Spacing = 6, Padding = new Eto.Drawing.Padding(10, 8) };
            buttons.Items.Add(new Eto.Forms.StackLayoutItem(info, Eto.Forms.VerticalAlignment.Center, true));
            buttons.Items.Add(ok);
            buttons.Items.Add(cancel);
            var layout = new Eto.Forms.DynamicLayout();
            layout.Add(web, yscale: true);
            layout.Add(buttons);
            dlg.Content = layout;
            web.LoadHtml(MapPage.Html(o));
            bool result = dlg.ShowModal(Rhino.UI.RhinoEtoApp.MainWindow);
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
