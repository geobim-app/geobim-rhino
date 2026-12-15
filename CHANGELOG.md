# Changelog

All notable changes to geoBIM.app for Rhino are documented in this file.
Format based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [Unreleased]

## [0.4.0] — 2026-12-15

### Added

- **Settings dialog** (`GeoBIMSettings`, toolbar **Settings**), the same as geoBIM.app for Revit's: server as
  Live / Beta / Other server, the plugin token for that server (hidden field; empty keeps the stored one), its
  connection test, Cesium ion, EPSG and UTM default, in light or dark as Rhino is. `-GeoBIMSettings` keeps the
  command-line options for scripts.
- **Upload dialogs** (`GeoBIMUpload`, `GeoBIMUploadIon`), as in geoBIM.app for Revit: the objects are chosen as
  before, then a dialog asks the name, IFC or GLB, replace or new model (geoBIM.app) or the asset name, the Cesium
  ion account (sign in there) and the geoid undulation N with the resulting ellipsoidal height (Cesium ion), and
  shows where the model lies, with a warning when a format cannot be placed. The upload then runs in a window
  beside Rhino with its steps (exported, sent with progress, converted or tiled, opened), the server's notes and
  *Open in geoBIM.app* / *Open in Cesium ion*; closing it while sending cancels the upload. A units warning, a
  missing token or position are asked in the same look. The `-` commands keep the command line for scripts.
- **Location dialog** (`GeoBIMLocation`), as in geoBIM.app for Revit: the point of the model (model origin or
  picked), its position (typed, or picked on the map with place and address search), height, map north (also drawn
  in the model) and the coordinate system, with a preview of the coordinate system, the point, the model origin and
  Rhino's Location before anything is written; afterwards a window shows what was stored, with *Show on map*. The
  footer has *Show on map* and *Remove the map origin*. The map window's bottom bar is in the dialogs' look and
  shows what was picked. `-GeoBIMLocation` keeps the command-line prompts (with the address search there) for
  scripts.
- **Dialog look shared with the Revit plugin**: `UI/Theme.cs` draws Revit's cards, fields, choice cards, callouts,
  buttons and progress in Eto (so also on the Mac); the colours come from the core's `UiPalette`, which Revit's
  theme now uses too. The header icons are drawn from the toolbar's SVGs (`tools/make_icons.py`,
  `Resources/icons/`). `tests/ui_preview` renders the dialogs to PNG without Rhino.
