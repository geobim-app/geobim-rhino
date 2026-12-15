// geoBIM.app for Rhino
// © 2026 Christof Lorenz
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Eto.Forms;
using GeoBim.Core;

namespace GeoBimRhino.UI
{
    /// <summary>The per-user settings the dialogs read and write (GeoBimPlugin in Rhino, a fake in tests/ui_preview)</summary>
    public interface ISettings
    {
        string Server { get; set; }
        string TokenFor(string server);
        void SetToken(string server, string token);
        string Epsg { get; set; }
        int DefaultUtmEpsg { get; set; }
        /// <summary>Cesium ion sign-in</summary>
        IonAccess Ion { get; }
        /// <summary>The Cesium ion access token of earlier versions, used while there is no sign-in</summary>
        string IonToken { get; set; }
        string Version { get; }
    }

    /// <summary>
    /// Settings, as in geoBIM.app for Revit: server (Live, Beta or another), the plugin token for that server, the
    /// Cesium ion sign-in, EPSG. The token field stays empty: what is typed replaces the stored token, an empty field
    /// keeps it. The tests and the sign-in only talk to the network, so they run async inside the dialog.
    /// </summary>
    public class SettingsDialog : Dialog<bool>
    {
        public const string Live = GeoBimHost.DefaultServer, Beta = "https://beta.geobim.app";

        readonly ISettings _s;
        readonly Theme.Segments _servers = new Theme.Segments("Live", "Beta", "Other server");
        readonly Theme.Input _custom = new Theme.Input();
        readonly Control _customRow;
        readonly Theme.Input _token = new Theme.Input(password: true);
        readonly Label _tokenInfo = Theme.Hint();
        readonly Theme.Status _tokenTest = new Theme.Status();
        readonly Theme.Status _ionAccount = new Theme.Status();
        readonly Theme.Status _ionTest = new Theme.Status();
        readonly Theme.FlatButton _signIn = Theme.Secondary("Sign in…");
        readonly Theme.FlatButton _signOut = Theme.Link("Sign out");
        readonly Theme.Input _ionToken = new Theme.Input(password: true);
        readonly Label _ionTokenInfo = Theme.Hint();
        readonly Theme.Input _epsg = new Theme.Input();
        readonly Theme.Input _utm = new Theme.Input();
        readonly Theme.Callout _error = new Theme.Callout(Theme.Kind.Error);
        CancellationTokenSource _signing;

        /// <summary>The EPSG setting changed (the command then forgets the document's own choice)</summary>
        public bool EpsgChanged { get; private set; }

        public SettingsDialog(ISettings settings)
        {
            _s = settings;

            var testGeo = Theme.Link("Test connection", Theme.GlyphGlobe);
            testGeo.Click += async (o, e) => await TestGeoBim();
            var testIon = Theme.Link("Test connection", Theme.GlyphGlobe);
            testIon.Click += async (o, e) => await TestIon();
            _signIn.Click += async (o, e) => await SignIn();
            _signOut.Click += (o, e) => { _s.Ion.SignOut(); ShowAccount(); };

            _customRow = Theme.Pad(_custom, 0, 0, 0, 12);
            Control ionBody;
            if (_s.Ion.CanSignIn)
                ionBody = Theme.Stack(_ionAccount, Theme.Pad(Theme.Row(12, _signIn, _signOut), 0, 10, 0, 0),
                                      Theme.Pad(Theme.Row(12, true, testIon, _ionTest), 0, 10, 0, 0));
            else
                // no OAuth client for Rhino yet: the access token as before
                ionBody = Theme.Stack(Theme.Field("Access token", _ionToken, _ionTokenInfo, 4),
                                      Theme.Pad(Theme.Row(12, true, testIon, _ionTest), 0, 2, 0, 0));

            var body = Theme.Stack(
                Theme.Card("geoBIM.app",
                    Theme.Field("Server", _servers, null, 8),
                    _customRow,
                    Theme.Field("Plugin token", _token, _tokenInfo, 4),
                    Theme.Pad(Theme.Row(12, true, testGeo, _tokenTest), 0, 2, 0, 0)),
                Theme.Card("Cesium ion", ionBody),
                Theme.Card("Coordinates",
                    Theme.Columns(
                        Theme.Field("EPSG", _epsg, Theme.Hint("auto, or a code for models in map coordinates (2056, 25832, …)"), 0),
                        Theme.Field("UTM without zone prefix", _utm, Theme.Hint("EPSG for such coordinates: 25832; 25833 for eastern Germany and Austria"), 0))),
                Theme.Spaced(_error));

            var save = Theme.Primary("Save");
            save.Click += (o, e) => { if (Apply()) Close(true); };
            var cancel = Theme.Secondary("Cancel");
            cancel.Click += (o, e) => Close(false);
            Theme.Layout(this, "settings", "Settings", "geoBIM.app for Rhino " + _s.Version, body, null, cancel, save);

            _servers.Index = _s.Server == Live ? 0 : _s.Server == Beta ? 1 : 2;
            _custom.Text = _servers.Index == 2 ? _s.Server : "https://";
            _servers.SetToolTip(0, Live);
            _servers.SetToolTip(1, Beta);
            _servers.Changed += (o, e) => UpdateServer();
            _epsg.Text = _s.Epsg;
            _utm.Text = _s.DefaultUtmEpsg.ToString(CultureInfo.InvariantCulture);
            _ionTokenInfo.Text = (string.IsNullOrEmpty(_s.IonToken) ? "No token stored yet. " : "stored: " + Masked(_s.IonToken) + ". An empty field keeps it. ") +
                                 "Create one at ion.cesium.com → Access Tokens with the scopes assets:list, assets:read and assets:write.";
            Closed += (o, e) => _signing?.Cancel();
            ShowAccount();
            UpdateServer();
        }

