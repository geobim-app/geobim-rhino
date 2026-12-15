// geoBIM.app core (shared by the Rhino and Revit plugins)
// © 2026 Christof Lorenz
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace GeoBim.Core
{
    /// <summary>
    /// The map page (Leaflet 1.9.4 from unpkg, pinned by its SRI hash) that each plugin shows in its own
    /// window: swisstopo's national map and aerial images (Switzerland), USGS's aerial images (USA, public
    /// domain) and BKG's TopPlusOpen (Europe, world); outside Switzerland the page takes USGS in the USA and
    /// TopPlusOpen elsewhere by itself. A search box, the model outline. Pick mode: a click places the
    /// marker, the outline follows it. Show mode: just the map. After a pick the page reads the terrain
    /// height there from Mapterhorn's Terrarium tiles (tiles.mapterhorn.com, heights above sea level; the
    /// browser decodes the WebP).
    /// The page talks to the plugin with messages: "geobim:lat,lon" reports a click, "geobim:lat,lon,height" adds
    /// the terrain, "geobim-search:n:text" asks for a search, which the plugin runs (Places: swisstopo and
    /// Nominatim, with the plugin's User-Agent and Nominatim's rate limit).
    /// Two ways to carry them:
    /// - In a WebView of the plugin's own (Rhino) the page sets document.title; the plugin runs the search and
    ///   hands the hits back by running <see cref="SearchScript"/>'s showHits(…) in the page.
    /// - In the user's browser (Revit, <see cref="MapBrowser"/>) the page posts them to <see cref="Options.Post"/>
    ///   on 127.0.0.1, gets the hits as the answer, and has its own OK and Cancel ("geobim-ok", "geobim-cancel").
    /// No UI types: the window around it belongs to the plugin.
    /// </summary>
    public static class MapPage
    {
        public class Options
        {
            public string Title = "geoBIM.app — position";
            public bool Pick = true;
            public double? Lat, Lon;                               // marker at the start
            public List<(double East, double North)> Outline;      // pick: outline in metres east/north of the marker
            public List<(double Lat, double Lon)> OutlineLatLon;   // show: outline at its place
            public bool Swiss;                                     // start on swisstopo's map (else BKG's)
            /// <summary>Browser mode: URL the page posts its messages to (set by <see cref="MapBrowser"/>); null = document.title</summary>
            public string Post;
            /// <summary>Browser mode: the application waiting for the page, for its texts ("Revit")</summary>
            public string Host;
        }

        /// <summary>The picked position and, when Mapterhorn answered, the terrain height there</summary>
        public class Pick
        {
            public double Lat, Lon;
            public double? Terrain;   // metres above sea level (Mapterhorn)
        }

        public enum MessageKind { None, Search, Position, Ok, Cancel }

        /// <summary>A message from the page (its document.title)</summary>
        public class Message
        {
            public MessageKind Kind;
            public string SearchText;          // Search
            public double Lat, Lon;            // Position
            public double? Terrain;            // Position with the terrain height
        }

        /// <summary>Reads a document.title the page set; Kind None for any other title</summary>
        public static Message Parse(string title)
        {
            var t = title ?? "";
            if (t == "geobim-ok") return new Message { Kind = MessageKind.Ok };
            if (t == "geobim-cancel") return new Message { Kind = MessageKind.Cancel };
            if (t.StartsWith("geobim-search:", StringComparison.Ordinal))
            {
                var rest = t.Substring(14);
                int k = rest.IndexOf(':');
                return new Message { Kind = MessageKind.Search, SearchText = k >= 0 ? rest.Substring(k + 1) : rest };
            }
            if (!t.StartsWith("geobim:", StringComparison.Ordinal)) return new Message();
            var parts = t.Substring(7).Split(',');
            if ((parts.Length == 2 || parts.Length == 3) &&
                double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double lat) &&
                double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double lon))
            {
                double? h = parts.Length == 3 && double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double hv)
                    ? hv : (double?)null;
                return new Message { Kind = MessageKind.Position, Lat = lat, Lon = lon, Terrain = h };
            }
            return new Message();
        }

        /// <summary>
        /// Applies a position message to the current pick: a click starts a new pick; a terrain height counts
        /// only for the position it was read for (it arrives after the click). Returns the pick, or the old one.
        /// </summary>
        public static Pick Apply(Pick current, Message m)
        {
            if (m == null || m.Kind != MessageKind.Position) return current;
            if (m.Terrain == null) return new Pick { Lat = m.Lat, Lon = m.Lon };
            if (current == null || current.Lat != m.Lat || current.Lon != m.Lon) return current;
            current.Terrain = m.Terrain;
            return current;
        }

        /// <summary>The status line under the map for a pick</summary>
        public static string Describe(Pick p) =>
            string.Format(CultureInfo.InvariantCulture, "{0:0.000000}° N, {1:0.000000}° E", p.Lat, p.Lon)
            + (p.Terrain != null ? string.Format(CultureInfo.InvariantCulture, " — terrain {0:0.0} m (Mapterhorn)", p.Terrain) : "");

        /// <summary>Runs a search for the page (call it off the UI thread) and returns the script to run in the page:
        /// showHits({hits, note, osm}) or showHits({error})</summary>
        public static async Task<string> SearchScript(string text) =>
            "showHits(" + await SearchJson(text).ConfigureAwait(false) + ")";

        /// <summary>The search's answer as JSON for showHits: {hits, note, osm} or {error}</summary>
        public static async Task<string> SearchJson(string text)
        {
            try
            {
                var res = await Places.Search(text).ConfigureAwait(false);
                var hits = res.Hits.Select(h => new { label = h.Label, source = h.Source, lat = h.Lat, lon = h.Lon }).ToList();
                return JsonSerializer.Serialize(new { hits, note = res.Note, osm = Nominatim.Attribution });
            }
            catch (Exception ex)
            {
                return JsonSerializer.Serialize(new { error = "search failed: " + ((ex as AggregateException)?.InnerException?.Message ?? ex.Message) });
            }
        }

        static string Num(double v) => v.ToString("0.########", CultureInfo.InvariantCulture);

        /// <summary>The page for these options</summary>
        public static string Html(Options o)
        {
            var cfg = new StringBuilder("{");
            cfg.Append("pick:").Append(o.Pick ? "true" : "false");
            cfg.Append(",swiss:").Append(o.Swiss ? "true" : "false");
            cfg.Append(",lat:").Append(o.Lat.HasValue ? Num(o.Lat.Value) : "null");
            cfg.Append(",lon:").Append(o.Lon.HasValue ? Num(o.Lon.Value) : "null");
            cfg.Append(",outline:").Append(o.Outline == null ? "null" : "[" + string.Join(",", o.Outline.Select(p => $"[{Num(p.East)},{Num(p.North)}]")) + "]");
            cfg.Append(",outlineLatLon:").Append(o.OutlineLatLon == null ? "null" : "[" + string.Join(",", o.OutlineLatLon.Select(p => $"[{Num(p.Lat)},{Num(p.Lon)}]")) + "]");
            // browser mode only, so the WebView page's settings stay as they were
            if (o.Post != null) cfg.Append(",post:").Append(JsonSerializer.Serialize(o.Post));
            if (o.Host != null) cfg.Append(",host:").Append(JsonSerializer.Serialize(o.Host));
            cfg.Append("}");
            return Page.Replace("/*CFG*/null", cfg.ToString());
        }

        const string Page = @"<!doctype html>
