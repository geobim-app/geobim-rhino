// geoBIM.app for Rhino
// © 2026 Christof Lorenz
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Eto.Forms;
using GeoBim.Core;

namespace GeoBimRhino.UI
{
    /// <summary>
    /// Location as a dialog, as in geoBIM.app for Revit (its UI/LocationWindow.cs): a point of the model, its position
    /// (map coordinates or latitude/longitude, typed or picked on the map), its height above sea level and map north.
    /// The preview shows what will be written; the command writes it after OK (the map origin, and Rhino's Location
    /// where the coordinate system converts). The dialog never touches the document: it gets what it shows from the
    /// command and returns a <see cref="Plan"/>. To pick in the model it closes with a <see cref="Request"/>, and the
    /// command opens it again with <see cref="State.Restore"/>.
    /// </summary>
    public class LocationDialog : Dialog<bool>
    {
        /// <summary>A point of the model, metres</summary>
        public class ModelPoint
        {
            public string Key, Title, Description, Glyph;
            public double X, Y, Z;
        }

        /// <summary>A map origin: map coordinates of the model origin and map north, degrees clockwise from +Y</summary>
        public class Origin
        {
            public double E, N, H, RotationDeg;

            /// <summary>Map coordinates of a model point (metres)</summary>
            public (double E, double N, double H) ToMap(double x, double y, double z)
            {
                double t = RotationDeg * Math.PI / 180, c = Math.Cos(t), s = Math.Sin(t);
                return (E + c * x - s * y, N + s * x + c * y, H + z);
            }
        }

        /// <summary>What the command read from the document</summary>
        public class State
        {
            public List<ModelPoint> Points;
            public string Selected;            // the point to start with (its key), else the first
            public string Description;         // where the document is now
            public string Note;                // above the cards: Rhino's Location differs, the objects lie in map coordinates
            public Theme.Kind NoteKind = Theme.Kind.Warning;
            public Origin Current;             // the stored map origin
            public int? Epsg;                  // the document's coordinate system, when known
            public bool ModelHeights;          // the z values already are heights above sea level
            public double? LocationLat, LocationLon;   // Rhino's Location (where the map starts without a map origin)
            public List<(double X, double Y)> Footprint;   // outline of the visible objects, metres
            public string EpsgSetting = "auto";
            public int DefaultUtm = 25832;
            /// <summary>Opens the map over the dialog; the picked spot or null</summary>
            public Func<Window, MapPage.Options, MapPage.Pick> Map;
            /// <summary>Shows the model on the map; null when it has no position</summary>
            public Action<Window> Show;
            public bool CanClear;              // a map origin is stored
            public Kept Restore;               // what was typed before the dialog closed to pick in the model
        }

        /// <summary>What the user typed, kept while the dialog is closed to pick in the model</summary>
        public class Kept
        {
            public string Position, Epsg, Height, North, HeightHint;
            public bool PositionTyped;
        }

        /// <summary>What Location writes; <see cref="Error"/> says what is missing</summary>
        public class Plan
        {
            public string Error;
            public int Epsg;
            public double E, N, H;             // the point
            public Origin Origin;              // the model origin
            public double? Lat, Lon, Convergence;   // the model origin, where the coordinate system converts
        }

        public enum Request { None, PickPoint, NorthFromPoints, Clear }

        readonly State _st;
        readonly List<(Theme.Choice Choice, ModelPoint Point)> _points = new List<(Theme.Choice, ModelPoint)>();
        readonly Theme.ChoiceGroup _group;
        readonly Theme.Input _position = new Theme.Input();
        readonly Theme.Input _epsg = new Theme.Input();
        readonly Theme.Input _height = new Theme.Input();
        readonly Theme.Input _north = new Theme.Input();
        readonly Label _heightHint = Theme.Hint();
        readonly Theme.Callout _preview = new Theme.Callout();
        readonly Theme.FlatButton _ok = Theme.Primary("Set location");
        bool _positionTyped;   // the user changed the position: point changes no longer refill it
        bool _filling;

