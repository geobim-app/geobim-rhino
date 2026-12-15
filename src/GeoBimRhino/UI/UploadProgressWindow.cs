// geoBIM.app for Rhino
// © 2026 Christof Lorenz
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Eto.Forms;
using GeoBim.Core;

namespace GeoBimRhino.UI
{
    /// <summary>
    /// The window beside Rhino (not modal, Rhino stays usable) that sends a file, remembers the result in the document,
    /// follows the conversion on the server and opens the result in the browser when it is ready, showing each step;
    /// as in geoBIM.app for Revit (its UI/UploadProgressWindow.cs). Network only, never RhinoCommon: the command hands
    /// in what touches the document (<see cref="Remember"/>, <see cref="Release"/>). Closing it while sending stops the
    /// upload; afterwards it only stops following, the server converts on.
    /// </summary>
    public abstract class UploadProgressWindow : Form
    {
        /// <summary>Writes keys into the document (null value: remove); returns an error text or null</summary>
        public delegate string Remember(Dictionary<string, string> values);

        readonly CancellationTokenSource _cts = new CancellationTokenSource();
        readonly Theme.Steps _steps;
        readonly Theme.Progress _bar = new Theme.Progress();
        readonly Control _barRow;
        readonly Theme.Callout _note = new Theme.Callout(Theme.Kind.Info);
        readonly Theme.Callout _warning = new Theme.Callout(Theme.Kind.Warning);
        readonly Theme.Callout _error = new Theme.Callout(Theme.Kind.Error);
        readonly Theme.FlatButton _open;
        readonly Theme.FlatButton _close = Theme.Secondary("Cancel upload");
        readonly string _path;
        readonly Action _release;
        readonly int _stepCount;
        bool _sending = true, _closed;
        int _current;
        string _url;

        /// <param name="release">Another upload may start (called once, when the sending is over or failed)</param>
        /// <param name="steps">The steps after the export (which is done when the window opens)</param>
        protected UploadProgressWindow(string icon, string title, string summary, string details, string warning, string path, Action release,
                                       string openLabel, params string[] steps)
        {
            _path = path;
            _release = release;
            var all = new string[steps.Length + 1];
            all[0] = "Exported from Rhino";
            Array.Copy(steps, 0, all, 1, steps.Length);
            _stepCount = all.Length;
            _steps = new Theme.Steps(all);
            _steps.Set(0, Theme.Steps.State.Done, summary);
            _open = Theme.Primary(openLabel);
            _open.Visible = false;
            _warning.Message = warning;
            _barRow = Theme.Pad(_bar, 28, 0, 0, 2);

            var stepCard = Theme.Card(null, _steps, _barRow);
            var body = Theme.Stack(stepCard, Theme.Spaced(_error), Theme.Spaced(_warning), Theme.Spaced(_note),
                string.IsNullOrEmpty(details) ? null : Theme.Pad(new Theme.Disclosure("Details", Theme.Hint(details)), 0, 0, 0, 8));
            Theme.Layout(this, icon, title, null, body, null, _close, _open);
            ShowInTaskbar = false;
            Minimizable = false;
            Maximizable = false;

            _open.Click += (o, e) => OpenUrl();
            _close.Click += (o, e) => Close();
            Closed += (o, e) => { _closed = true; _cts.Cancel(); Release(); };
            Shown += async (o, e) =>
            {
                try { await Run(_cts.Token); }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    string what = _sending ? "The upload failed: " : "";
                    Release();
                    Failed(what + ((ex as AggregateException)?.InnerException?.Message ?? ex.Message));
                }
                finally { Release(); }
            };
        }

        /// <summary>Sends (calling <see cref="SendingOver"/> when the file is through), then follows the conversion</summary>
        protected abstract Task Run(CancellationToken ct);

        /// <summary>Step <paramref name="index"/> (1 = the first after the export) runs now; the ones before are done</summary>
        protected internal void Step(int index, string detail = null, bool busy = true)
        {
            if (_closed) return;
            for (int i = _current; i < index; i++) _steps.Set(i, Theme.Steps.State.Done);
            _current = index;
            _steps.Set(index, Theme.Steps.State.Running, detail ?? "");
            _bar.Busy = busy;
            if (!busy) _bar.Value = 0;
            _barRow.Visible = true;
            Theme.Refit(this);
        }

        protected internal void Detail(string text) { if (!_closed) _steps.Detail(_current, text); }

        /// <summary>Upload progress (0…1) for the bar and the step's detail line; reported on the UI thread</summary>
        protected IProgress<double> SendProgress() =>
            new Progress<double>(f =>
            {
                if (!_sending || _closed) return;
                _bar.Value = f;
                _steps.Detail(_current, $"{f * 100:0} %");
            });

        protected internal void Note(string text)
        {
            if (!_closed) _note.Message = (_note.Message.Length > 0 ? _note.Message + "\n" : "") + text;
        }

