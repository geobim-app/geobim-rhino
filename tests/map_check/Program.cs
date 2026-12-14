// geoBIM.app — checks of the map page in the user's browser (see map_check.csproj)
// © 2026 Christof Lorenz
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using GeoBim.Core;

static class Program
{
    static int failed;

    static void Check(bool ok, string text, object detail = null)
    {
        Console.WriteLine((ok ? "ok   " : "FAIL ") + text + (detail != null ? "  " + detail : ""));
        if (!ok) failed++;
    }

    /// <summary>Search without any service: one hit in Bern, one in Zurich</summary>
    static Task<string> FakeSearch(string text) => Task.FromResult(
        "{\"hits\":[{\"label\":\"Bern (test: " + text.Replace("\"", "") + ")\",\"source\":\"swisstopo\",\"lat\":46.948,\"lon\":7.4474}," +
        "{\"label\":\"Zürich HB (test)\",\"source\":\"swisstopo\",\"lat\":47.3782,\"lon\":8.5402}],\"note\":null,\"osm\":\"\"}");

    /// <summary>A raw request, so Host and Origin can be anything</summary>
    static async Task<int> Raw(Uri url, string method, string host, string origin, string body = "")
    {
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, url.Port);
        var s = tcp.GetStream();
        var b = Encoding.UTF8.GetBytes(body);
        var req = $"{method} {url.PathAndQuery} HTTP/1.1\r\nHost: {host}\r\n" + (origin != null ? $"Origin: {origin}\r\n" : "") +
                  $"Content-Length: {b.Length}\r\nConnection: close\r\n\r\n";
        await s.WriteAsync(Encoding.ASCII.GetBytes(req));
        await s.WriteAsync(b);
        var buf = new byte[4096];
        int n = await s.ReadAsync(buf);
        var status = Encoding.ASCII.GetString(buf, 0, n).Split(' ');
        return status.Length > 1 && int.TryParse(status[1], out int code) ? code : -1;
    }

    static async Task<int> Main(string[] args)
    {
        GeoBimHost.Configure("Revit", "geoBIM.app → Settings");

        if (args.Contains("open") || args.Contains("serve"))
        {
            using var mb = new MapBrowser(new MapPage.Options { Lat = 46.9481, Lon = 7.4474, Swiss = true,
                Outline = new() { (-10, -6), (10, -6), (10, 6), (-10, 6) } }, "the test", FakeSearch);
            mb.Picked += p => Console.WriteLine("picked " + MapPage.Describe(p));
            Console.WriteLine("map page: " + mb.Url);
            if (args.Contains("open")) mb.OpenInBrowser();
            var r = await mb.Completion;
            Console.WriteLine(r.Ok ? "OK: " + MapPage.Describe(r.Pick) : "cancelled");
            return 0;
        }

        // 1. Page, position, terrain, search, OK
        using (var mb = new MapBrowser(new MapPage.Options { Swiss = true }, "Revit", FakeSearch))
        using (var http = new HttpClient())
        {
            var url = new Uri(mb.Url);
            Check(url.Host == "127.0.0.1" && url.AbsolutePath.Length > 40, "served on 127.0.0.1 with a secret path", url.GetLeftPart(UriPartial.Authority));
            int picks = 0;
            mb.Picked += _ => picks++;

            var page = await http.GetAsync(url);
            string html = await page.Content.ReadAsStringAsync();
            Check(page.StatusCode == HttpStatusCode.OK && page.Content.Headers.ContentType.MediaType == "text/html", "GET page: 200 text/html");
            Check(html.Contains("post:\"" + mb.Url + "msg\"") && html.Contains("host:\"Revit\""), "page knows where to post and its host");
            Check(page.Headers.TryGetValues("Referrer-Policy", out var rp) && rp.First() == "no-referrer", "no Referer to the tile servers (it would carry the secret)");

            async Task<HttpResponseMessage> Post(string msg)
            {
                var req = new HttpRequestMessage(HttpMethod.Post, mb.Url + "msg") { Content = new StringContent(msg, Encoding.UTF8, "text/plain") };
                req.Headers.Add("Origin", url.GetLeftPart(UriPartial.Authority));
                return await http.SendAsync(req);
            }

            Check((await Post("geobim-ok")).StatusCode == HttpStatusCode.Conflict, "OK before a pick: 409, still waiting");
            Check(!mb.Completion.IsCompleted, "not completed yet");

            var hits = await Post("geobim-search:1:Bundesplatz \"3\"");
            string json = await hits.Content.ReadAsStringAsync();
            Check(hits.StatusCode == HttpStatusCode.OK && json.Contains("Bundesplatz") && json.Contains("Zürich"), "search: hits as JSON (UTF-8)", json.Length);

            Check((await Post("geobim:46.94810000,7.44740000")).StatusCode == HttpStatusCode.NoContent, "position: 204");
            Check((await Post("geobim:46.94810000,7.44740000,541.37")).StatusCode == HttpStatusCode.NoContent, "terrain: 204");
            Check((await Post("geobim:47.00000000,8.00000000,999")).StatusCode == HttpStatusCode.NoContent, "late terrain for another point: 204, ignored");
            Check(picks == 2, "Picked raised for position and terrain", picks);

            var ok = await Post("geobim-ok");
            Check(ok.StatusCode == HttpStatusCode.OK, "OK: 200");
            var r = await mb.Completion.WaitAsync(TimeSpan.FromSeconds(5));
            Check(r.Ok && r.Pick.Lat == 46.9481 && r.Pick.Lon == 7.4474 && r.Pick.Terrain == 541.37, "result: the pick with its terrain", MapPage.Describe(r.Pick));

            bool refused;
            try { refused = (await Post("geobim-cancel")).StatusCode != HttpStatusCode.OK; } catch (HttpRequestException) { refused = true; }
            Check(refused, "after OK the server is gone");
        }

        // 2. Foreign requests
        using (var mb = new MapBrowser(new MapPage.Options(), "Revit", FakeSearch))
        {
            var url = new Uri(mb.Url);
            string host = url.Authority, origin = "http://" + host, msg = mb.Url + "msg";
            Check(await Raw(url, "GET", host, null) == 200, "raw GET with the right Host: 200");
            Check(await Raw(new Uri($"http://{host}/"), "GET", host, null) == 404, "without the secret: 404");
            Check(await Raw(new Uri($"http://{host}/wrong-secret/msg"), "POST", host, origin, "geobim-cancel") == 404, "wrong secret: 404");
            Check(await Raw(url, "GET", "evil.example:" + url.Port, null) == 403, "other Host (DNS rebinding): 403");
            Check(await Raw(new Uri(msg), "POST", host, "https://evil.example", "geobim-cancel") == 403, "POST from another origin: 403");
            Check(await Raw(new Uri(msg), "POST", host, null, "geobim-cancel") == 403, "POST without Origin: 403");
            Check(await Raw(new Uri(msg), "POST", host, origin, "hello") == 400, "unknown message: 400");
            Check(!mb.Completion.IsCompleted, "none of them ended the session");
            Check(await Raw(new Uri(msg), "POST", host, origin, "geobim-cancel") == 200, "Cancel: 200");
            var r = await mb.Completion.WaitAsync(TimeSpan.FromSeconds(5));
            Check(!r.Ok && r.Pick == null, "result: cancelled");
        }

        // 3. Dispose while waiting (the plugin's Cancel)
        var waiting = new MapBrowser(new MapPage.Options(), "Revit", FakeSearch);
        waiting.Dispose();
        var d = await waiting.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        Check(!d.Ok, "Dispose ends the session as cancelled");

        // 4. The WebView page (Rhino) has no browser-mode settings
        string webview = MapPage.Html(new MapPage.Options());
        Check(!webview.Contains("post:") && !webview.Contains("host:"), "WebView page: no post/host settings (document.title as before)");

        Console.WriteLine(failed == 0 ? "all map checks passed" : failed + " map check(s) failed");
        return failed == 0 ? 0 : 1;
    }
}