        /// <summary>The plan to write, set when the user pressed OK</summary>
        public Plan Outcome { get; private set; }

        /// <summary>The point the plan is for</summary>
        public ModelPoint ChosenPoint => Point;

        /// <summary>Why the dialog closed without a plan: to pick in the model, or to remove the map origin</summary>
        public Request Requested { get; private set; }

        public Kept Keep() => new Kept
        {
            Position = _position.Text, Epsg = _epsg.Text, Height = _height.Text, North = _north.Text,
            HeightHint = _heightHint.Text, PositionTyped = _positionTyped,
        };

        public LocationDialog(State state)
        {
            _st = state;
            foreach (var p in state.Points) _points.Add((new Theme.Choice(p.Glyph ?? Theme.GlyphPin, p.Title, p.Description), p));
            _group = new Theme.ChoiceGroup(_points.Select(x => x.Choice).ToArray());
            _group.Select((_points.FirstOrDefault(x => x.Point.Key == state.Selected).Choice ?? _points[0].Choice));

            var pick = Theme.Link(state.Points.Count > 1 ? "Pick another point in the model…" : "Pick a point in the model…", Theme.GlyphTouch);
            pick.ToolTip = "With object snaps, in any view.";
            pick.Click += (o, e) => Close(Request.PickPoint);

            var map = new Theme.FlatButton("Map…", Theme.ButtonKind.Secondary, Theme.GlyphMap, 88);
            map.Visible = state.Map != null;
            map.Click += (o, e) => PickOnMap();
            var posRow = Theme.Row(8, false, _position, map);
            posRow.Items[0] = new StackLayoutItem(_position, VerticalAlignment.Stretch, true);

            var twoPoints = Theme.Link("Draw it in the model…", Theme.GlyphTouch);
            twoPoints.ToolTip = "Two points: a line pointing to map north.";
            twoPoints.Click += (o, e) => Close(Request.NorthFromPoints);

            var epsgBox = new Panel { Content = _epsg, Width = 140 };
            var body = Theme.Stack(
                state.Note != null ? Theme.Spaced(new Theme.Callout(state.NoteKind, state.Note)) : null,
                Theme.Card("Which point of the model", _group.View(_points.Count == 2), Theme.Pad(Theme.Row(0, pick), 0, 10, 0, 0)),
                Theme.Card("Where it lies",
                    Theme.Field("Position", posRow, Theme.Hint("Map coordinates E, N (2'683'110.25, 1'247'930.10 or 32 373 064, 5 612 345) " +
                        "or latitude, longitude (46.98695, 9.47632, as Google Maps copies them). A place or an address: search it on the map.")),
                    Theme.Columns(
                        Theme.Field("Height above sea level (m)", _height, _heightHint, 0),
                        Theme.Stack(
                            Theme.Field("Map north (°)", _north, Theme.Hint("Clockwise from the model's +Y: 0 when +Y points to map north, 90 when +X does."), 0),
                            Theme.Pad(Theme.Row(0, twoPoints), 0, 6, 0, 0))),
                    Theme.Pad(new Theme.Disclosure("Coordinate system (EPSG)",
                        Theme.Field(null, Theme.Row(0, epsgBox), Theme.Hint("Empty: automatic. From the numbers (UTM without zone prefix: this document's zone, " +
                            "else the one in Settings); for latitude, longitude LV95 in Switzerland, else the UTM zone there."), 0)), 0, 12, 0, 0)),
                _preview);

            var links = new List<Control>();
            if (state.Show != null)
            {
                var show = Theme.Link("Show on map", Theme.GlyphMap);
                show.Click += (o, e) => state.Show(this);
                links.Add(show);
            }
            if (state.CanClear)
            {
                var clear = Theme.Link("Remove the map origin", Theme.GlyphDelete);
                clear.ToolTip = "The IFC export then no longer uses it; Rhino's Location stays as it is.";
                clear.Click += (o, e) => Close(Request.Clear);
                links.Add(clear);
            }
            var cancel = Theme.Secondary("Cancel");
            cancel.Click += (o, e) => Close(false);
            Theme.Layout(this, "origin", "Location", "Now: " + state.Description, body,
                links.Count > 0 ? Theme.Row(16, links.ToArray()) : null, cancel, _ok);
            _ok.Click += (o, e) => { if (Outcome != null) Close(true); };

            _north.Text = F(state.Current?.RotationDeg ?? 0, "0.######");
            FillFromCurrent();
            _heightHint.Text = state.ModelHeights
                ? "The model's z values are heights above sea level: the point's z."
                : state.Current != null
                    ? "Now the point's height by the map origin. A point picked on the map gets the terrain height."
                    : "Type it, or pick the point on the map to get the terrain height there (the point is then taken to be on the ground).";

            if (state.Restore is Kept k)
            {
                _filling = true;
                _position.Text = k.Position ?? ""; _epsg.Text = k.Epsg ?? ""; _height.Text = k.Height ?? ""; _north.Text = k.North ?? "";
                _heightHint.Text = k.HeightHint ?? _heightHint.Text; _positionTyped = k.PositionTyped;
                _filling = false;
                if (!_positionTyped) FillFromCurrent();
            }

            _group.Changed += (o, e) => { if (!_positionTyped) FillFromCurrent(); Update(); };
            _position.Field.TextChanged += (o, e) => { if (!_filling && _position.Field.HasFocus) _positionTyped = true; Update(); };
            _epsg.Field.TextChanged += (o, e) => Update();
            _height.Field.TextChanged += (o, e) => Update();
            _north.Field.TextChanged += (o, e) => Update();
            Update();
            Shown += (o, e) => _position.Field.Focus();
        }