<html><head><meta charset=""utf-8""><title>geoBIM.app map</title>
<link rel=""stylesheet"" href=""https://unpkg.com/leaflet@1.9.4/dist/leaflet.css"" integrity=""sha256-p4NxAoJBhIIN+hmNHrzRCf9tD/miZyoHS5obTRR9BMY="" crossorigin="""">
<script src=""https://unpkg.com/leaflet@1.9.4/dist/leaflet.js"" integrity=""sha256-20nQCchB9co0qIjJZRGuk2/Z9VM+kNiyxNV1lvTlZBo="" crossorigin=""""></script>
<style>
html,body,#map{height:100%;margin:0;font:13px system-ui,sans-serif}
#bar{position:absolute;top:10px;left:56px;z-index:1000;width:380px}
#row{display:flex;gap:4px}
#q{flex:1;box-sizing:border-box;padding:7px 9px;border:1px solid #aaa;border-radius:4px;font:inherit}
#go{padding:0 12px;border:1px solid #aaa;border-radius:4px;background:#fff;font:inherit;cursor:pointer}
#hits .src{color:#777;font-size:11px;margin-left:6px}
#hits .note{color:#777;font-size:11px;cursor:default}
#hits{background:#fff;border-radius:4px;box-shadow:0 2px 6px rgba(0,0,0,.3);max-height:300px;overflow:auto}
#hits div{padding:6px 9px;cursor:pointer;border-top:1px solid #eee}
#hits div:hover{background:#eef6ff}
.leaflet-container{cursor:crosshair}
#done{position:absolute;bottom:28px;left:50%;transform:translateX(-50%);z-index:1000;display:flex;gap:8px;align-items:center;background:#fff;padding:8px 10px;border-radius:4px;box-shadow:0 2px 6px rgba(0,0,0,.3)}
#done button{padding:5px 14px;border:1px solid #aaa;border-radius:4px;background:#fff;font:inherit;cursor:pointer}
#done button:disabled{opacity:.5;cursor:default}
#bye{padding:2em;font:16px system-ui,sans-serif}
.leaflet-image-layer.naip{animation:naipin .35s ease-out}
@keyframes naipin{from{opacity:0}to{opacity:1}}
</style></head><body>
<div id=""map""></div>
<div id=""bar""><div id=""row""><input id=""q"" placeholder=""Search a place or address""><button id=""go"" title=""Search"">Search</button></div><div id=""hits""></div></div>
<script>
var cfg = /*CFG*/null;
// Messages to the plugin: in the user's browser (cfg.post, served by the plugin on 127.0.0.1) a POST, whose
// promise the caller may use; in the plugin's own WebView document.title, which the plugin watches
function send(msg) {
  if (!cfg.post) { document.title = msg; return null; }
  return fetch(cfg.post, {method: 'POST', body: msg, headers: {'Content-Type': 'text/plain;charset=utf-8'}});
}
function swiss(layer, ext, maxNative) {
  return L.tileLayer('https://wmts.geo.admin.ch/1.0.0/' + layer + '/default/current/3857/{z}/{x}/{y}.' + ext,
    {maxZoom: 21, maxNativeZoom: maxNative, attribution: '&copy; swisstopo'});
}
var lk = swiss('ch.swisstopo.pixelkarte-farbe', 'jpeg', 18), img = swiss('ch.swisstopo.swissimage', 'jpeg', 20);
// BKG's TopPlusOpen has data down to zoom 18 in Germany, Austria and Switzerland, 16 in the rest of Europe and 13
// elsewhere; deeper tiles are transparent. Three copies on top of each other let the deepest one with data show
// through, so the map never turns white when zoomed in.
function topplus() {
  return [[13, 0], [16, 14], [18, 17]].map(function (z, i) {
    return L.tileLayer('https://sgx.geodatenzentrum.de/wmts_topplus_open/tile/1.0.0/web/default/WEBMERCATOR/{z}/{y}/{x}.png',
      {maxZoom: 21, maxNativeZoom: z[0], minZoom: z[1], zIndex: i + 1, attribution: '&copy; BKG (dl-de/by-2-0)'});
  });
}
var topo = L.layerGroup(topplus());
// USGS aerial images (public domain): the world down to zoom 8, the USA down to zoom 16. Where it has none, its server
// answers 404 and TopPlusOpen shows through, but along the edge of its images (borders, lakes, sea) it paints white:
// whole white tiles near the USA at zoom 9-12, white parts of tiles elsewhere. The page makes that white transparent
// (the server allows CORS, so it can read the pixels): a tile at least a tenth pure white loses its white.
var usgs = L.tileLayer('https://basemap.nationalmap.gov/arcgis/rest/services/USGSImageryOnly/MapServer/tile/{z}/{y}/{x}',
  {maxZoom: 21, maxNativeZoom: 16, zIndex: 4, crossOrigin: true, attribution: 'Imagery: USGS The National Map'});