        protected internal void Warn(string text)
        {
            if (!_closed) _warning.Message = (_warning.Message.Length > 0 ? _warning.Message + "\n" : "") + text;
        }

        /// <summary>The sending is over: another upload may start, the temporary file goes; Close no longer cancels</summary>
        protected internal void SendingOver()
        {
            if (!Release() || _closed) return;
            _close.Label = "Close";
        }

        /// <summary>Another upload may start, the temporary file goes; false when that happened before</summary>
        bool Release()
        {
            if (!_sending) return false;
            _sending = false;
            try { _release?.Invoke(); } catch { /* the command's state only */ }
            try { File.Delete(_path); } catch { /* the temp folder is cleaned up some day anyway */ }
            return true;
        }

        /// <summary>The document remembers what was uploaded</summary>
        protected void Store(Remember remember, Dictionary<string, string> values, string ok)
        {
            string error;
            try { error = remember?.Invoke(values); }
            catch (Exception ex) { error = ex.Message; }
            Note(error == null ? ok : "The document could not remember it (" + error + ").");
        }

        /// <summary>Done: all steps ticked, the link opens in the browser</summary>
        protected internal void Ready(string url, string detail)
        {
            if (_closed) return;
            _url = url;
            int last = _stepCount - 1;
            for (int i = _current; i <= last; i++) _steps.Set(i, Theme.Steps.State.Done, i == last ? detail : null);
            _current = last;
            _bar.Busy = false;
            _barRow.Visible = false;
            _open.Visible = true;
            _close.Label = "Close";
            Theme.Refit(this);
            OpenUrl();
        }

        protected internal void Failed(string text)
        {
            if (_closed) return;
            _steps.Set(_current, Theme.Steps.State.Failed);
            _bar.Busy = false;
            _barRow.Visible = false;
            _error.Message = text;
            _close.Label = "Close";
        }

        /// <summary>Asks <paramref name="poll"/> every few seconds for 3 hours; it returns true when it is done</summary>
        protected static async Task Follow(Func<Task<bool>> poll, TimeSpan every, CancellationToken ct, Action tooLong)
        {
            var deadline = DateTime.UtcNow.AddHours(3);
            while (DateTime.UtcNow < deadline)
            {
                await Task.Delay(every, ct);
                if (await poll()) return;
            }
            tooLong();
        }

        protected static string Str(JsonElement e, string name) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        void OpenUrl()
        {
            if (_url == null || PreviewMode) return;
            try { Process.Start(new ProcessStartInfo(_url) { UseShellExecute = true })?.Dispose(); }
            catch (Exception ex) { Note("Could not open the browser (" + ex.Message + "): " + _url); }
        }