        void Close(Request r)
        {
            Requested = r;
            Close(false);
        }

        ModelPoint Point => _points[Math.Max(0, _group.Index)].Point;

        /// <summary>The point's map coordinates by the stored map origin, when there is one</summary>
        (double E, double N, double H)? CurrentOfPoint()
        {
            if (_st.Current == null) return null;
            var p = Point;
            return _st.Current.ToMap(p.X, p.Y, p.Z);
        }

        void FillFromCurrent()
        {
            _filling = true;
            if (CurrentOfPoint() is var c && c != null)
            {
                _position.Text = F(c.Value.E) + ", " + F(c.Value.N);
                _height.Text = F(_st.ModelHeights ? Point.Z : c.Value.H);
            }
            else if (_st.ModelHeights) _height.Text = F(Point.Z);
            _filling = false;
        }

        static double? Number(string text)
        {
            var t = (text ?? "").Trim().Replace(',', '.');
            return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && !double.IsNaN(v) && !double.IsInfinity(v) ? v : (double?)null;
        }

        /// <summary>The plan for what is typed now; its Error says what cannot be read or is missing</summary>
        Plan Current()
        {
            var pos = PositionText.Parse(_position.Text);
            if (!string.IsNullOrWhiteSpace(_position.Text) && pos == null)
                return new Plan { Error = "The position is neither map coordinates nor latitude, longitude (use a decimal point: 46.98695, 9.47632)." };
            int? epsg = null;
            if (!string.IsNullOrWhiteSpace(_epsg.Text))
            {
                if (int.TryParse(_epsg.Text.Replace("EPSG:", "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int code) && code > 0) epsg = code;
                else return new Plan { Error = "The EPSG code is a number (2056, 25832, …), or empty for automatic." };
            }
            double? height = null;
            if (!string.IsNullOrWhiteSpace(_height.Text))
            {
                height = Number(_height.Text);
                if (height == null) return new Plan { Error = "The height is a number in metres." };
            }
            double? north = string.IsNullOrWhiteSpace(_north.Text) ? 0 : Number(_north.Text);
            if (north == null) return new Plan { Error = "Map north is a number of degrees." };
            return Make(Point, pos, epsg, height, north.Value, _st.EpsgSetting, _st.DefaultUtm, _st.Epsg);
        }

        static bool PlainUtm(int? epsg) => epsg is int c && (c >= 25828 && c <= 25838 || c >= 32601 && c <= 32660);

        /// <summary>
        /// Works out what Location writes, as geoBIM.app for Revit's LocationPlanner does: the coordinate system (typed,
        /// fixed in Settings, the document's own where the numbers cannot tell, else from the numbers), the point's map
        /// coordinates and the map origin that puts it there.
        /// </summary>
        public static Plan Make(ModelPoint p, PositionText pos, int? typedEpsg, double? height, double north, string setting, int defaultUtm, int? documentEpsg)
        {
            var plan = new Plan();
            if (pos == null) { plan.Error = "Give the position: map coordinates (E, N) or latitude, longitude."; return plan; }
            if (pos.Kind == PositionText.Kinds.Address) { plan.Error = "A place or address: search it on the map (Map…) and pick the spot."; return plan; }

            var s = (setting ?? "auto").Replace("EPSG:", "").Trim();
            int? fixedEpsg = !s.Equals("auto", StringComparison.OrdinalIgnoreCase) && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int f) ? f : (int?)null;
            if (pos.Kind == PositionText.Kinds.Map)
            {
                var guess = CrsDetect.Guess(pos.E, pos.N, defaultUtm);
                int? epsg = typedEpsg ?? fixedEpsg;
                if (epsg == null && documentEpsg != null &&
                    (PlainUtm(documentEpsg) && PlainUtm(guess.Epsg) || guess.Candidates.Any(c => c.Epsg == documentEpsg)))
                    epsg = documentEpsg;
                epsg = epsg ?? guess.Epsg;
                if (epsg == null)
                {
                    plan.Error = $"The coordinate system cannot be told from these numbers ({guess.Region}): type its EPSG code.";
                    return plan;
                }
                plan.Epsg = epsg.Value;
                plan.E = pos.E;
                plan.N = pos.N;
            }
            else
            {
                int? epsg = typedEpsg ?? (fixedEpsg != null && GeoProj.Supports(fixedEpsg.Value) ? fixedEpsg : GeoProj.DefaultEpsg(pos.Lat, pos.Lon));
                if (epsg == null) { plan.Error = "South of the equator: give map coordinates (the plugin converts LV95 and northern UTM zones)."; return plan; }
                if (!GeoProj.ToMap(epsg.Value, pos.Lat, pos.Lon, out plan.E, out plan.N))
                {
                    plan.Error = $"EPSG:{epsg} cannot be converted from latitude/longitude by the plugin (it does LV95 and UTM): give map coordinates.";
                    return plan;
                }
                plan.Epsg = epsg.Value;
            }

            double? h = height ?? pos.H;
            if (h == null) { plan.Error = "Give the height of the point above sea level."; return plan; }
            plan.H = h.Value;

            double rot = Math.IEEERemainder(pos.RotationDeg ?? north, 360);
            double t = rot * Math.PI / 180, cr = Math.Cos(t), sr = Math.Sin(t);
            plan.Origin = new Origin { E = plan.E - (cr * p.X - sr * p.Y), N = plan.N - (sr * p.X + cr * p.Y), H = plan.H - p.Z, RotationDeg = rot };
            if (GeoProj.ToLatLon(plan.Epsg, plan.Origin.E, plan.Origin.N, out double lat, out double lon))
            {
                plan.Lat = lat;
                plan.Lon = lon;
                plan.Convergence = GeoProj.Convergence(plan.Epsg, lat, lon);
            }
            return plan;
        }

        void Update()
        {
            Outcome = null;
            var plan = Current();
            if (plan.Error != null)
            {
                _preview.Set(string.IsNullOrWhiteSpace(_position.Text) ? Theme.Kind.Info : Theme.Kind.Warning, plan.Error);
                _ok.Enabled = false;
                return;
            }

            var o = plan.Origin;
            string text = $"Will set {GeoProj.Name(plan.Epsg)} (EPSG:{plan.Epsg}).\n" +
                          $"The point: E {F(plan.E)}  N {F(plan.N)}  H {F(plan.H)} m\n" +
                          $"The model origin: E {F(o.E)}  N {F(o.N)}  H {F(o.H)} m" + (o.RotationDeg != 0 ? $", map north {F(o.RotationDeg, "0.###")}°" : "") + "\n";
            text += plan.Lat != null
                ? $"Rhino's Location {F(plan.Lat.Value, "0.000000")}°, {F(plan.Lon.Value, "0.000000")}°, the same place."
                : $"Rhino's Location stays as it is (the plugin does not convert EPSG:{plan.Epsg} to latitude, longitude).";
            var kind = Theme.Kind.Info;
            if (CurrentOfPoint() is var c && c != null && _st.Epsg == plan.Epsg)
            {
                double moved = Math.Sqrt((c.Value.E - plan.E) * (c.Value.E - plan.E) + (c.Value.N - plan.N) * (c.Value.N - plan.N));
                if (moved > 1000) { text += $"\nThe point moves {F(moved / 1000, "0.#")} km from where it was: check the height."; kind = Theme.Kind.Warning; }
            }
            _preview.Set(kind, text);
            _ok.Enabled = true;
            Outcome = plan;
        }

        /// <summary>The map; a picked spot becomes the position, its terrain the height</summary>
        async void PickOnMap()
        {
            if (_st.Map == null) return;
            var p = Point;
            var o = new MapPage.Options { Title = "geoBIM.app — position of the " + p.Title.ToLowerInvariant(), Pick = true };
            var plan = Current();
            double north = Number(_north.Text) ?? 0;
            if (plan.Error == null && GeoProj.ToLatLon(plan.Epsg, plan.E, plan.N, out double lat, out double lon)) { o.Lat = lat; o.Lon = lon; }
            else if (_st.LocationLat != null) { o.Lat = _st.LocationLat; o.Lon = _st.LocationLon; }
            o.Swiss = o.Lat != null && GeoProj.DefaultEpsg(o.Lat.Value, o.Lon.Value) == 2056;   // else BKG's map over central Europe
            if (_st.Footprint != null)
            {
                double t = north * Math.PI / 180, c = Math.Cos(t), s = Math.Sin(t);
                o.Outline = _st.Footprint.Select(q => (c * (q.X - p.X) - s * (q.Y - p.Y), s * (q.X - p.X) + c * (q.Y - p.Y))).ToList();
            }

            var pick = _st.Map(this, o);
            if (pick == null) return;
            _positionTyped = true;
            _position.Text = F(pick.Lat, "0.0000000") + ", " + F(pick.Lon, "0.0000000");
            double? terrain = pick.Terrain;
            string source = "Mapterhorn";

            // in Switzerland swisstopo's height model (a network call on the user's action)
            if (GeoProj.DefaultEpsg(pick.Lat, pick.Lon) == 2056 && GeoProj.ToMap(2056, pick.Lat, pick.Lon, out double e, out double n) && GeoAdmin.InSwitzerland(e, n))
            {
                try
                {
                    var swiss = await Task.Run(() => GeoAdmin.Height(e, n));
                    if (swiss != null) { terrain = swiss; source = "swisstopo"; }
                }
                catch { /* keep Mapterhorn's */ }
            }
            if (_st.ModelHeights)
                _heightHint.Text = "The model's z values are heights above sea level: the point's z." +
                                   (terrain != null ? $" Terrain there: {F(terrain.Value, "0.#")} m ({source})." : "");
            else if (terrain != null)
            {
                string old = _height.Text;
                _height.Text = F(terrain.Value, "0.##");
                _heightHint.Text = $"Terrain there ({source}): the point is taken to be on the ground." +
                                   (!string.IsNullOrWhiteSpace(old) && Number(old) is double was && Math.Abs(was - terrain.Value) > 5 ? $" It was {old} m: type that to keep it." : "");
            }
            else _heightHint.Text = "No terrain height there: type the height.";
            Theme.Refit(_heightHint);
        }

        static string F(double v, string fmt = "0.###") => v.ToString(fmt, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// After Location wrote the position, as in geoBIM.app for Revit (its UI/LocationDoneWindow.cs): the point and the
    /// model origin in map coordinates, Rhino's Location, and a way to see it on the map.
    /// </summary>
    public class LocationDoneDialog : Dialog<bool>
    {
        public LocationDoneDialog(string pointTitle, LocationDialog.Plan plan, Action<Window> showOnMap)
        {
            var o = plan.Origin;
            var done = new Theme.Callout(Theme.Kind.Success,
                "Stored in the document: the map origin for IFC, Rhino's Location for GLB and Cesium ion. Save the document to keep it.");
            var location = plan.Lat != null
                ? Theme.Stack(
                    Rows(("Latitude", F(plan.Lat.Value, "0.000000") + "°"), ("Longitude", F(plan.Lon.Value, "0.000000") + "°"),
                         ("Height", M(o.H) + " above sea level")),
                    Theme.Pad(Theme.Hint($"True north differs from map north by {F(plan.Convergence ?? 0, "0.###")}° here; Rhino's Location includes it, " +
                                         "so sun and compass are right."), 0, 8, 0, 0))
                : (Control)Theme.Hint($"Unchanged: the plugin converts LV95 and UTM to latitude and longitude, not EPSG:{plan.Epsg}. " +
                                      "For GLB and Cesium ion set it with EarthAnchorPoint.");

            var body = Theme.Stack(
                Theme.Spaced(done),
                Theme.Card(pointTitle, Rows(("East", M(plan.E)), ("North", M(plan.N)), ("Height", M(plan.H) + " above sea level"))),
                Theme.Card("Model origin (map origin)", Rows(("East", M(o.E)), ("North", M(o.N)), ("Height", M(o.H) + " above sea level"),
                    ("Map north", F(o.RotationDeg, "0.###") + "° clockwise from +Y"))),
                Theme.Card("Rhino's Location", location));

            Theme.FlatButton map = null;
            if (showOnMap != null)
            {
                map = Theme.Link("Show on map", Theme.GlyphMap);
                map.Click += (s, e) =>
                {
                    try { showOnMap(this); }
                    catch (Exception ex) { done.Set(Theme.Kind.Warning, "The map did not open: " + ex.Message); }
                };
            }
            var close = Theme.Primary("Done");
            close.Click += (s, e) => Close(true);
            Theme.Layout(this, "origin", "Location set", $"{GeoProj.Name(plan.Epsg)} (EPSG:{plan.Epsg})", body, map, close);
        }

        static string F(double v, string fmt) => v.ToString(fmt, CultureInfo.InvariantCulture);
        static string M(double v) => F(v, "0.000") + " m";

        /// <summary>Label and value per row</summary>
        static Control Rows(params (string Label, string Value)[] rows)
        {
            var t = new TableLayout { Spacing = new Eto.Drawing.Size(12, 6) };
            foreach (var (label, value) in rows)
            {
                var l = Theme.Text(label, 13, false, Theme.C(Theme.P.Muted), false);
                l.Width = 84;
                t.Rows.Add(new TableRow(new TableCell(l), new TableCell(Theme.Text(value), true)));
            }
            return t;
        }
    }
}
