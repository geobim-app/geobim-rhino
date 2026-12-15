// geoBIM.app for Rhino
// © 2026 Christof Lorenz
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Eto.Forms;
using GeoBim.Core;

namespace GeoBimRhino.UI
{
    /// <summary>
    /// Upload to Cesium ion, the question before it, as in geoBIM.app for Revit (its UI/IonOptionsWindow.cs): the
    /// account (sign in here when needed), the asset's name, and the geoid undulation N that turns the height above
    /// sea level into the ellipsoidal height ion wants (from the geoid model unless typed). Never touches the document.
    /// </summary>
    public class IonDialog : Dialog<bool>
    {
        public class State
        {
            public string Name;
            /// <summary>What goes along, e.g. "the 12 selected objects"</summary>
            public string Scope;
            /// <summary>Where the position comes from, e.g. "the map origin (Swiss LV95)"</summary>
            public string Source;
            public double Lat, Lon, Elevation;   // the base point (model centre), height above sea level
            public double? ModelN;               // the geoid model's N there, null = grids missing
            public string ModelName;             // "GCG2016", "EGM2008", …
            public bool Coarse;                  // EGM2008 on the 1° grid
            public double? DocumentN;            // N set for this document before
            /// <summary>The sign-in; null while the plugin has no OAuth client (the access token from Settings then)</summary>
            public IonAccess Ion;
            /// <summary>An access token is stored (without sign-in, or from an earlier version until one signs in)</summary>
            public bool HasToken;
        }

        readonly State _st;
        readonly Theme.Input _name = new Theme.Input();
        readonly Theme.Input _geoid = new Theme.Input();
        readonly Label _height = Theme.Text("", 22, true);
        readonly Label _heightHow = Theme.Hint();
        readonly Theme.Callout _problem = new Theme.Callout(Theme.Kind.Warning);
        readonly Theme.Status _account = new Theme.Status();
        readonly Theme.FlatButton _signIn = Theme.Link("Sign in…", Theme.GlyphPerson);
        readonly Theme.FlatButton _ok = Theme.Primary("Upload");
        CancellationTokenSource _signing;
        bool _hasAccess;

        public string AssetName { get; private set; }
        /// <summary>N to use, metres</summary>
        public double GeoidN { get; private set; }
        /// <summary>N typed for this document (kept in it), null = from the geoid model</summary>
        public double? ManualN { get; private set; }

        public IonDialog(State state)
        {
            _st = state;
            var accountRow = Theme.Row(12, true, _account);
            accountRow.Items.Add(new StackLayoutItem(_signIn));

            string auto = state.ModelN is double n
                ? $"Empty: {F(n, "0.00")} m from {state.ModelName} at the model." +
                  (state.Coarse ? " Outside Europe only a 1° grid, up to about 2 m off: type N if you know it." : "")
                : "The geoid grids are missing from the plugin: type N for the site.";
            var geoidBox = new Panel { Content = _geoid, Width = 140 };
            var advanced = new Theme.Disclosure("Geoid undulation N",
                Theme.Field(null, Theme.Row(0, geoidBox), Theme.Hint(auto + " A value typed here stays with the document."), 0),
                open: state.DocumentN != null || state.ModelN == null);

            var where = Theme.Hint($"Around {state.Source} at {F(state.Lat, "0.000000")}, {F(state.Lon, "0.000000")}");
            var body = Theme.Stack(
                Theme.Card(null,
                    Theme.Field("Cesium ion account", accountRow),
                    Theme.Field("Asset name", _name, Theme.Hint("Each upload creates a new asset in your account."), 0)),
                Theme.Card("Height for Cesium ion", where, _height, _heightHow, Theme.Pad(advanced, 0, 10, 0, 0)),
                Theme.Spaced(_problem));

            var cancel = Theme.Secondary("Cancel");
            cancel.Click += (o, e) => Close(false);
            Theme.Layout(this, "ion", "Upload to Cesium ion",
                $"{Capital(state.Scope)}, east/north/up around the model's centre.", body, null, cancel, _ok);

            _ok.Click += (o, e) => Accept();
            _signIn.Click += async (o, e) => await SignIn();
            Closed += (o, e) => _signing?.Cancel();
            bool signedIn = state.Ion != null && state.Ion.HasAccess;
            _hasAccess = signedIn || state.HasToken;
            ShowAccount(signedIn ? state.Ion.Describe()
                        : state.HasToken ? (state.Ion != null ? "access token of an earlier version: Sign in… replaces it" : "access token stored (Settings)")
                        : state.Ion != null ? state.Ion.Describe() : "no access token yet: enter one in Settings");
            _name.Text = state.Name;
            if (state.DocumentN is double dn) _geoid.Text = F(dn, "0.###");
            _geoid.Field.TextChanged += (o, e) => Preview();
            Preview();
            Shown += (o, e) => { _name.Field.Focus(); (_name.Field as TextBox)?.SelectAll(); };
        }

