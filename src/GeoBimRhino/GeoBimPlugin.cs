// geoBIM.app for Rhino
// © 2026 Christof Lorenz
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.Runtime.InteropServices;
using Rhino.PlugIns;
using GeoBim.Core;

[assembly: Guid("29a087ec-708c-4259-90fe-414d6c4e3880")]
[assembly: PlugInDescription(DescriptionType.Address, "https://viewer.geobim.app")]
[assembly: PlugInDescription(DescriptionType.Organization, "geoBIM.app")]
[assembly: PlugInDescription(DescriptionType.WebSite, "https://geobim.app")]
[assembly: PlugInDescription(DescriptionType.Email, "info@geobim.app")]

namespace GeoBimRhino
{
    /// <summary>
    /// Plugin settings live in Rhino's persistent plugin settings (per user):
    /// server URL, plugin token (created in the geoBIM.app Account panel),
    /// EPSG code for models drawn in map coordinates ("auto" = detect).
    /// </summary>
    [Guid("2629d057-640c-483e-996d-942ddc6eb616")]
    public class GeoBimPlugin : PlugIn, UI.ISettings
    {
        public const string DefaultServer = GeoBimHost.DefaultServer;

        public static GeoBimPlugin Instance { get; private set; }

        public GeoBimPlugin()
        {
            Instance = this;
            GeoBimHost.Configure("Rhino", "GeoBIMSettings");   // User-Agents "geobim-rhino/…", "geoBIM.app-Rhino/…" (before any request)
        }

        public override PlugInLoadTime LoadTime => PlugInLoadTime.AtStartup;

        public const string ToolbarGroupName = "geoBIM.app";

        /// <summary>GeoBimRhino.rui next to the .rhp</summary>
        public static string ToolbarPath => System.IO.Path.ChangeExtension(typeof(GeoBimPlugin).Assembly.Location, ".rui");

        protected override LoadReturnCode OnLoad(ref string errorMessage)
        {
            // Rhino opens a .rui named like the plugin only on the very first load. The plugin opens it here once more
            // per place: the first time, and after the Package Manager installed another version into another folder
            // (packages\8.0\geobim\<version>\), where Rhino does not reopen it. A toolbar closed in the same place stays
            // closed.
            if (!Settings.GetBool("toolbarShown", false) || !SamePath(Settings.GetString("toolbarPath", ""), ToolbarPath))
                Rhino.RhinoApp.Idle += OpenToolbarOnce;
            return LoadReturnCode.Success;
        }

        static bool SamePath(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        void OpenToolbarOnce(object sender, EventArgs e)
        {
            Rhino.RhinoApp.Idle -= OpenToolbarOnce;
            if (ShowToolbar())
            {
                Settings.SetBool("toolbarShown", true);
                Settings.SetString("toolbarPath", ToolbarPath);
            }
        }

        /// <summary>Opens GeoBimRhino.rui if needed and shows the geoBIM.app toolbar; false if the file is missing</summary>
        public static bool ShowToolbar()
        {
            try
            {
                var path = ToolbarPath;
                if (!System.IO.File.Exists(path)) return false;
                var files = Rhino.RhinoApp.ToolbarFiles;
                // the toolbar of an earlier version, from a folder the Package Manager has removed: same toolbar ids,
                // so it would stand in the way of this one
                var stale = new System.Collections.Generic.List<Rhino.UI.ToolbarFile>();
                foreach (var f in files)
                    if (f != null && string.Equals(System.IO.Path.GetFileName(f.Path), System.IO.Path.GetFileName(path), StringComparison.OrdinalIgnoreCase) &&
                        !SamePath(f.Path, path))
                        stale.Add(f);
                foreach (var f in stale) f.Close(false);
                var file = files.FindByPath(path) ?? files.Open(path);
                if (file == null) return false;
                // Rhino 7 keeps the toolbar group; Rhino 8 turns it into a container (GroupCount 0,
                // GetGroup gives null) and RhinoCommon has no call to show a container
                var group = file.GetGroup(ToolbarGroupName);
                if (group != null)
                {
                    group.Visible = true;
                    return true;
                }
                if (file.ToolbarCount > 0 && ShowToolbarRhino8(file.Id, file.GetToolbar(0).Id)) return true;
                // last resort: Rhino 8's command (did not show a hidden container in 8.37)
                Rhino.RhinoApp.RunScript("_-ShowToolbar \"" + ToolbarGroupName + "\"", false);
                return true;
            }
            catch (Exception ex)
            {
                Rhino.RhinoApp.WriteLine("geoBIM.app: toolbar could not be opened — " + ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Shows a toolbar in Rhino 8: the internal
        /// Rhino.UI ToolBarFileController.ShowToolBar(doc, fileId, toolbarId) shows the container
        /// holding the toolbar, or a new floating one. Reflection, because it is not public;
        /// false if this Rhino does not have it.
        /// </summary>
        static bool ShowToolbarRhino8(Guid fileId, Guid toolbarId)
        {
            try
            {
                Type type = null;
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                    if (asm.GetName().Name == "Rhino.UI")
                    {
                        type = asm.GetType("Rhino.UI.Internal.TabPanels.ToolBarFileController", false);
                        if (type != null) break;
                    }
                var method = type?.GetMethod("ShowToolBar",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static,
                    null, new[] { typeof(Rhino.RhinoDoc), typeof(Guid), typeof(Guid) }, null);
                if (method == null) return false;
                return method.Invoke(null, new object[] { Rhino.RhinoDoc.ActiveDoc, fileId, toolbarId }) != null;
            }
            catch
            {
                return false;
            }
        }

        public string Server
        {
            get => Settings.GetString("server", DefaultServer).TrimEnd('/');
            set => Settings.SetString("server", (value ?? DefaultServer).Trim().TrimEnd('/'));
        }

        /// <summary>
        /// Plugin token for the current server. A token works only on the site that created it, so
        /// each server keeps its own ("token|https://viewer.geobim.app"); switching between Live and
        /// Beta needs no new input.
        /// </summary>
        public string Token
        {
            get => TokenFor(Server);
            set => Settings.SetString(TokenKey(Server), (value ?? "").Trim());
        }

        static string TokenKey(string server) => "token|" + (server ?? "").Trim().TrimEnd('/').ToLowerInvariant();

        public string TokenFor(string server)
        {
            string own = Settings.GetString(TokenKey(server), "");
            if (own.Length > 0) return own;
            // until 0.3.0 there was one token for all servers: it belongs to the server set then
            string legacy = Settings.GetString("token", "");
            if (legacy.Length == 0) return "";
            Settings.SetString(TokenKey(Server), legacy);
            Settings.DeleteItem("token");
            return TokenKey(server) == TokenKey(Server) ? legacy : "";
        }

        public void SetToken(string server, string token) => Settings.SetString(TokenKey(server), (token ?? "").Trim());

        /// <summary>Cesium ion access token of earlier versions (scopes assets:list, assets:read, assets:write); used while there is no sign-in</summary>
        public string IonToken
        {
            get => Settings.GetString("ionToken", "");
            set => Settings.SetString("ionToken", (value ?? "").Trim());
        }

        /// <summary>
        /// Client id of the OAuth client "geoBIM.app (Rhino)" in Cesium ion's Developer Settings (redirect
        /// http://127.0.0.1/geobim/oauth2/callback, any port). Empty: Settings shows the access token field instead.
        /// </summary>
        public const string IonClientId = "2562";

        IonAccess _ion;

        /// <summary>Cesium ion sign-in, kept in the plugin settings (ionAccess, ionRefresh, … ; never logged)</summary>
        public IonAccess Ion => _ion ?? (_ion = new IonAccess(IonClientId, "geoBIM.app (Rhino)", LoadIon, StoreIon, OpenUrl));

        static void OpenUrl(string url)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); }
            catch { Rhino.RhinoApp.WriteLine("Cesium ion: open this address in the browser to sign in: " + url); }
        }

        IonOAuth.Tokens LoadIon()
        {
            string access = Settings.GetString("ionAccess", ""), refresh = Settings.GetString("ionRefresh", "");
            if (access.Length == 0 && refresh.Length == 0) return null;
            return new IonOAuth.Tokens
            {
                Access = access, Refresh = refresh,
                AccessExpiresUtc = Utc(Settings.GetString("ionAccessExpires", "")),
                RefreshExpiresUtc = Utc(Settings.GetString("ionRefreshExpires", "")),
                RedirectUri = Settings.GetString("ionRedirect", ""),
            };
        }

        static DateTime Utc(string s) =>
            DateTime.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var d)
                ? d.ToUniversalTime() : DateTime.MinValue;

