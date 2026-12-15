// geoBIM.app — checks for the Cesium ion OAuth sign-in (src/GeoBim.Core/IonOAuth.cs), no network beyond 127.0.0.1
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using GeoBim.Core;

static class Program
{
    static int _failed;

    static void Check(bool ok, string name, object detail = null)
    {
        Console.WriteLine((ok ? "ok   " : "FAIL ") + name + (detail != null ? "  " + detail : ""));
        if (!ok) _failed++;
    }

    static readonly HttpClient Browser = new HttpClient();

    /// <summary>A fake browser: what ion would do after the user allowed access (or declined)</summary>
    static Action<string> Ion(Func<Dictionary<string, string>, string> redirectQuery, List<string> pages, Action<Dictionary<string, string>> seen = null) => url =>
    {
        var q = IonOAuth.ParseQuery(new Uri(url).Query.TrimStart('?'));
        seen?.Invoke(q);
        _ = Task.Run(async () =>
        {
            // a spare connection that never sends anything, as browsers open them
            using (var idle = new System.Net.Sockets.TcpClient())
            {
                var u = new Uri(q["redirect_uri"]);
                await idle.ConnectAsync("127.0.0.1", u.Port);
                await Browser.GetAsync(new Uri(u, "/favicon.ico"));
                var resp = await Browser.GetAsync(q["redirect_uri"] + "?" + redirectQuery(q));
                string page = (int)resp.StatusCode + " " + await resp.Content.ReadAsStringAsync();
                lock (pages) pages.Add(page);
            }
        });
    };

    static async Task<int> Main()
    {
        GeoBimHost.Configure("Check", "Settings");

        // PKCE: base64url(SHA-256(verifier)), compared with Python's hashlib for the same verifier
        Check(IonOAuth.Challenge("geobim-test-verifier-0123456789abcdefghijklmnopq") == "vNPwtAoM9Ake0XHMo1wgWCkLjGBTL7YJ5ldfOxz2CAw", "PKCE S256 challenge");
        var s1 = IonOAuth.NewSecret();
        Check(s1.Length == 43 && s1.IndexOfAny(new[] { '+', '/', '=' }) < 0 && s1 != IonOAuth.NewSecret(), "secret: 43 base64url characters, new each time", s1.Length);

        var url = IonOAuth.BuildAuthorizeUrl("2561", "http://127.0.0.1:5000/geobim/oauth2/callback", IonOAuth.UploadScopes, "st", "ch");
        var q = IonOAuth.ParseQuery(new Uri(url).Query.TrimStart('?'));
        Check(url.StartsWith("https://ion.cesium.com/oauth?") && q["response_type"] == "code" && q["client_id"] == "2561" &&
              q["redirect_uri"] == "http://127.0.0.1:5000/geobim/oauth2/callback" && q["scope"] == "assets:list assets:read assets:write" &&
              q["state"] == "st" && q["code_challenge"] == "ch" && q["code_challenge_method"] == "S256", "authorize URL", url);

        // the redirect: a code comes back; the favicon and an idle connection do not get in the way
        var pages = new List<string>();
        string sentState = null, sentChallenge = null;
        var code = await IonOAuth.Authorize("2561", "/geobim/oauth2/callback", IonOAuth.UploadScopes,
            Ion(x => "code=abc%2B1&state=" + Uri.EscapeDataString(x["state"]), pages, x => { sentState = x["state"]; sentChallenge = x["code_challenge"]; }),
            new CancellationTokenSource(TimeSpan.FromSeconds(20)).Token);
        Check(code.Value == "abc+1", "redirect: the code", code.Value);
        Check(code.RedirectUri.StartsWith("http://127.0.0.1:") && code.RedirectUri.EndsWith("/geobim/oauth2/callback"), "redirect: 127.0.0.1, a free port, the path", code.RedirectUri);
        Check(IonOAuth.Challenge(code.Verifier) == sentChallenge && sentState != code.Verifier, "redirect: the verifier belongs to the challenge sent");
        await Task.Delay(300);
        lock (pages) Check(pages.Count == 1 && pages[0].StartsWith("200 ") && pages[0].Contains("Signed in to Cesium ion"), "redirect: the browser gets a page", pages.Count > 0 ? pages[0].Substring(0, 4) : "none");

        // a wrong state is refused and the wait goes on (here until the timeout)
        pages.Clear();
        try
        {
            await IonOAuth.Authorize("2561", "/cb", IonOAuth.UploadScopes, Ion(x => "code=x&state=forged", pages), new CancellationTokenSource(TimeSpan.FromSeconds(3)).Token);
            Check(false, "wrong state: refused");
        }
        catch (OperationCanceledException) { lock (pages) Check(pages.Count == 1 && pages[0].StartsWith("400 "), "wrong state: refused, still waiting", pages.Count > 0 ? pages[0].Substring(0, 4) : "none"); }

        // declined in ion
        pages.Clear();
        try
        {
            await IonOAuth.Authorize("2561", "/cb", IonOAuth.UploadScopes,
                Ion(x => "error=access_denied&state=" + Uri.EscapeDataString(x["state"]), pages), new CancellationTokenSource(TimeSpan.FromSeconds(20)).Token);
            Check(false, "declined: an error");
        }
        catch (IonOAuth.OAuthException ex) { Check(ex.Message.Contains("declined"), "declined: an error", ex.Message); }

        // the token answer
        var now = new DateTime(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
        var t = IonOAuth.Parse("{\"access_token\":\"A\",\"token_type\":\"bearer\",\"expires_in\":2592000,\"refresh_token\":\"R\",\"refresh_token_expires_in\":7776000}",
            200, "http://127.0.0.1:1/cb", null, now);
        Check(t.Access == "A" && t.Refresh == "R" && t.AccessExpiresUtc == now.AddDays(30) && t.RefreshExpiresUtc == now.AddDays(90) && t.RedirectUri == "http://127.0.0.1:1/cb",
            "tokens: access 30 days, refresh 90 days");
        Check(t.AccessUsable(now.AddDays(29)) && !t.AccessUsable(now.AddDays(30).AddHours(-1)) && t.CanRefresh(now.AddDays(89)) && !t.CanRefresh(now.AddDays(90)),
            "tokens: usable / refreshable windows");
        var t2 = IonOAuth.Parse("{\"access_token\":\"B\",\"expires_in\":100}", 200, "u", t, now);
        Check(t2.Access == "B" && t2.Refresh == "R" && t2.RefreshExpiresUtc == t.RefreshExpiresUtc, "refresh without a new refresh token keeps the old one");
        try { IonOAuth.Parse("{\"error\":\"invalid_grant\",\"error_description\":\"Code expired\"}", 400, "u", null, now); Check(false, "refused: ion's reason"); }
        catch (IonOAuth.OAuthException ex) { Check(ex.Message.Contains("Code expired"), "refused: ion's reason", ex.Message); }
        try { IonOAuth.Parse("<html>", 502, "u", null, now); Check(false, "not JSON: an error"); }
        catch (IonOAuth.OAuthException ex) { Check(ex.Message.Contains("502"), "not JSON: an error", ex.Message); }

        Console.WriteLine(_failed == 0 ? "all OAuth checks passed" : _failed + " OAuth check(s) failed");
        return _failed == 0 ? 0 : 1;
    }
}
