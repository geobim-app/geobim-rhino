// geoBIM.app — shared core for the Rhino and Revit plugins
// © 2026 Christof Lorenz
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace GeoBim.Core
{
    /// <summary>
    /// Sign in to Cesium ion with OAuth2 (authorization code + PKCE, no client secret), as Cesium for Unreal does it
    /// through cesium-native: the ion sign-in page opens in the user's browser, ion sends the browser back to
    /// http://127.0.0.1:&lt;port&gt;&lt;path&gt;, where this class waits for that one request, and the code becomes an
    /// access token (about 30 days) and a refresh token (about 90 days). See https://cesium.com/learn/ion/ion-oauth2/.
    /// The client id belongs to the plugin (registered in ion's Developer Settings with the redirect URI). Never log
    /// a token or a code.
    /// </summary>
    public static class IonOAuth
    {
        public const string AuthorizeUrl = "https://ion.cesium.com/oauth";
        public const string TokenUrl = "https://api.cesium.com/oauth/token";

        /// <summary>What the uploads need: list, read, create assets</summary>
        public static readonly string[] UploadScopes = { "assets:list", "assets:read", "assets:write" };

        static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };

        public class Tokens
        {
            public string Access, Refresh;
            public DateTime AccessExpiresUtc, RefreshExpiresUtc;
            /// <summary>The redirect URI of the sign-in, which ion wants again when refreshing</summary>
            public string RedirectUri;

            /// <summary>The access token still works for a while (an upload can take an hour)</summary>
            public bool AccessUsable(DateTime nowUtc) => !string.IsNullOrEmpty(Access) && AccessExpiresUtc > nowUtc.AddHours(2);
            public bool CanRefresh(DateTime nowUtc) => !string.IsNullOrEmpty(Refresh) && RefreshExpiresUtc > nowUtc.AddMinutes(5);
        }

        public class Code
        {
            public string Value, Verifier, RedirectUri;
        }

        public class OAuthException : Exception
        {
            public OAuthException(string message) : base(message) { }
        }

        /// <summary>32 random bytes, base64url without padding (43 characters): state and code verifier</summary>
        public static string NewSecret()
        {
            var b = new byte[32];
            RandomNumberGenerator.Fill(b);
            return Base64Url(b);
        }

        public static string Challenge(string verifier)
        {
            using (var sha = SHA256.Create())
                return Base64Url(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
        }

        static string Base64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        public static string BuildAuthorizeUrl(string clientId, string redirectUri, IEnumerable<string> scopes, string state, string challenge,
            string authorizeUrl = AuthorizeUrl)
        {
            string Q(string k, string v) => k + "=" + Uri.EscapeDataString(v);
            return authorizeUrl + "?" + string.Join("&",
                Q("response_type", "code"), Q("client_id", clientId), Q("redirect_uri", redirectUri),
                Q("scope", string.Join(" ", scopes)), Q("state", state),
                Q("code_challenge", challenge), Q("code_challenge_method", "S256"));
        }

        /// <summary>
        /// Opens the sign-in page through <paramref name="openUrl"/> and waits for ion to send the browser back with a
        /// code (or an error, or <paramref name="ct"/>). <paramref name="port"/> 0 = a free one, as cesium-native does.
        /// </summary>
        public static async Task<Code> Authorize(string clientId, string redirectPath, IEnumerable<string> scopes, Action<string> openUrl,
            CancellationToken ct, int port = 0, string authorizeUrl = AuthorizeUrl)
        {
            if (!redirectPath.StartsWith("/", StringComparison.Ordinal)) redirectPath = "/" + redirectPath;
            var listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            var done = new TaskCompletionSource<Code>(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                int p = ((IPEndPoint)listener.LocalEndpoint).Port;
                string redirect = "http://127.0.0.1:" + p.ToString(CultureInfo.InvariantCulture) + redirectPath;
                string verifier = NewSecret(), state = NewSecret();
                using (ct.Register(() => done.TrySetCanceled(ct)))
                {
                    _ = Task.Run(async () =>
                    {
                        while (!done.Task.IsCompleted)
                        {
                            TcpClient c;
                            try { c = await listener.AcceptTcpClientAsync().ConfigureAwait(false); }
                            catch { return; }   // stopped
                            _ = Task.Run(() => Serve(c, redirectPath, state, verifier, redirect, done));
                        }
                    });
                    openUrl(BuildAuthorizeUrl(clientId, redirect, scopes, state, Challenge(verifier), authorizeUrl));
                    return await done.Task.ConfigureAwait(false);
                }
            }
            finally
            {
                try { listener.Stop(); } catch { }
            }
        }

        /// <summary>One request on the loopback address: the redirect completes <paramref name="done"/>, anything else gets 404</summary>
        static async Task Serve(TcpClient client, string path, string state, string verifier, string redirect, TaskCompletionSource<Code> done)
        {
            using (client)
            using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15)))
            {
                try
                {
                    var stream = client.GetStream();
                    var target = await ReadTarget(stream, cts.Token).ConfigureAwait(false);
                    if (target == null) return;
                    int q = target.IndexOf('?');
                    string p = q < 0 ? target : target.Substring(0, q);
                    if (p != path) { await Respond(stream, 404, "Not found.", cts.Token).ConfigureAwait(false); return; }
                    var query = ParseQuery(q < 0 ? "" : target.Substring(q + 1));
                    query.TryGetValue("state", out var st);
                    if (st != state) { await Respond(stream, 400, "This sign-in link is not the one " + GeoBimHost.Product + " is waiting for. Start the sign-in again.", cts.Token).ConfigureAwait(false); return; }
                    if (query.TryGetValue("error", out var error))
                    {
                        query.TryGetValue("error_description", out var why);
                        string text = error == "access_denied" ? "the sign-in was declined" : (why ?? error);
                        await Respond(stream, 200, "Cesium ion: " + text + ". You can close this tab.", cts.Token).ConfigureAwait(false);
                        done.TrySetException(new OAuthException("Cesium ion: " + text));
                        return;
                    }
                    if (!query.TryGetValue("code", out var code) || string.IsNullOrEmpty(code))
                    {
                        await Respond(stream, 400, "Cesium ion sent no code. Start the sign-in again.", cts.Token).ConfigureAwait(false);
                        return;
                    }
                    await Respond(stream, 200, "Signed in to Cesium ion. You can close this tab and go back to " + GeoBimHost.Product + ".", cts.Token).ConfigureAwait(false);
                    done.TrySetResult(new Code { Value = code, Verifier = verifier, RedirectUri = redirect });
                }
                catch (Exception) { /* a broken or idle connection (browsers open spare ones): drop it */ }
            }
        }

        /// <summary>The request target of a GET ("/path?query"), headers up to 16 KB; null for anything else</summary>
        static async Task<string> ReadTarget(NetworkStream s, CancellationToken ct)
        {
            var buf = new byte[16384];
            int n = 0;
            while (true)
            {
                if (n >= buf.Length) return null;
                int k = await s.ReadAsync(buf.AsMemory(n, buf.Length - n), ct).ConfigureAwait(false);
                if (k == 0) return null;
                n += k;
                string text = Encoding.ASCII.GetString(buf, 0, n);
                if (text.Contains("\r\n\r\n"))
                {
                    var first = text.Substring(0, text.IndexOf("\r\n", StringComparison.Ordinal)).Split(' ');
                    return first.Length == 3 && first[0] == "GET" && first[2].StartsWith("HTTP/1.", StringComparison.Ordinal) ? first[1] : null;
                }
            }
        }

        static async Task Respond(NetworkStream s, int status, string text, CancellationToken ct)
        {
            string html = "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>" + WebUtility.HtmlEncode(GeoBimHost.Product) + " — Cesium ion</title></head>" +
                          "<body style=\"font-family:system-ui,sans-serif;margin:3em\"><p>" + WebUtility.HtmlEncode(text) + "</p></body></html>";
            var body = Encoding.UTF8.GetBytes(html);
            string reason = status == 200 ? "OK" : status == 404 ? "Not Found" : "Bad Request";
            var head = Encoding.ASCII.GetBytes($"HTTP/1.1 {status} {reason}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\n" +
                                              "Cache-Control: no-store\r\nConnection: close\r\n\r\n");
            await s.WriteAsync(head, ct).ConfigureAwait(false);
            await s.WriteAsync(body, ct).ConfigureAwait(false);
        }

        public static Dictionary<string, string> ParseQuery(string query)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var part in query.Split('&'))
            {
                if (part.Length == 0) continue;
                int e = part.IndexOf('=');
                string k = Uri.UnescapeDataString((e < 0 ? part : part.Substring(0, e)).Replace('+', ' '));
                string v = e < 0 ? "" : Uri.UnescapeDataString(part.Substring(e + 1).Replace('+', ' '));
                if (!d.ContainsKey(k)) d[k] = v;
            }
            return d;
        }

        /// <summary>The code becomes tokens</summary>
        public static Task<Tokens> Exchange(string clientId, Code code, CancellationToken ct = default, string tokenUrl = TokenUrl) =>
            Post(tokenUrl, new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code", ["client_id"] = clientId, ["code"] = code.Value,
                ["redirect_uri"] = code.RedirectUri, ["code_verifier"] = code.Verifier,
            }, code.RedirectUri, null, ct);

        /// <summary>New tokens from the refresh token (ion may send a new refresh token; else the old one stays)</summary>
        public static Task<Tokens> Refresh(string clientId, Tokens t, CancellationToken ct = default, string tokenUrl = TokenUrl) =>
            Post(tokenUrl, new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token", ["client_id"] = clientId, ["refresh_token"] = t.Refresh, ["redirect_uri"] = t.RedirectUri,
            }, t.RedirectUri, t, ct);

        static async Task<Tokens> Post(string url, Dictionary<string, string> body, string redirect, Tokens before, CancellationToken ct)
        {
            using (var req = new HttpRequestMessage(HttpMethod.Post, url))
            {
                req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                req.Headers.UserAgent.ParseAdd(GeoBimHost.ApiUserAgent);
                req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
                using (var resp = await Http.SendAsync(req, ct).ConfigureAwait(false))
                {
                    string text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return Parse(text, (int)resp.StatusCode, redirect, before, DateTime.UtcNow);
                }
            }
        }

        /// <summary>The token endpoint's answer; throws <see cref="OAuthException"/> with ion's reason</summary>
        public static Tokens Parse(string json, int status, string redirect, Tokens before, DateTime nowUtc)
        {
            JsonElement d;
            try { d = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json).RootElement.Clone(); }
            catch (JsonException) { throw new OAuthException($"Cesium ion: unexpected answer (HTTP {status})"); }
            string S(string k) => d.ValueKind == JsonValueKind.Object && d.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            double? N(string k) => d.ValueKind == JsonValueKind.Object && d.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : (double?)null;
            string access = S("access_token");
            if (status < 200 || status >= 300 || string.IsNullOrEmpty(access))
            {
                string why = S("error_description") ?? S("message") ?? S("error") ?? $"HTTP {status}";
                throw new OAuthException("Cesium ion refused the sign-in: " + why);
            }
            string refresh = S("refresh_token");
            return new Tokens
            {
                Access = access,
                AccessExpiresUtc = nowUtc.AddSeconds(N("expires_in") ?? 30 * 86400),
                Refresh = !string.IsNullOrEmpty(refresh) ? refresh : before?.Refresh,
                RefreshExpiresUtc = !string.IsNullOrEmpty(refresh) ? nowUtc.AddSeconds(N("refresh_token_expires_in") ?? 90 * 86400)
                                                                   : before?.RefreshExpiresUtc ?? default,
                RedirectUri = redirect,
            };
        }
    }
}