        void StoreIon(IonOAuth.Tokens t)
        {
            // the sign-in may come back on a worker thread; Rhino's settings are not thread-safe
            void Write()
            {
                if (t == null)
                {
                    foreach (var k in new[] { "ionAccess", "ionRefresh", "ionAccessExpires", "ionRefreshExpires", "ionRedirect" }) Settings.DeleteItem(k);
                    return;
                }
                Settings.SetString("ionAccess", t.Access ?? "");
                Settings.SetString("ionRefresh", t.Refresh ?? "");
                Settings.SetString("ionAccessExpires", t.AccessExpiresUtc.ToString("o", System.Globalization.CultureInfo.InvariantCulture));
                Settings.SetString("ionRefreshExpires", t.RefreshExpiresUtc.ToString("o", System.Globalization.CultureInfo.InvariantCulture));
                Settings.SetString("ionRedirect", t.RedirectUri ?? "");
                // the sign-in replaces the access token of earlier versions (kept until then, uploads use it)
                if (!string.IsNullOrEmpty(t.Refresh)) Settings.DeleteItem("ionToken");
            }
            if (Rhino.RhinoApp.InvokeRequired) Rhino.RhinoApp.InvokeAndWait(Write);
            else Write();
        }

        /// <summary>The token for a Cesium ion upload: the sign-in's (refreshed when needed), else the access token of earlier versions; null = none</summary>
        public async System.Threading.Tasks.Task<string> IonUploadToken(System.Threading.CancellationToken ct)
        {
            if (Ion.CanSignIn)
            {
                var t = await Ion.Token(ct);
                if (!string.IsNullOrEmpty(t)) return t;
            }
            var legacy = IonToken;
            return legacy.Length > 0 ? legacy : null;
        }

        string UI.ISettings.Version => PluginVersion;

        /// <summary>"auto" or an EPSG code such as "25832"</summary>
        public string Epsg
        {
            get => Settings.GetString("epsg", "auto");
            set => Settings.SetString("epsg", string.IsNullOrWhiteSpace(value) ? "auto" : value.Trim());
        }

        /// <summary>EPSG used when coordinates look like UTM without zone prefix</summary>
        public int DefaultUtmEpsg
        {
            get => Settings.GetInteger("defaultUtmEpsg", 25832);
            set => Settings.SetInteger("defaultUtmEpsg", value);
        }

        public static string MaskedToken(string token)
        {
            if (string.IsNullOrEmpty(token)) return "(none)";
            return token.Length > 8 ? token.Substring(0, 8) + "…" : "…";
        }

        public static string PluginVersion => typeof(GeoBimPlugin).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
    }
}
