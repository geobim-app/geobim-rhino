// geoBIM.app for Rhino — development: renders the Eto dialogs to PNG (light and dark) without Rhino.
// dotnet run -- <output folder> [name filter]
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GeoBim.Core;
using GeoBimRhino.UI;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "plan")
        {
            // LocationDialog.Make against what -GeoBIMLocation stored for the same input (tests/out/location.json)
            var p0 = new LocationDialog.ModelPoint { Key = "origin", Title = "Model origin" };
            var a = LocationDialog.Make(p0, PositionText.Parse("46.9869521994,9.4763209037,0"), null, null, 0, "auto", 25832, null);
            Console.WriteLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "plan {0} {1:0.###},{2:0.###},{3:0.###},{4} lat {5} lon {6}",
                a.Epsg, a.Origin.E, a.Origin.N, a.Origin.H, a.Origin.RotationDeg, a.Lat, a.Lon));
            return 0;
        }

        string outDir = args.Length > 0 ? args[0] : "out";
        string filter = args.Length > 1 ? args[1] : "";
        Directory.CreateDirectory(outDir);
        var app = new Eto.Forms.Application(new Eto.Wpf.Platform());
        int failed = 0;
        foreach (bool dark in new[] { false, true })
        {
            Theme.Dark = dark;
            foreach (var (name, make) in Previews.All())
            {
                if (filter.Length > 0 && !name.Contains(filter)) continue;
                try
                {
                    string file = Path.Combine(outDir, name + (dark ? "-dark" : "-light") + ".png");
                    Render(make(), file);
                    Console.WriteLine("written " + file);
                }
                catch (Exception ex) { failed++; Console.WriteLine("FAIL " + name + ": " + ex); }
            }
        }
        return failed == 0 ? 0 : 1;
    }

    /// <summary>Shows the dialog through Eto (offscreen; Eto lays out only then), draws it once it is shown, closes it</summary>
    static void Render(Eto.Forms.Window win, string file)
    {
        if (win is Eto.Forms.Form form) { RenderForm(form, file); return; }
        var dlg = (Eto.Forms.Dialog)win;
        Exception error = null;
        dlg.Location = new Eto.Drawing.Point(-20000, -20000);
        dlg.ShowInTaskbar = false;
        dlg.Shown += (s, e) => Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
        {
            try
            {
                Previews.After?.Invoke(dlg);
                Previews.After = null;
                Pump();
                var w = (System.Windows.Window)dlg.ControlObject;
                if (Environment.GetEnvironmentVariable("UI_DEBUG") == "1") Dump(dlg.Content, 0);
                var content = (System.Windows.FrameworkElement)w.Content;
                int width = (int)Math.Ceiling(content.ActualWidth), height = (int)Math.Ceiling(content.ActualHeight);
                var rtb = new RenderTargetBitmap(width * 2, height * 2, 192, 192, PixelFormats.Pbgra32);
                rtb.Render(content);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(rtb));
                using (var fs = File.Create(file)) enc.Save(fs);
            }
            catch (Exception ex) { error = ex; }
            finally { dlg.Close(); }
        }));
        dlg.ShowModal();
        if (error != null) throw error;
    }

    /// <summary>A modeless window: shown through Eto offscreen, drawn, closed</summary>
    static void RenderForm(Eto.Forms.Form form, string file)
    {
        form.Location = new Eto.Drawing.Point(-20000, -20000);
        form.ShowInTaskbar = false;
        form.Show();
        Pump();
        Previews.After?.Invoke(form);
        Previews.After = null;
        Pump();
        GeoBimRhino.UI.Theme.Fit(form);
        Pump();
        Save((System.Windows.FrameworkElement)((System.Windows.Window)form.ControlObject).Content, file);
        form.Close();
    }

    static void Save(System.Windows.FrameworkElement content, string file)
    {
        int width = (int)Math.Ceiling(content.ActualWidth), height = (int)Math.Ceiling(content.ActualHeight);
        var rtb = new RenderTargetBitmap(width * 2, height * 2, 192, 192, PixelFormats.Pbgra32);
        rtb.Render(content);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using (var fs = File.Create(file)) enc.Save(fs);
    }

    static void Dump(Eto.Forms.Control c, int depth)
    {
        if (depth > 7) return;
        var fe = c.ControlObject as System.Windows.FrameworkElement;
        if (c is Eto.Forms.Drawable)
            Console.WriteLine($"{new string(' ', depth * 2)}{c.GetType().Name} Width={c.Width} Height={c.Height} Client={((Eto.Forms.Drawable)c).ClientSize} native={fe?.ActualWidth}x{fe?.ActualHeight}");
        if (c is Eto.Forms.Container ct) foreach (var x in ct.Controls) Dump(x, depth + 1);
    }

    public static void Pump()
    {
        for (int i = 0; i < 5; i++)
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
        }
    }
}