        public static string Masked(string token) =>
            string.IsNullOrEmpty(token) ? "(none)" : token.Length > 8 ? token.Substring(0, 8) + "…" : "…";

        string SelectedServer =>
            _servers.Index == 0 ? Live : _servers.Index == 1 ? Beta : _custom.Text.Trim().TrimEnd('/');

        void UpdateServer()
        {
            _customRow.Visible = _servers.Index == 2;
            Theme.Refit(this);
            string stored = _s.TokenFor(SelectedServer);
            _tokenInfo.Text = (string.IsNullOrEmpty(stored) ? "No token stored for this server yet. " : "stored for this server: " + Masked(stored) + ". An empty field keeps it. ") +
                              "Create one in geoBIM.app under Account → Rhino plugin; it works only on the site that created it.";
            _tokenTest.Set(Theme.Kind.Info, "");
        }

        /// <summary>The token typed, or the stored one</summary>
        string GeoBimToken => _token.Text.Trim().Length > 0 ? _token.Text.Trim() : _s.TokenFor(SelectedServer);

        static string Error(Exception ex) => (ex as AggregateException)?.InnerException?.Message ?? ex.Message;

        async Task TestGeoBim()
        {
            var server = SelectedServer;
            var token = GeoBimToken;
            if (string.IsNullOrEmpty(token)) { _tokenTest.Set(Theme.Kind.Warning, "No token yet for this server."); return; }
            _tokenTest.Set(Theme.Kind.Info, "Testing…");
            try
            {
                var who = await Task.Run(() => new GeoBimClient(server, token).WhoAmI());
                var label = who.TryGetProperty("label", out var l) && l.ValueKind == JsonValueKind.String ? l.GetString() : "";
                _tokenTest.Set(Theme.Kind.Success, $"Connected (token “{label}”): uploads are ready.");
            }
            catch (Exception ex)
            {
                _tokenTest.Set(Theme.Kind.Error, "Connection failed: " + Error(ex));
            }
        }

        void ShowAccount()
        {
            var ion = _s.Ion;
            var t = ion.Current;
            bool signed = ion.HasAccess;
            string legacy = !signed && !string.IsNullOrEmpty(_s.IonToken)
                ? ". Uploads use the access token of an earlier version until you sign in" : "";
            _ionAccount.Set(signed ? Theme.Kind.Success : t != null || legacy.Length > 0 ? Theme.Kind.Info : Theme.Kind.Warning, Capital(ion.Describe()) + legacy);
            _signOut.Visible = t != null;
            _signIn.Label = signed ? "Sign in again…" : "Sign in…";
        }