- **Cesium ion sign-in** (`IonAccess.cs`, shared core; Revit's sign-in now uses it), as in Revit: Settings and the
  upload dialog have *Sign in…*, which opens Cesium ion in the browser for the plugin's own OAuth client
  "geoBIM.app (Rhino)" (client id 2562); no access token to create and paste any more. The sign-in renews itself;
  Settings shows until when, and *Sign out* forgets it. An access token stored by an earlier version keeps working
  until you sign in, which replaces it. `-GeoBIMSettings` keeps the `IonToken` option for scripts.

- **Map page in the user's browser** (`MapBrowser.cs`, shared core; for the Revit plugin): the same page, served
  on `127.0.0.1` with a random secret path, posts its messages to the plugin instead of setting the window title,
  and gets its own OK and Cancel. In Rhino's map window nothing changes. `tests/map_check` checks it.

- **More IFC classes** (`IfcWriter.cs`): user text `IfcClass` (or a layer name) can now also give `IfcDoor`,
  `IfcWindow`, `IfcTransportElement`, `IfcBuildingElementPart`, `IfcDuctSegment`, `IfcPipeSegment`,
  `IfcCableCarrierSegment`, `IfcAirTerminal`, `IfcLightFixture` and `IfcSanitaryTerminal`; before, these became
  proxies.
- **IFC writer for the Revit plugin** (`IfcWriter.cs`, shared core): optional building and storeys (elements
  contained in their storey, which the geobim-tiler turns into `levels.json`), IFC `Tag`, any number of named
  property sets, and materials (`IfcMaterial`, layer sets with thickness and category; equal materials share one
  definition). The Rhino plugin does not use them yet: its IFC stays as it was. `tests/ifc_check` checks both
  (golden file for the Rhino output, IfcOpenShell validation including where rules).

### Fixed

- **Build with the .NET 10 SDK** (`ModelExport.cs`): C# 14 binds `array.Reverse()` to the in-place span method,
  which returns nothing, so the plugin did not compile; the layer path is now reversed with LINQ as before.
- **Toolbar after an update**: the Package Manager installs each version into its own folder, where Rhino did not
  reopen the toolbar, and the plugin opened it only once ever. It now opens it again when it was loaded from another
  place than last time (and closes the earlier version's toolbar file); a toolbar you closed stays closed.
- **IFC owner history** (`IfcWriter.cs`): `ChangeAction` is now `NOCHANGE`. `ADDED` without a `LastModifiedDate`
  broke the IFC 4 where rule `IfcOwnerHistory.CorrectChangeAction`, which strict validators report.

### Changed

- **Toolbar**: the Cesium ion button's right click is now **Cesium ion account** and opens Settings (it asked for
  the token on the command line).

- **Shared core for the Rhino and Revit plugins** (`src/GeoBim.Core/`): the code without Rhino types (projections,
  geoid, place search, map page, IFC and GLB writers, geoBIM.app and Cesium ion clients) moved into its own folder,
  namespace `GeoBim.Core`, which `GeoBim.Core.props` compiles into the `.rhp` as before (still one file, no new
  dependency). The map window's page moved from `MapPicker.cs` to `MapPage.cs`; `MapPicker.cs` keeps the Eto window.
  The User-Agents (`geobim-rhino/…`, `geoBIM.app-Rhino/…`) and the IFC header are unchanged. No change for users.

## [0.3.1] — 2026-11-21

### Fixed

- **Map window outside Germany, Austria and Switzerland** (`MapPicker.cs`): zoomed in, the map turned white,
  because BKG's TopPlusOpen has data down to zoom 18 only there (16 in the rest of Europe, 13 elsewhere) and
  transparent tiles beyond. The page now stacks three TopPlusOpen layers so the deepest one with data shows
  through, and opens at most two levels deeper than the data there (a model in Chicago or Tokyo opened on an
  empty map).
- **Map window search jumped back** (`MapPicker.cs`): picking a hit in the USA from the start view over Europe
  set the marker in the USA but left the map over Germany. Adding the new layers made Leaflet start a zoom of its
  own that landed after the jump; the map now has fixed zoom limits.

### Added

- **USGS aerial images in the USA** (`MapPicker.cs`): the map window's layer *USGS aerial (USA)*, The National
  Map's imagery (public domain, down to zoom 16, about 1.8 m per pixel), taken automatically for a position or a
  search hit in the USA. Where the images end (Canada, Mexico, open water) the server paints white; the page makes
  that white transparent so TopPlusOpen shows there. From zoom 17 on, a NAIP image of the view (USDA, public
  domain, 0.3–0.6 m) from the USGS image server is laid over the tiles once it has arrived (2–10 s), so a point
  can be picked on a sharp image instead of the 4x enlarged zoom-16 tiles. Picking a point in the USA was not possible to better than about 20 m before.

## [0.3.0] — 2026-11-20

### Added

- **Map origin for local coordinates** (`MapOrigin.cs`, `ModelExport.cs`, `Commands.cs`): the document
  stores E0, N0, H0 and an optional rotation (`doc.Strings` `geobim/mapOrigin`, set with `GeoBIMLocation`). The IFC export then writes `IfcMapConversion` from them (Eastings/Northings/
  OrthogonalHeight, XAxisAbscissa/Ordinate) and leaves the local geometry as it is. A model no longer
  needs a second copy shifted to real map coordinates. Geometry that already lies in map coordinates
  ignores the map origin; GLB is still placed by the EarthAnchorPoint. `GeoBIMSettings` shows the
  document's map origin. Idea from EarthLink (github.com/J1mmywzh/EarthLink, MIT): the placement is
  data kept with the document, the geometry never moves.
- **One position for every export: `GeoBIMLocation`** (`GeoLocation.cs`, `GeoProj.cs`, `GeoAdmin.cs`,
  `MapPicker.cs`, `Commands.cs`): one command says where the model lies. Pick a point of the model (Enter = origin)
  and give its position as map coordinates, latitude/longitude (as Google Maps or map.geo.admin.ch copy them, also
  degrees/minutes/seconds), a place or address (swisstopo search in Switzerland, OpenStreetMap's Nominatim
  elsewhere, asked in parallel; hits show their source; Nominatim used as its usage policy asks: the plugin's
  User-Agent, one request per second, no search while typing, cached, credited, and switchable without an update
  through `https://viewer.geobim.app/plugin/rhino.json`) or a click on a map window
  (swisstopo map and aerial images, BKG TopPlusOpen, taken automatically outside Switzerland and at the start when
  the model has no position yet; the model's outline follows the marker; its search box runs through the
  plugin; after a click it reads the terrain height from Mapterhorn); then the height
  (`Terrain`: swisstopo's terrain height after a search or map click) and map north (`TwoPoints`). It stores the
  map origin and the coordinate system and sets Rhino's Location to the same place, with true north from the
  meridian convergence. `Show` displays the model's outline on the map. Replaces `GeoBIMMapOrigin` (never
  released). The plugin converts LV95 (Swiss oblique Mercator, CH1903+ → WGS84 as EPSG:1676) and UTM (ETRS89/WGS84,
  Krüger series) itself; `tests/geo_check` checks it against pyproj (below 0.2 mm, convergence to 0.00001°)
  and the parsing of swisstopo's and Nominatim's answers (`dotnet run online` also asks both services once).
  Reference: `docs/GeoBIMLocation.md` (prompts, input formats, coordinate system, height, north, stored values,
  scripting, messages, accuracy, network).
  - **GLB and Cesium ion follow the map position**: they take latitude/longitude and true north from the map
    origin, or from the map coordinates of models drawn in LV95/UTM (base point: the model centre rounded to
    metres), and fall back to Rhino's Location only for other systems. Models in map coordinates can now be
    uploaded as GLB and to Cesium ion without setting a Location. Exports warn when Rhino's Location and the map
    origin are more than 0.5 m or 0.05° apart.
- **Test cases** `lv95`, `origin`, `origin_rot` in `tests/make_test_models.py` and
  `tests/check_exports.py`, which validates all test IFCs with IfcOpenShell and compares the absolute
  coordinates of the map-origin cases with the model in real LV95 coordinates.
- **`CLAUDE.md`**: build and test commands, source map, where settings live, code rules and rules for
  operating Rhino for someone (after EarthLink's agent guide).
- **Cesium ion upload** (`IonClient.cs`, `AwsSigV4.cs`, `Commands.cs`, `ModelExport.cs`): new command
  `GeoBIMUploadIon` creates a 3D Tiles asset (`sourceType` `BIM_CAD`, as lab.geobim.app's
  `uploadToIon`), uploads the IFC to ion's S3 location (own AWS Signature V4, no AWS SDK), completes
  the upload and follows the tiling until the asset is ready. The IFC is written in east/north/up
  metres around the model's position (true north turned to +Y, no heading needed); the origin goes
  to its lon/lat at the height above sea level plus the geoid undulation N.
  `GeoBIMSettings` gains `IonToken` and `IonTest`. `tests/sigv4_check` checks the signature against
  AWS's published S3 examples (`dotnet run`, both pass); `tests/make_test_models.py` writes the ion
  IFCs of the EarthAnchorPoint, `GeoBIMLocation` and LV95 cases (`Upload=No`), one with N from the geoid
  model, and `check_exports.py` checks them.
  - **Write permission**: `IonTest` checks it without creating anything (an empty `POST /v1/assets`).
    Ion answers writes of a token without `assets:write` with `404 ResourceNotFound`
    (`/v1/assets?assetRegion=us-east-1`), not 403 — seen on 2026-11-19 with a read-only token; upload
    errors of that kind say that the token lacks `assets:write`.
  - **S3 region from ion**: ion sends the account's storage region with the upload location
    (`region`, e.g. `eu-west-1` with bucket `cesiumion-assets-production-eu-west-1`) and the upload is
    signed for it. If S3 names another region anyway, the upload is retried once there.
  - **Geoid undulation from the plugin** (`Geoid.cs`, `tools/make_geoid.py`): N comes from the models
    the geobim-tiler uses, GCG2016 in Germany and EGM2008 elsewhere, embedded as grids (GCG2016 every
    4th node of PROJ-data's grid, as geoBIM.app's viewer; EGM2008 every 5' over Europe and every 1°
    worldwide; 330 KB). `tests/geo_check` compares them with PROJ's full grids: within 2.5 cm at the
    test points in Europe (GCG2016 within 4 mm). The question for `GeoidN` is gone; the option sets a
    document's own value, 0 goes back to the model, and the command prints N with its source.
  - Checked end-to-end on 2026-11-19: Taminabrücke uploaded to Cesium ion (EU account), tiled with
    the BIM/CAD tiler in about 4 minutes; tileset transform exactly at the Location, bridge centre
    0.13 m / 0.08 m from the LV95 position computed with pyproj.
- **Toolbar in Rhino 8 style** (`tools/make_icons.py`, `tools/make_rui.py`, `tools/icons/`): five buttons,
  each with a left and a right click as in Rhino's own toolbars — **geoBIM.app** (upload / open in the
  browser), **Cesium ion** (upload / ion token), **Export** (IFC / GLB), **Location**
  (`GeoBIMLocation` / show the position on the map), **Settings** (settings / test both connections). The icons are drawn by
  `make_icons.py` like Rhino's: filled shapes with a dark outline — the geoBIM logo, the Earth, an IFC
  page, a map pin on a construction grid with the red and green axes, a gear — with an orange badge for
  upload and a green one for export. They are embedded in the `.rui` as SVG for light and dark mode, so
  they stay sharp at every size; Rhino 8 reads them only as real XML inside `<icon><light>`/`<dark>`
  (escaped text and CDATA gave text-only buttons, checked in Rhino 8 on 2026-11-20). PNG strips remain
  as fallback; button GUIDs stay derived from fixed names, so Rhino keeps treating it as the same toolbar.
- **Package for the Rhino Package Manager** (`tools/make_yak.py`, `tools/yak/`): builds the plugin and
  writes `dist/geobim-<version>-rh8_0-win.yak` (Windows, Rhino 8) with the `.rhp`, `.rui`, icon,
  licence and manifest. It never pushes.
- **GLB upload** (`GlbWriter.cs`, `Commands.cs`, `GeoBimClient.cs`, `ModelExport.cs`): `GeoBIMUpload`
  has *Format = IFC/GLB* (remembered per document; IFC and GLB are separate models with their own
  replace link). GLB is written by the plugin (binary glTF 2.0, Y-up, one node per object, vertex
  normals, user text as `extras`) with the render material in physically based form — polished steel
  stays a mirror in geoBIM.app. Placement from the EarthAnchorPoint (lon/lat, height above sea level
  with `height_datum=orthometric`, model north as heading); needs geoBIM.app's GLB upload
  (`api/pointcloud-upload.php`, beta). New command `GeoBIMExportGlb`. `GeoBIMOpen` opens the model of
  the format used last. Tested in Rhino 8 with `examples/upload_knot_glb.py`: GLB checked with
  trimesh (PBR metallic 1 / roughness 0.05, normals, bounds), uploaded to beta, placed at Cloud Gate
  (41.882684, −87.623328, 180 m above sea level → 145.99 m ellipsoidal).

### Changed

- **One plugin token per server** (`GeoBimPlugin.cs`, `Commands.cs`): a token works only on the site that created
  it, so Live, Beta and a custom server each keep their own (`token|<server>`); switching needs no new input, and
  a server without a token says so. The single token of earlier versions becomes the token of the server set when
  0.3.0 first runs.
- **Height in `GeoBIMLocation`** (moving a Swiss test model to Bavaria kept 668 m, about 266 m above the ground
  there, and picking the spot again on the map and pressing Enter kept it again): after a map click or a search the
  default is the terrain height (swisstopo in Switzerland, Mapterhorn after a map click elsewhere), with a note
  when the point had another height; models whose z values are heights above sea level keep them. Without a
  terrain height the current height is proposed only while the point stays within 1 km, else there is no default,
  and a script without a height stops and changes nothing.
- **Empty token dialog**: OK without a token changes nothing and is no error any more (plugin and ion token).
- **Units check before uploads** (`Commands.cs`, `ModelExport.cs`): a selection smaller than 25 cm or larger than
  50 km is almost always drawn in other units than the document has (a 5 m test cube drawn as 5 in a millimetre
  document reached geoBIM.app as 5 mm and could not be seen). `GeoBIMUpload` and `GeoBIMUploadIon` then warn
  and ask whether to upload anyway (default No); exports and scripts warn only.
- **Tokens can no longer be mixed up**: a Cesium ion token pasted into `GeoBIMSettings → Token` is
  recognised (JWT, `eyJ…`) and stored as the ion token; a `gbp_…` token pasted into `IonToken` is
  refused with a hint. Saving the ion token runs `IonTest` at once.
- **Tokens are entered in a dialog with a hidden field** (interactive `GeoBIMSettings`): Rhino's
  command line echoed pasted tokens into the command history. Scripted `-GeoBIMSettings` still reads
  them from the command line.

### Fixed

- **`GeoBIMToolbar` in Rhino 8** (`GeoBimPlugin.cs`): Rhino 8 turns the toolbar group into a container,
  so `ToolbarFile.GetGroup` returns nothing (`GroupCount` 0) and the command reported "toolbar file not
  found" although the file was open. RhinoCommon has no call to show a container, and Rhino 8's
  `_-ShowToolbar "geoBIM.app"` accepted the name but left a hidden container hidden (8.37). The plugin
  now calls Rhino 8's own internal `ToolBarFileController.ShowToolBar` (Rhino.UI, by reflection), which shows the container or a new floating one; `_-ShowToolbar` stays as
  fallback, Rhino 7's group path as before. Checked in Rhino 8.37 on 2026-11-20 with the container
  hidden.

## [0.2.0] — 2026-11-13

### Added

- **Toolbar** `GeoBimRhino.rui` next to the `.rhp` (Rhino opens it on the plugin's first load; the
  plugin opens it once itself for installs that predate it): Upload, Open, Export IFC, Settings with
  Lucide icons in the brand colour, built by `tools/make_rui.py` in Rhino 8's RUI layout. New command
  `GeoBIMToolbar`.
- **Coordinate systems for Switzerland and Austria** (`CrsDetect.cs`): LV95 is detected automatically
  (EPSG 2056); for Swiss LV03 and the Austrian systems (MGI GK West/Central/East, BMN M28/M31/M34,
  Lambert MGI/ETRS89), whose ranges overlap, the plugin asks once with the plausible candidates and
  remembers the choice in the document. Map coordinates now start at 100 km from the origin in x or y
  (Austrian GK eastings are small). Checked with the geobim-tiler: EPSG 2056 and 31255 placed exactly
  as pyproj computes; Taminabrücke (LV95) uploaded and checked on beta against Mapterhorn terrain (deck ends within 1.2 m).

### Changed

- **Clear messages** when a server does not accept plugin tokens yet (e.g. live before the server
  part is released) or the token belongs to another site.

## [0.1.0] — 2026-11-13

### Added

- **Plugin for Rhino 8** (`net7.0`, RhinoCommon 8.0): commands `GeoBIMUpload`, `GeoBIMExportIfc`,
  `GeoBIMOpen`, `GeoBIMSettings`.
- **IFC 4 writer** without external libraries: one element per Rhino object (blocks resolved per
  component), `IfcTriangulatedFaceSet` from render meshes in metres, colours, `Pset_Rhino`,
  `Pset_RhinoUserText`, layer assignments, IFC class from user text `IfcClass` or the layer name,
  stable GlobalIds from Rhino object ids, non-ASCII names as `\X2\…\X0\`.
- **Automatic georeferencing**: map coordinates → `IfcMapConversion` (EPSG auto-detected:
  UTM with/without zone prefix, Gauss-Krüger), EarthAnchorPoint → `IfcSite` RefLatitude/
  RefLongitude/RefElevation + TrueNorth, otherwise none (placed in geoBIM.app).
- **Upload** with a geoBIM.app plugin token, progress in the status bar, conversion followed in
  the command line, browser opens `?model=<slug>`; re-upload replaces the document's model
  (falls back to a new one if it is gone).
- Tested with Rhino 8.35: the three test models (UTM, EarthAnchorPoint, none) validate with
  IfcOpenShell 0.9 without issues; geobim-tiler 1.9.4 places them via IfcMapConversion
  (50.672970 / 7.202647, matches pyproj), IfcSite (50.6745 / 7.2035, heading 330°) and none;
  upload against a local geoBIM.app server.