/// <summary>The dialogs to draw, with made-up settings (no network: nothing is clicked)</summary>
static class Previews
{
    /// <summary>Runs once the dialog is shown (to put it into a state)</summary>
    public static Action<Eto.Forms.Window> After;

    sealed class FakeSettings : ISettings
    {
        readonly Dictionary<string, string> _tokens = new Dictionary<string, string> { ["https://beta.geobim.app"] = "gbp_1234567890abcdefghijklmnopqrstuvwxyzABCDEFGHIJ" };
        IonOAuth.Tokens _ion;
        public FakeSettings(bool signedIn, string clientId)
        {
            if (signedIn)
                _ion = new IonOAuth.Tokens { Access = "a", Refresh = "r", AccessExpiresUtc = DateTime.UtcNow.AddDays(7), RefreshExpiresUtc = new DateTime(2027, 3, 15, 12, 0, 0, DateTimeKind.Utc) };
            Ion = new IonAccess(clientId, "geoBIM.app (Rhino)", () => _ion, t => _ion = t, url => { });
        }
        public string Server { get; set; } = "https://beta.geobim.app";
        public string TokenFor(string server) => _tokens.TryGetValue(server, out var t) ? t : "";
        public void SetToken(string server, string token) => _tokens[server] = token;
        public string Epsg { get; set; } = "auto";
        public int DefaultUtmEpsg { get; set; } = 25832;
        public IonAccess Ion { get; }
        public string IonToken { get; set; } = "";
        public string Version => "0.4.0";
    }

    static Eto.Forms.Window Progress(UploadProgressWindow w, Action<UploadProgressWindow> state)
    {
        w.PreviewMode = true;
        After = x => state((UploadProgressWindow)x);
        return w;
    }

    static GeoBimUploadWindow GeoBim() => new GeoBimUploadWindow(
        new GeoBimUploadWindow.Job { Server = "https://beta.geobim.app", Path = "nothing.tmp", Name = "Knot" },
        "IFC, 12.4 MB, 214 elements, 1,284,000 triangles, as “Knot”",
        "Georeference: map origin, EPSG:2056 (E 2683110.25 N 1247930.10 H 412 m, rotation 0°)", null, () => { });

    static IonUploadWindow Ion() => new IonUploadWindow(
        new IonUploadWindow.Job { Path = "nothing.tmp", Name = "Knot" },
        "IFC, 12.4 MB, 214 elements, 1,284,000 triangles",
        "Georeference: east/north/up around 47.371000, 8.542000, 412 m from the map origin (LV95)\n+ geoid N 47.95 m (EGM2008 Europe) = 459.95 m ellipsoidal", null, () => { });