        static string Capital(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        /// <summary>Sign in to Cesium ion in the browser; a second click cancels the waiting</summary>
        async Task SignIn()
        {
            if (_signing != null) { _signing.Cancel(); return; }
            _signing = new CancellationTokenSource(TimeSpan.FromMinutes(10));
            _signIn.Label = "Cancel sign-in";
            _ionAccount.Set(Theme.Kind.Info, "Waiting for the browser: sign in to Cesium ion there and allow " + _s.Ion.ClientName + " access…");
            try
            {
                await _s.Ion.SignIn(_signing.Token);
                ShowAccount();
                _ionTest.Set(Theme.Kind.Info, "");
            }
            catch (OperationCanceledException) { ShowAccount(); }
            catch (Exception ex) { ShowAccount(); _ionTest.Set(Theme.Kind.Error, "The sign-in failed: " + Error(ex)); }
            finally { _signing = null; ShowAccount(); }
        }

        async Task TestIon()
        {
            _ionTest.Set(Theme.Kind.Info, "Testing…");
            try
            {
                string token = _s.Ion.CanSignIn
                    ? await _s.Ion.Token(CancellationToken.None) ?? (_s.IonToken.Length > 0 ? _s.IonToken : null)
                    : (_ionToken.Text.Trim().Length > 0 ? _ionToken.Text.Trim() : _s.IonToken);
                if (string.IsNullOrEmpty(token))
                {
                    _ionTest.Set(Theme.Kind.Warning, _s.Ion.CanSignIn ? "Not signed in: Sign in… first." : "No access token yet.");
                    return;
                }
                var client = new IonClient(token);
                await Task.Run(() => client.CountAssets());
                bool? write = await Task.Run(() => client.CanWrite());
                if (write == true) _ionTest.Set(Theme.Kind.Success, "Connected: assets can be created.");
                else if (write == false) _ionTest.Set(Theme.Kind.Error, _s.Ion.CanSignIn
                    ? "It can read but not create assets: sign in again and allow access."
                    : "It can read but not create assets: the token lacks the assets:write scope.");
                else _ionTest.Set(Theme.Kind.Warning, "Connected; whether it may create assets is unclear (it needs assets:write).");
            }
            catch (Exception ex)
            {
                _ionTest.Set(Theme.Kind.Error, "Connection failed: " + Error(ex));
            }
        }

        public static bool LooksLikeIonToken(string t) => t.StartsWith("eyJ") && t.Length >= 40 && t.Count(ch => ch == '.') == 2;

        bool Apply()
        {
            _error.Message = null;
            var server = SelectedServer;
            if (!Uri.TryCreate(server, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Host != "localhost"))
            {
                _error.Message = "The server needs an https:// address.";
                return false;
            }
            var epsg = _epsg.Text.Trim().Replace("EPSG:", "");
            if (!epsg.Equals("auto", StringComparison.OrdinalIgnoreCase) && !(int.TryParse(epsg, NumberStyles.None, CultureInfo.InvariantCulture, out int code) && code > 0))
            {
                _error.Message = "EPSG: auto or a number.";
                _epsg.Field.Focus();
                return false;
            }
            if (!int.TryParse(_utm.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int utm) || utm <= 0)
            {
                _error.Message = "UTM without zone prefix: an EPSG number, e.g. 25832.";
                _utm.Field.Focus();
                return false;
            }

            var typed = _token.Text.Trim();
            if (LooksLikeIonToken(typed))
            {
                _error.Message = _s.Ion.CanSignIn
                    ? "That is a Cesium ion token, not a geoBIM.app plugin token. Cesium ion needs none: use Sign in… instead."
                    : "That is a Cesium ion token, not a geoBIM.app plugin token: it goes into Cesium ion → Access token.";
                _token.Field.Focus();
                return false;
            }
            if (typed.Length > 0 && (!typed.StartsWith("gbp_") || typed.Length != 47))
            {
                _error.Message = "That is not a plugin token (gbp_…, 47 characters).";
                _token.Field.Focus();
                return false;
            }
            var ionTyped = _ionToken.Text.Trim();
            if (ionTyped.Length > 0 && !LooksLikeIonToken(ionTyped))
            {
                _error.Message = ionTyped.StartsWith("gbp_")
                    ? "That is a geoBIM.app plugin token: it goes into geoBIM.app → Plugin token."
                    : "That does not look like a Cesium ion access token (a long eyJ… string with two dots).";
                _ionToken.Field.Focus();
                return false;
            }

            _s.Server = server;
            if (typed.Length > 0) _s.SetToken(server, typed);
            if (ionTyped.Length > 0) _s.IonToken = ionTyped;
            var newEpsg = epsg.Equals("auto", StringComparison.OrdinalIgnoreCase) ? "auto" : epsg;
            EpsgChanged = newEpsg != _s.Epsg;
            _s.Epsg = newEpsg;
            _s.DefaultUtmEpsg = utm;
            return true;
        }
    }
}