var probe = document.createElement('canvas').getContext('2d', {willReadFrequently: true});
usgs.on('tileload', function (e) {
  var t = e.tile;
  if (t.getAttribute('data-checked')) return;   // the cleaned copy loading
  t.setAttribute('data-checked', '1');
  try {
    var w = t.naturalWidth, h = t.naturalHeight;
    probe.canvas.width = w; probe.canvas.height = h;
    probe.drawImage(t, 0, 0);
    var px = probe.getImageData(0, 0, w, h), d = px.data, white = 0, i;
    for (i = 0; i < d.length; i += 4) if (d[i] === 255 && d[i + 1] === 255 && d[i + 2] === 255) white++;
    if (white === w * h) { t.style.visibility = 'hidden'; return; }
    if (white < w * h / 10) return;
    for (i = 0; i < d.length; i += 4) if (d[i] >= 250 && d[i + 1] >= 250 && d[i + 2] >= 250) d[i + 3] = 0;
    probe.putImageData(px, 0, 0);
    t.src = probe.canvas.toDataURL();
  } catch (err) { /* pixels not readable: keep the tile */ }
});
var usa = L.layerGroup(topplus().concat([usgs]));
function inUSA(lat, lon) {
  return (lat >= 24.4 && lat <= 49.4 && lon >= -125 && lon <= -66.9) ||   // contiguous states
    (lat >= 51 && lat <= 71.5 && lon >= -180 && lon <= -129.9) ||         // Alaska
    (lat >= 18.9 && lat <= 22.3 && lon >= -160.3 && lon <= -154.8);       // Hawaii
}
function baseAt(lat, lon) { return inUSA(lat, lon) ? usa : topo; }
// the deepest zoom with data there (roughly, by boxes); the map opens at most two levels deeper
function detailZoom(lat, lon) {
  if (lat >= 45.8 && lat <= 55.1 && lon >= 5.8 && lon <= 17.2) return 18;                    // Germany, Austria, Switzerland
  if (inUSA(lat, lon) || (lat >= 34 && lat <= 72 && lon >= -25 && lon <= 45)) return 16;     // USGS; TopPlusOpen in Europe
  return 13;
}
// fixed zoom limits: without them Leaflet takes the limits from the layers and, while a layer group with minZoom
// layers is added, starts a zoom that lands after a following setView and pulls the map back to where it was
var map = L.map('map', {minZoom: 0, maxZoom: 21});
L.control.layers({'swisstopo map': lk, 'swisstopo aerial': img, 'TopPlusOpen (BKG)': topo, 'USGS aerial (USA)': usa}).addTo(map);
L.control.scale({imperial: false}).addTo(map);
// Sharper aerial images in the USA: NAIP (USDA, public domain, 0.3-0.6 m) from the USGS image server. It renders on
// request (2-10 s for a window), so from zoom 17 on the page asks for one image of the view after each move and lays
// it over the USGS tiles when it has arrived; outside its images it is transparent (jpgpng).
map.createPane('naip').style.zIndex = 250;
var naip = null, naipSeq = 0, naipCredit = false;
function updateNaip() {
  var seq = ++naipSeq, c = map.getCenter();
  if (!map.hasLayer(usa) || map.getZoom() < 17 || !inUSA(c.lat, c.lng)) {
    if (naip) { map.removeLayer(naip); naip = null; }
    return;
  }
  var b = map.getBounds(), sz = map.getSize(), r = Math.min(2, window.devicePixelRatio || 1);
  var sw = L.CRS.EPSG3857.project(b.getSouthWest()), ne = L.CRS.EPSG3857.project(b.getNorthEast());
  var url = 'https://imagery.nationalmap.gov/arcgis/rest/services/USGSNAIPPlus/ImageServer/exportImage?f=image&format=jpgpng'
    + '&bboxSR=3857&imageSR=3857&bbox=' + [sw.x, sw.y, ne.x, ne.y].map(function (v) { return v.toFixed(2); }).join(',')
    + '&size=' + Math.round(sz.x * r) + ',' + Math.round(sz.y * r);
  var pre = new Image();
  pre.onload = function () {
    if (seq !== naipSeq) return;   // the view moved on meanwhile
    var old = naip;
    naip = L.imageOverlay(url, b, {pane: 'naip', interactive: false, className: 'naip'}).addTo(map);
    if (old) map.removeLayer(old);
    if (!naipCredit) { map.attributionControl.addAttribution('Imagery: USDA NAIP'); naipCredit = true; }
  };
  pre.src = url;
}
map.on('moveend', updateNaip);
map.on('baselayerchange', updateNaip);
var marker = null, outline = null;
function drawOutline(pts) {
  if (!pts) return;
  if (outline) outline.setLatLngs(pts);
  else outline = L.polygon(pts, {color: '#FF8A00', weight: 2, fillOpacity: 0.15, interactive: false}).addTo(map);
}
// Terrain height (m above sea level) from Mapterhorn's Terrarium tiles, the deepest zoom that has the
// point (404 = no tile at that zoom); undefined when a newer pick came meanwhile, null without data
var terrainSeq = 0, terrainCredit = false;
function terrainAt(lat, lon) {
  var seq = ++terrainSeq;
  function tryZoom(z) {
    if (z < 0) return Promise.resolve(null);
    var n = Math.pow(2, z), s = Math.sin(lat * Math.PI / 180);
    var x = (lon + 180) / 360 * n, y = (0.5 - Math.log((1 + s) / (1 - s)) / (4 * Math.PI)) * n;
    var tx = Math.floor(x), ty = Math.floor(y);
    return fetch('https://tiles.mapterhorn.com/' + z + '/' + tx + '/' + ty + '.webp')
      .then(function (r) {
        if (r.status === 404) return null;
        if (!r.ok) throw new Error('HTTP ' + r.status);
        return r.blob();
      })
      .then(function (blob) {
        if (!blob) return tryZoom(z - 1);
        return createImageBitmap(blob, {colorSpaceConversion: 'none', premultiplyAlpha: 'none'}).then(function (img) {
          var c = document.createElement('canvas');
          c.width = img.width; c.height = img.height;
          var ctx = c.getContext('2d', {willReadFrequently: true});
          ctx.drawImage(img, 0, 0);
          // bilinear between pixel centres, Terrarium: R·256 + G + B/256 − 32768
          var px = (x - tx) * img.width - 0.5, py = (y - ty) * img.height - 0.5;
          var x0 = Math.max(0, Math.min(img.width - 2, Math.floor(px))), y0 = Math.max(0, Math.min(img.height - 2, Math.floor(py)));
          var fx = Math.max(0, Math.min(1, px - x0)), fy = Math.max(0, Math.min(1, py - y0));
          var d = ctx.getImageData(x0, y0, 2, 2).data;
          function h(i) { return d[i] * 256 + d[i + 1] + d[i + 2] / 256 - 32768; }
          return h(0) * (1 - fx) * (1 - fy) + h(4) * fx * (1 - fy) + h(8) * (1 - fx) * fy + h(12) * fx * fy;
        });
      });
  }
  return tryZoom(17).then(function (h) { return seq === terrainSeq ? h : undefined; });
}
function place(lat, lon, report) {
  if (marker) marker.setLatLng([lat, lon]); else marker = L.marker([lat, lon], {interactive: false}).addTo(map);
  if (cfg.outline) {
    var k = Math.cos(lat * Math.PI / 180);
    drawOutline(cfg.outline.map(function (p) { return [lat + p[1] / 111320, lon + p[0] / (111320 * k)]; }));
  }
  if (report) {
    var ll = lat.toFixed(8) + ',' + lon.toFixed(8);
    send('geobim:' + ll);
    status(lat, lon, null);
    terrainAt(lat, lon).then(function (h) {
      if (h === undefined || h === null || !isFinite(h)) return;
      if (!terrainCredit) {
        map.attributionControl.addAttribution('Terrain &copy; <a href=""https://mapterhorn.com/attribution"">Mapterhorn</a>');
        terrainCredit = true;
      }
      send('geobim:' + ll + ',' + h.toFixed(2));
      status(lat, lon, h);
    }).catch(function () { /* no height: the command asks for it */ });
  }
}
if (cfg.outlineLatLon) drawOutline(cfg.outlineLatLon);
if (cfg.lat !== null) place(cfg.lat, cfg.lon, false);
// show the outline and the marker together
var view = outline ? outline.getBounds() : null;
if (view && marker) view.extend(marker.getLatLng());
var at = view ? view.getCenter() : marker ? marker.getLatLng() : null;
if (view) map.fitBounds(view, {maxZoom: Math.min(19, detailZoom(at.lat, at.lng) + 2), padding: [60, 60]});
else if (marker) map.setView(at, Math.min(17, detailZoom(at.lat, at.lng) + 2));
else map.setView(cfg.swiss ? [46.8, 8.2] : [48.5, 9.5], cfg.swiss ? 8 : 6);
var c0 = map.getCenter();
useLayer(cfg.swiss ? lk : baseAt(c0.lat, c0.lng));
updateNaip();
if (cfg.pick) map.on('click', function (e) { place(e.latlng.lat, e.latlng.lng, true); });
// swisstopo's tiles cover Switzerland only: outside it, take BKG's map (USGS's aerial images in the USA)
function inSwiss(lat, lon) { return lat >= 45.8 && lat <= 47.85 && lon >= 5.9 && lon <= 10.55; }
function useLayer(layer) {
  [lk, img, topo, usa].forEach(function (l) { if (l !== layer && map.hasLayer(l)) map.removeLayer(l); });
  if (!map.hasLayer(layer)) map.addLayer(layer);
}
map.on('moveend', function () {
  var c = map.getCenter();
  if (!inSwiss(c.lat, c.lng) && (map.hasLayer(lk) || map.hasLayer(img))) useLayer(baseAt(c.lat, c.lng));
});
var q = document.getElementById('q'), hits = document.getElementById('hits'), searches = 0;
function note(text) { var d = document.createElement('div'); d.className = 'note'; d.textContent = text; hits.appendChild(d); }
// the plugin runs the search (swisstopo in Switzerland, OpenStreetMap elsewhere) and calls showHits
function search() {
  var text = q.value.trim();
  if (!text) return;
  hits.innerHTML = '';
  note('searching ...');
  var answer = send('geobim-search:' + (++searches) + ':' + text);
  if (answer) answer.then(function (r) { if (!r.ok) throw new Error('HTTP ' + r.status); return r.json(); })
    .then(showHits).catch(function (e) { showHits({error: 'search failed: ' + e.message}); });
}
function showHits(r) {
  hits.innerHTML = '';
  if (r.error) { note(r.error); return; }
  var osm = false;
  r.hits.forEach(function (h) {
    var d = document.createElement('div'), s = document.createElement('span');
    d.textContent = h.label;
    s.className = 'src';
    s.textContent = h.source;
    d.appendChild(s);
    if (h.source !== 'swisstopo') osm = true;
    d.onclick = function () {
      hits.innerHTML = '';
      var swiss = inSwiss(h.lat, h.lon);
      if (swiss && (map.hasLayer(topo) || map.hasLayer(usa))) useLayer(lk);
      if (!swiss) useLayer(baseAt(h.lat, h.lon));
      map.setView([h.lat, h.lon], Math.min(18, detailZoom(h.lat, h.lon) + 2));
      if (cfg.pick) place(h.lat, h.lon, true);
    };
    hits.appendChild(d);
  });
  if (!r.hits.length) note('nothing found (swisstopo in Switzerland, OpenStreetMap elsewhere)');
  if (r.note) note(r.note);
  if (osm) note('Places outside Switzerland: ' + r.osm);
}
// Browser mode: OK and Cancel in the page (the plugin's own window has them otherwise)
var okButton = null, statusLine = null;
function status(lat, lon, h) {
  if (!statusLine) return;
  statusLine.textContent = lat.toFixed(6) + '\u00b0 N, ' + lon.toFixed(6) + '\u00b0 E'
    + (h !== null ? ' \u2014 terrain ' + h.toFixed(1) + ' m (Mapterhorn)' : '');
  okButton.disabled = false;
}
function finish(msg) {
  var host = cfg.host || 'the application';
  function bye(text) { document.body.innerHTML = '<p id=""bye""></p>'; document.getElementById('bye').textContent = text; }
  send(msg).then(function (r) {
    if (!r.ok) throw new Error('HTTP ' + r.status);
    bye((msg === 'geobim-ok' ? 'Position sent to ' : 'Back to ') + host + '. You can close this tab.');
  }).catch(function () { bye(host + ' is not waiting for this map any more. You can close this tab.'); });
}
if (cfg.post) {
  var panel = document.createElement('div');
  panel.id = 'done';
  statusLine = document.createElement('span');
  statusLine.textContent = cfg.pick ? 'Click the point on the map, or search a place or address.' : 'Orange: the model\u2019s outline.';
  okButton = document.createElement('button');
  okButton.textContent = cfg.pick ? 'OK' : 'Close';
  okButton.disabled = cfg.pick;
  okButton.onclick = function () { finish(cfg.pick ? 'geobim-ok' : 'geobim-cancel'); };
  panel.appendChild(statusLine);
  panel.appendChild(okButton);
  if (cfg.pick) {
    var cancelButton = document.createElement('button');
    cancelButton.textContent = 'Cancel';
    cancelButton.onclick = function () { finish('geobim-cancel'); };
    panel.appendChild(cancelButton);
  }
  document.body.appendChild(panel);
}
q.addEventListener('keydown', function (ev) { if (ev.key === 'Enter') search(); });
document.getElementById('go').addEventListener('click', search);
</script></body></html>";
    }
}