    public static IEnumerable<(string, Func<Eto.Forms.Window>)> All()
    {
        yield return ("upload-first", () => new UploadDialog(new UploadDialog.State
        {
            Server = "https://beta.geobim.app", Name = "Knot", Scope = "the 214 selected objects",
            Position = "model origin at Swiss LV95 E 2683110.25 N 1247930.10 H 412 m = 47.371000° N, 8.542000° E, Rhino's Location matches.",
        }));
        yield return ("upload-replace-noposition", () => new UploadDialog(new UploadDialog.State
        {
            Server = "https://viewer.geobim.app", Name = "Tower", Scope = "all 1840 visible objects", IfcSlug = "tower", Glb = false,
            Position = "this model has no position yet.",
            GeoProblemIfc = "This model has no position yet: no map origin, no map coordinates and no Rhino Location. The IFC is written without georeference, so geoBIM.app cannot place it. Set the position with Location first.",
            GeoProblemGlb = "no position (GLB)",
        }));
        yield return ("ion-signedin", () => new IonDialog(new IonDialog.State
        {
            Name = "Knot", Scope = "the 214 selected objects", Source = "map origin (Swiss LV95)", Lat = 47.371, Lon = 8.542, Elevation = 412,
            ModelN = 47.95, ModelName = "EGM2008 (Europe 5')", Ion = new FakeSettings(true, "9999").Ion,
        }));
        yield return ("ion-signedout", () => new IonDialog(new IonDialog.State
        {
            Name = "Tower", Scope = "all 1840 visible objects", Source = "Rhino's Location", Lat = 40.7128, Lon = -74.006, Elevation = 10,
            ModelN = -32.6, ModelName = "EGM2008 (1° grid)", Coarse = true, Ion = new FakeSettings(false, "9999").Ion,
        }));
        yield return ("ion-legacy", () => new IonDialog(new IonDialog.State
        {
            Name = "Knot", Scope = "the 214 selected objects", Source = "map origin (Swiss LV95)", Lat = 47.371, Lon = 8.542, Elevation = 412,
            ModelN = 47.95, ModelName = "EGM2008 (Europe 5')", Ion = new FakeSettings(false, "9999").Ion, HasToken = true,
        }));
        yield return ("ion-token", () => new IonDialog(new IonDialog.State
        {
            Name = "Knot", Scope = "the 214 selected objects", Source = "map origin (Swiss LV95)", Lat = 47.371, Lon = 8.542, Elevation = 412,
            ModelN = 47.95, ModelName = "EGM2008 (Europe 5')", DocumentN = 48.2, Ion = null, HasToken = true,
        }));
        var origin = new LocationDialog.ModelPoint { Key = "origin", Title = "Model origin", Description = "Rhino's 0, 0, 0.", Glyph = Theme.GlyphCube };
        var picked = new LocationDialog.ModelPoint { Key = "picked", Title = "Picked point", Description = "-20.4, 31.75, 0 m from the model origin.", Glyph = Theme.GlyphMap, X = -20.4, Y = 31.75 };
        var footprint = new List<(double, double)> { (-30, -10), (40, -10), (40, 45), (-30, 45) };
        yield return ("location", () => new LocationDialog(new LocationDialog.State
        {
            Points = new List<LocationDialog.ModelPoint> { origin, picked }, Selected = "origin",
            Description = "model origin at UTM 33N (ETRS89) E 389917.833 N 5819701.919 H 34, rotation 10° = 52.516300° N, 13.377700° E, Rhino's Location matches.",
            Current = new LocationDialog.Origin { E = 389917.833, N = 5819701.919, H = 34, RotationDeg = 10 }, Epsg = 25833,
            Footprint = footprint, Map = (w, o) => null, Show = w => { }, CanClear = true,
        }));
        yield return ("location-empty", () => new LocationDialog(new LocationDialog.State
        {
            Points = new List<LocationDialog.ModelPoint> { origin }, Description = "this model has no position yet.",
            Footprint = footprint, Map = (w, o) => null,
        }));
        yield return ("location-mismatch", () => new LocationDialog(new LocationDialog.State
        {
            Points = new List<LocationDialog.ModelPoint> { origin, picked }, Selected = "picked",
            Description = "model origin at Swiss LV95 E 2683110.25 N 1247930.1 H 408.5 = 47.371000° N, 8.542000° E — Rhino's Location differs.",
            Note = "Rhino's Location is 112.4 m and 0.2° away from the map origin; GLB and Cesium ion follow the map origin. GeoBIMLocation sets both to the same place.",
            Current = new LocationDialog.Origin { E = 2683110.25, N = 1247930.1, H = 408.5 }, Epsg = 2056,
            Footprint = footprint, Map = (w, o) => null, Show = w => { }, CanClear = true,
            Restore = new LocationDialog.Kept { Position = "2'684'500, 1'249'100", Height = "408.5", North = "0", PositionTyped = true },
        }));
        yield return ("location-done", () =>
        {
            var plan = LocationDialog.Make(picked, PositionText.Parse("389977.723, 5819688.633"), null, 34, 10, "auto", 25832, 25833);
            return new LocationDoneDialog("Picked point", plan, w => { });
        });
        yield return ("ask-units", () => new AskDialog("geobim", "Upload to geoBIM.app", Theme.Kind.Warning,
            "The selection is only 5 mm across, and the document is in Millimeters — check the units (Document Properties → Units: change them and let Rhino scale the objects, or scale them yourself).", "Upload anyway"));
        yield return ("progress-geobim-sending", () => Progress(GeoBim(), w => { w.Step(1, "as a new model", false); w.PreviewBar(0.42); w.Detail("42 %"); }));
        yield return ("progress-geobim-ready", () => Progress(GeoBim(), w => { w.Step(2, "as “knot”"); w.Note("The document remembers it: the next upload replaces it (save the document to keep that)."); w.Ready(null, "https://beta.geobim.app/?model=knot\nPlacement: IfcMapConversion EPSG:2056"); }));
        yield return ("progress-ion-failed", () => Progress(Ion(), w => { w.Step(2, null, false); w.PreviewBar(0.7); w.Failed("The upload failed: Cesium ion refused the sign-in: invalid_grant"); }));
        yield return ("progress-ion-tiling", () => Progress(Ion(), w => { w.Step(3, "37 %"); }));
        yield return ("settings", () => new SettingsDialog(new FakeSettings(true, "9999")));
        yield return ("settings-token", () => new SettingsDialog(new FakeSettings(false, "")));
    }
}