        static string Capital(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        void ShowAccount(string text)
        {
            _account.Set(_hasAccess ? Theme.Kind.Success : Theme.Kind.Warning, text);
            _signIn.Visible = _st.Ion != null && _st.Ion.CanSignIn && !_st.Ion.HasAccess;
        }

        /// <summary>N from the field (typed) or the geoid model; null when neither works</summary>
        double? N(out bool manual)
        {
            string t = _geoid.Text.Trim().Replace(',', '.');
            manual = t.Length > 0;
            if (!manual) return _st.ModelN;
            return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > -120 && v < 120 && v != 0 ? v : (double?)null;
        }

        void Preview()
        {
            var n = N(out bool manual);
            if (n == null)
            {
                _height.Text = "—";
                _heightHow.Text = $"{F(_st.Elevation, "0.##")} m above sea level + N";
                _problem.Set(Theme.Kind.Warning, manual ? "N must be a number between −120 and 120 m, not 0." : "Type the geoid undulation N for the site.");
                _ok.Enabled = false;
                return;
            }
            _height.Text = F(_st.Elevation + n.Value, "0.###") + " m ellipsoidal";
            _heightHow.Text = $"{F(_st.Elevation, "0.##")} m above sea level + N {F(n.Value, "0.###")} m ({(manual ? "typed" : _st.ModelName)})";
            _problem.Set(Theme.Kind.Warning, _hasAccess ? null
                : _st.Ion != null && _st.Ion.CanSignIn ? "Sign in to Cesium ion first: uploads go to your own account."
                : "Enter a Cesium ion access token in Settings first: uploads go to your own account.");
            _ok.Enabled = _hasAccess;
        }

        /// <summary>Sign in to Cesium ion in the browser; a second click cancels the waiting</summary>
        async Task SignIn()
        {
            if (_signing != null) { _signing.Cancel(); return; }
            _signing = new CancellationTokenSource(TimeSpan.FromMinutes(10));
            _signIn.Label = "Cancel sign-in";
            _account.Set(Theme.Kind.Info, "Waiting for the browser: sign in to Cesium ion there and allow " + _st.Ion.ClientName + " access…");
            try
            {
                await _st.Ion.SignIn(_signing.Token);
                _hasAccess = true;
                ShowAccount(_st.Ion.Describe());
            }
            catch (OperationCanceledException) { ShowAccount("not signed in"); }
            catch (Exception ex) { ShowAccount("The sign-in failed: " + ex.Message); }
            finally
            {
                _signing = null;
                _signIn.Label = "Sign in…";
                Preview();
            }
        }

        void Accept()
        {
            string name = _name.Text.Trim();
            var n = N(out bool manual);
            if (name.Length == 0) { _name.Field.Focus(); return; }
            if (n == null) { _geoid.Field.Focus(); return; }
            AssetName = name;
            GeoidN = n.Value;
            ManualN = manual ? n : null;
            Close(true);
        }

        static string F(double v, string fmt) => v.ToString(fmt, CultureInfo.InvariantCulture);
    }
}
