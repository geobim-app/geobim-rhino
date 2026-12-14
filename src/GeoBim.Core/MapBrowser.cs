// geoBIM.app core (shared by the Rhino and Revit plugins)
// © 2026 Christof Lorenz
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GeoBim.Core
{
    /// <summary>
    /// The map page (<see cref="MapPage"/>) in the user's own browser, for a plugin without a web view of its own
    /// (Revit): a tiny HTTP server on 127.0.0.1 with a free port serves the page and takes its messages (position,
    /// terrain height, search, OK, Cancel); <see cref="Completion"/> ends with OK or Cancel.
    ///
    /// Only the page may talk to it: every path starts with a random secret (256 bit), the Host header must be
    /// 127.0.0.1:port (no DNS rebinding) and a POST must come from that origin (no other site's page). Requests are
    /// small and closed after the answer. No UI types: the plugin shows its own "waiting for the browser" window.
    /// </summary>
    public sealed class MapBrowser : IDisposable
    {
        public class Result
        {
            public bool Ok;              // OK in the page (with a pick); false: Cancel, Close or Dispose
            public MapPage.Pick Pick;    // null unless Ok
        }

        const int MaxHeader = 16 * 1024, MaxBody = 64 * 1024;
        static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);

        readonly TcpListener listener;
        readonly string secret, html, host, origin;
        readonly Func<string, Task<string>> search;
        readonly TaskCompletionSource<Result> done = new TaskCompletionSource<Result>(TaskCreationOptions.RunContinuationsAsynchronously);
        readonly CancellationTokenSource stop = new CancellationTokenSource();
        readonly object gate = new object();
        MapPage.Pick pick;

        /// <summary>The page's address (contains the secret: hand it to the browser only)</summary>
        public string Url { get; }
        /// <summary>Ends with OK or Cancel in the page, or with Ok false on <see cref="Dispose"/></summary>
        public Task<Result> Completion => done.Task;
        /// <summary>Each new position or terrain height (on a pool thread)</summary>
        public event Action<MapPage.Pick> Picked;

        /// <param name="options">The page's options (Post and Host are set here)</param>
        /// <param name="hostName">The application, for the page's texts ("Revit")</param>
        /// <param name="search">Search for the page; default <see cref="MapPage.SearchJson"/> (swisstopo, Nominatim)</param>
        public MapBrowser(MapPage.Options options, string hostName, Func<string, Task<string>> search = null)
        {
            this.search = search ?? MapPage.SearchJson;
            var bytes = new byte[32];
            RandomNumberGenerator.Fill(bytes);
            secret = Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            host = "127.0.0.1:" + port;
            origin = "http://" + host;
            Url = origin + "/" + secret + "/";

            options.Post = Url + "msg";
            options.Host = hostName;
            html = MapPage.Html(options);
            _ = AcceptLoop();
        }

        /// <summary>Opens <see cref="Url"/> in the default browser (Windows, macOS)</summary>
        public void OpenInBrowser() => Process.Start(new ProcessStartInfo(Url) { UseShellExecute = true })?.Dispose();

        public void Dispose()
        {
            Finish(new Result());
        }

        void Finish(Result r)
        {
            if (!done.TrySetResult(r)) return;
            stop.Cancel();
            try { listener.Stop(); } catch { }
        }

        async Task AcceptLoop()
        {
            while (!stop.IsCancellationRequested)
            {
                TcpClient client;
                try { client = await listener.AcceptTcpClientAsync().ConfigureAwait(false); }
                catch { break; }   // stopped
                _ = Task.Run(() => Serve(client));
            }
        }

        async Task Serve(TcpClient client)
        {
            using (client)
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(stop.Token))
            {
                cts.CancelAfter(RequestTimeout);
                try
                {
                    var stream = client.GetStream();
                    var req = await Read(stream, cts.Token).ConfigureAwait(false);
                    var (status, type, body, after) = await Handle(req).ConfigureAwait(false);
                    await Write(stream, status, type, body, cts.Token).ConfigureAwait(false);
                    after?.Invoke();
                }
                catch (Exception) { /* bad or broken request, timeout, stopped: drop the connection */ }
            }
        }

        class Request
        {
            public string Method = "", Path = "", Host, Origin;
            public string Body = "";
        }

        async Task<(int Status, string Type, string Body, Action After)> Handle(Request r)
        {
            if (r == null) return (400, "text/plain", "bad request", null);
            if (r.Host != host) return (403, "text/plain", "forbidden", null);
            string prefix = "/" + secret + "/";
            if (!r.Path.StartsWith(prefix, StringComparison.Ordinal)) return (404, "text/plain", "not found", null);
            string rest = r.Path.Substring(prefix.Length);

            if (r.Method == "GET" && (rest == "" || rest == "index.html"))
                return (200, "text/html; charset=utf-8", html, null);
            if (r.Method != "POST" || rest != "msg") return (404, "text/plain", "not found", null);
            if (r.Origin != origin) return (403, "text/plain", "forbidden", null);

            var m = MapPage.Parse(r.Body);
            switch (m.Kind)
            {
                case MapPage.MessageKind.Search:
                    return (200, "application/json; charset=utf-8", await search(m.SearchText ?? "").ConfigureAwait(false), null);
                case MapPage.MessageKind.Position:
                    MapPage.Pick now = null;
                    lock (gate)
                    {
                        (double, double, double?)? before = pick == null ? null : (pick.Lat, pick.Lon, pick.Terrain);
                        pick = MapPage.Apply(pick, m);
                        // a late terrain height for an older click changes nothing: no event
                        if (pick != null && before != (pick.Lat, pick.Lon, pick.Terrain))
                            now = new MapPage.Pick { Lat = pick.Lat, Lon = pick.Lon, Terrain = pick.Terrain };
                    }
                    if (now != null) Picked?.Invoke(now);
                    return (204, null, "", null);
                case MapPage.MessageKind.Ok:
                    MapPage.Pick final;
                    lock (gate) final = pick;
                    if (final == null) return (409, "text/plain", "no position picked", null);
                    return (200, "text/plain", "ok", () => Finish(new Result { Ok = true, Pick = final }));
                case MapPage.MessageKind.Cancel:
                    return (200, "text/plain", "ok", () => Finish(new Result()));
                default:
                    return (400, "text/plain", "bad message", null);
            }
        }

        /// <summary>Reads one HTTP/1.x request: headers up to 16 KB, a body up to 64 KB (Content-Length)</summary>
        static async Task<Request> Read(NetworkStream s, CancellationToken ct)
        {
            var buf = new byte[MaxHeader + MaxBody];
            int n = 0, headerEnd = -1;
            while (headerEnd < 0)
            {
                if (n >= MaxHeader) return null;
                int k = await s.ReadAsync(buf.AsMemory(n, MaxHeader - n), ct).ConfigureAwait(false);
                if (k == 0) return null;
                n += k;
                for (int i = Math.Max(0, n - k - 3); i + 3 < n; i++)
                    if (buf[i] == '\r' && buf[i + 1] == '\n' && buf[i + 2] == '\r' && buf[i + 3] == '\n') { headerEnd = i; break; }
            }
            var lines = Encoding.ASCII.GetString(buf, 0, headerEnd).Split(new[] { "\r\n" }, StringSplitOptions.None);
            var first = lines[0].Split(' ');
            if (first.Length != 3 || !first[2].StartsWith("HTTP/1.", StringComparison.Ordinal)) return null;
            var r = new Request { Method = first[0], Path = first[1] };
            int length = 0;
            for (int i = 1; i < lines.Length; i++)
            {
                int c = lines[i].IndexOf(':');
                if (c <= 0) continue;
                string name = lines[i].Substring(0, c).Trim(), value = lines[i].Substring(c + 1).Trim();
                if (name.Equals("Host", StringComparison.OrdinalIgnoreCase)) r.Host = value;
                else if (name.Equals("Origin", StringComparison.OrdinalIgnoreCase)) r.Origin = value;
                else if (name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase) && !int.TryParse(value, out length)) return null;
                else if (name.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase)) return null;   // not needed, not supported
            }
            if (length < 0 || length > MaxBody) return null;
            int bodyStart = headerEnd + 4, have = n - bodyStart;
            while (have < length)
            {
                int k = await s.ReadAsync(buf.AsMemory(bodyStart + have, length - have), ct).ConfigureAwait(false);
                if (k == 0) return null;
                have += k;
            }
            r.Body = Encoding.UTF8.GetString(buf, bodyStart, length);
            return r;
        }

        static async Task Write(NetworkStream s, int status, string type, string body, CancellationToken ct)
        {
            string reason = status switch { 200 => "OK", 204 => "No Content", 400 => "Bad Request", 403 => "Forbidden", 404 => "Not Found", 409 => "Conflict", _ => "Error" };
            var payload = Encoding.UTF8.GetBytes(body ?? "");
            var head = new StringBuilder();
            head.Append("HTTP/1.1 ").Append(status).Append(' ').Append(reason).Append("\r\n");
            if (type != null) head.Append("Content-Type: ").Append(type).Append("\r\n");
            head.Append("Content-Length: ").Append(payload.Length).Append("\r\n");
            head.Append("Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n");
            var h = Encoding.ASCII.GetBytes(head.ToString());
            await s.WriteAsync(h, ct).ConfigureAwait(false);
            if (payload.Length > 0) await s.WriteAsync(payload, ct).ConfigureAwait(false);
            await s.FlushAsync(ct).ConfigureAwait(false);
        }
    }
}