        /// <summary>For tests/ui_preview: Run sends nothing, the states are set from outside</summary>
        internal void PreviewBar(double value) => _bar.Value = value;
        internal bool PreviewMode { get; set; }
    }

    /// <summary>Upload to geoBIM.app: the file to the server, the slug into the document, the conversion followed</summary>
    public class GeoBimUploadWindow : UploadProgressWindow
    {
        public class Job
        {
            public string Server, Token, Path, Name, Replace, Format;
            /// <summary>The document key for the slug (slug|server or glbslug|server)</summary>
            public string SlugKey;
            public GeoBimClient.Placement Placement;
            public Remember Remember;
        }

        /// <summary>The document key for the format of the last upload</summary>
        public const string FormatKey = "format";

        readonly Job _job;

        public GeoBimUploadWindow(Job job, string summary, string details, string warning, Action release)
            : base("geobim", "Upload to geoBIM.app", summary, details, warning, job.Path, release, "Open in geoBIM.app",
                   "Send to " + Host(job.Server), "Convert on geoBIM.app", "Open in the browser")
        {
            _job = job;
        }

        static string Host(string server) => Uri.TryCreate(server, UriKind.Absolute, out var u) ? u.Host : server;

        protected override async Task Run(CancellationToken ct)
        {
            if (PreviewMode) return;
            var client = new GeoBimClient(_job.Server, _job.Token);
            var progress = SendProgress();
            GeoBimClient.UploadResult up;
            Step(1, _job.Replace != null ? $"replaces “{_job.Replace}”" : "as a new model", busy: false);
            try
            {
                up = await Task.Run(() => client.Upload(_job.Path, _job.Name, _job.Replace, progress, ct, _job.Placement), ct);
            }
            catch (GeoBimClient.ApiException ex) when (_job.Replace != null && ex.Status == HttpStatusCode.NotFound)
            {
                Note($"“{_job.Replace}” is gone on the server: uploading as a new model.");
                up = await Task.Run(() => client.Upload(_job.Path, _job.Name, null, progress, ct, _job.Placement), ct);
            }
            SendingOver();
            Step(2, $"as “{up.Slug}”");
            Store(_job.Remember, new Dictionary<string, string> { [_job.SlugKey] = up.Slug, [FormatKey] = _job.Format },
                "The document remembers it: the next upload replaces it (save the document to keep that).");

            string url = client.ModelUrl(up.Slug), last = null;
            await Follow(async () =>
            {
                JsonElement st;
                try { st = await Task.Run(() => client.Status(up.JobId, ct), ct); }
                catch (GeoBimClient.ApiException ex) { Failed("The server lost track of the conversion: " + ex.Message); return true; }
                catch (OperationCanceledException) { throw; }
                catch (Exception) { return false; }   // network hiccup: keep asking
                string status = Str(st, "status");
                if (status == "done")
                {
                    string placed = Str(st, "placement"), warning = Str(st, "warning");
                    if (!string.IsNullOrEmpty(warning)) Warn("Note from the server: " + warning);
                    Ready(url, url + (string.IsNullOrEmpty(placed) ? "" : "\nPlacement: " + placed));
                    return true;
                }
                if (status == "error")
                {
                    Failed("The conversion failed: " + (Str(st, "message") ?? "unknown error"));
                    return true;
                }
                string line = status == "queued" ? "waiting for another conversion"
                    : "as “" + up.Slug + "”" + (Str(st, "progress") is string pr ? ": " + pr : "");
                if (line != last) Detail(last = line);
                return false;
            }, TimeSpan.FromSeconds(3), ct, () => Failed("Still converting after 3 hours: see the model list in geoBIM.app."));
        }
    }

    /// <summary>Upload to Cesium ion: a new asset with its position, the file to ion's storage, the tiling followed</summary>
    public class IonUploadWindow : UploadProgressWindow
    {
        public class Job
        {
            public string Path, Name, Description;
            public double Lon, Lat, Height;   // ellipsoidal height
            /// <summary>The access token: the sign-in's (refreshed) or the stored one; null = none</summary>
            public Func<CancellationToken, Task<string>> Token;
            public Remember Remember;
            /// <summary>Also to remember once the asset exists (the geoid choice); a null value removes a key</summary>
            public Dictionary<string, string> Keep = new Dictionary<string, string>();
        }

        /// <summary>The document key for the last Cesium ion asset</summary>
        public const string AssetKey = "ionasset";

        readonly Job _job;

        public IonUploadWindow(Job job, string summary, string details, string warning, Action release)
            : base("ion", "Upload to Cesium ion", summary, details, warning, job.Path, release, "Open in Cesium ion",
                   "Create the asset in your account", "Send to Cesium ion", "Tile on Cesium ion", "Open in the browser")
        {
            _job = job;
        }

        protected override async Task Run(CancellationToken ct)
        {
            if (PreviewMode) return;
            Step(1, "signing in");
            string token = await _job.Token(ct) ?? throw new InvalidOperationException("not signed in to Cesium ion (Settings → Cesium ion)");
            var client = new IonClient(token);
            var progress = SendProgress();
            Detail($"“{_job.Name}”");
            var asset = await Task.Run(() => client.CreateAsset(_job.Name, _job.Description, _job.Lon, _job.Lat, _job.Height, ct), ct);
            string id = asset.Id.ToString(CultureInfo.InvariantCulture);
            Store(_job.Remember, new Dictionary<string, string>(_job.Keep) { [AssetKey] = id },
                $"The document remembers asset {id} (save the document to keep that).");
            Detail($"“{_job.Name}”, asset {id}");
            Step(2, null, busy: false);
            await Task.Run(() => IonClient.PutS3(asset.Upload, _job.Path, progress, ct), ct);
            await Task.Run(() => client.Complete(asset, ct), ct);
            SendingOver();
            Step(3, "waiting");

            string url = IonClient.AssetUrl(asset.Id), last = null;
            await Follow(async () =>
            {
                JsonElement st;
                try { st = await Task.Run(() => client.GetAsset(asset.Id, ct), ct); }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) when (!(ex is IonClient.ApiException)) { return false; }   // network hiccup
                string status = Str(st, "status") ?? "";
                if (status == "COMPLETE") { Ready(url, url); return true; }
                if (status == "DATA_ERROR" || status == "ERROR")
                {
                    Failed($"Cesium ion could not tile it ({status}): see {url}");
                    return true;
                }
                string line = status == "IN_PROGRESS" && st.TryGetProperty("percentComplete", out var pc) && pc.ValueKind == JsonValueKind.Number
                    ? $"{pc.GetDouble():0} %" : "waiting (" + status.ToLowerInvariant().Replace('_', ' ') + ")";
                if (line != last) Detail(last = line);
                return false;
            }, TimeSpan.FromSeconds(5), ct, () => Failed("Still tiling after 3 hours: see " + url));
        }
    }
}
