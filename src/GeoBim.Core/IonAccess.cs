// geoBIM.app — shared core (Rhino and Revit plugins)
// © 2026 Christof Lorenz
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace GeoBim.Core
{
    /// <summary>
    /// Cesium ion access for the uploads: the OAuth sign-in (<see cref="IonOAuth"/>) with the plugin's own client
    /// (registered in ion's Developer Settings), refreshed when it runs out. Where the sign-in is kept is the
    /// plugin's business (<see cref="Load"/>, <see cref="Store"/>); network only, no host API, so call it from a
    /// dialog or a task. Never log a token.
    /// </summary>
    public sealed class IonAccess
    {
        public const string DefaultRedirectPath = "/geobim/oauth2/callback";

        /// <summary>The ion OAuth client id; empty while the plugin has none (no sign-in then)</summary>
        public string ClientId { get; }
        public string RedirectPath { get; }
        /// <summary>The client's name as ion shows it when asking (for the messages)</summary>
        public string ClientName { get; }

        readonly Func<IonOAuth.Tokens> _load;
        readonly Action<IonOAuth.Tokens> _store;
        readonly Action<string> _openUrl;

        public IonAccess(string clientId, string clientName, Func<IonOAuth.Tokens> load, Action<IonOAuth.Tokens> store,
                         Action<string> openUrl, string redirectPath = DefaultRedirectPath)
        {
            ClientId = clientId ?? "";
            ClientName = clientName;
            RedirectPath = redirectPath;
            _load = load;
            _store = store;
            _openUrl = openUrl;
        }

        public bool CanSignIn => ClientId.Length > 0;

        /// <summary>Opens ion's sign-in page in the browser and waits until the user allowed it there (or <paramref name="ct"/>)</summary>
        public async Task<IonOAuth.Tokens> SignIn(CancellationToken ct)
        {
            if (!CanSignIn) throw new InvalidOperationException("This plugin has no Cesium ion sign-in yet.");
            var code = await IonOAuth.Authorize(ClientId, RedirectPath, IonOAuth.UploadScopes, _openUrl, ct);
            var t = await IonOAuth.Exchange(ClientId, code, ct);
            _store(t);
            return t;
        }

        public void SignOut() => _store(null);

        public IonOAuth.Tokens Current => _load();

        /// <summary>Something to upload with: a sign-in, current or refreshable</summary>
        public static bool Usable(IonOAuth.Tokens t, DateTime nowUtc) => t != null && (t.AccessUsable(nowUtc) || t.CanRefresh(nowUtc));

        public bool HasAccess => Usable(_load(), DateTime.UtcNow);

        /// <summary>The access token for an upload: the sign-in's, refreshed when needed; null = not signed in</summary>
        public async Task<string> Token(CancellationToken ct)
        {
            var t = _load();
            var now = DateTime.UtcNow;
            if (t != null && t.AccessUsable(now)) return t.Access;
            if (t != null && t.CanRefresh(now) && CanSignIn)
            {
                var fresh = await IonOAuth.Refresh(ClientId, t, ct);
                _store(fresh);
                return fresh.Access;
            }
            return null;
        }

        /// <summary>One line for the dialogs: signed in until …, run out, not signed in</summary>
        public static string Describe(IonOAuth.Tokens t, DateTime nowUtc)
        {
            if (Usable(t, nowUtc))
            {
                var until = t.CanRefresh(nowUtc) ? t.RefreshExpiresUtc : t.AccessExpiresUtc;
                return "signed in, until " + until.ToLocalTime().ToString("d", CultureInfo.CurrentCulture) + " without asking again";
            }
            if (t != null) return "the sign-in has run out: sign in again";
            return "not signed in";
        }

        public string Describe() => Describe(_load(), DateTime.UtcNow);
    }
}
