# PlayerNavManager 0.3.3

Private offline WinForms navigation prototype. Installation checks are read-only. Folder preferences are local to your Windows account.

Close the Manager before pulling `Feature-Testing` in GitHub Desktop. Open the repository folder and double-click `PlayerNavManager.exe`. This Windows x64 build uses the installed .NET 11 Desktop Runtime and includes DotRecast. No terminal or build step is needed.

Building from source requires the .NET 11 SDK on Windows and NuGet access on first restore for DotRecast.Recast 2026.3.1.
Run from this repository with `dotnet run --project PlayerNavManager.csproj`.

## Default folders

On Installation, choose OBJ source and PNAV output, then select Save folders.
Use PlayerNav data folder fills the output path from the installation selected above.
Open OBJ / PNAV and Export .pnav use these starting folders immediately.
Clear either field and save to restore the Windows default. Unavailable folders
fall back to the normal file dialog. Preferences live in
`%LOCALAPPDATA%\PlayerNavManager\folders.json` and survive Git pulls.
Export still prompts for a filename. Known zones default to filenames such as `Northern San d'Oria - 231.pnav`.
Batch skips both existing named and numeric exports. To migrate an older file,
open it and export under the suggested name. The named file takes precedence.

## Reopening a zone

Navigation starts in 3D orbit with Relief on. Uncheck 3D orbit for a top-down view.
Opening an OBJ once stores the parsed geometry and baked mesh under
`%LOCALAPPDATA%\PlayerNavManager\PreviewCache`. Reopening it shows
**Loaded from cache** when the file contents, build and settings match.
Solid OBJ and wireframe remain available. **Bake again** rereads the OBJ
and refreshes the cache. A missing or damaged entry triggers a fresh bake.

The cache keeps about 512 MiB of recent previews. Close Manager and delete
the PreviewCache folder to reclaim space. Batch baking and PNAV exports
are independent. Open an exported PNAV directly for a floor-only preview.

## 3D and multiple maps

Use Map and view to fit the entire zone, a connected region or a game map.
Regions are separate islands of the baked graph and need no game data.
For actual Windower map IDs, run `//pn maps` once while in the zone and
open the exact PNAV in Manager with its .pnav.maps file beside it. Reindex
after rebaking. A polygon is assigned to the map at its center, so boundaries
are approximate. IDs are internal and may differ from numbers shown in game.
These are view filters. Routing and export retain all floors and links.

Enable 3D orbit, right-drag to rotate, middle-drag to pan and scroll to zoom.
Click the visible floor twice to preview a route. Route lines and pins stay on
top. The optional source wireframe shows the whole filtered OBJ in 3D and
can be expensive. Leave it off for smoother rotation. PNAVs contain floors only.

Relief adds illustrative depth to walkable edges. For actual collision surfaces,
open the zone OBJ and toggle Solid OBJ or OBJ collision wireframe. These layers
hide during dragging. Hold Shift while scrolling for fine adjustments.

To locate yourself, set PNAV output to PlayerNav’s data folder. In game run
`//pn snapshot` while idle. Open the matching OBJ or PNAV, enable 3D orbit
and click Load snapshot. Choose You, Mark or an NPC and use Recenter.
The newest matching points file beside the opened file or in the output folder
wins. Repeat the command and reload to refresh. Pins can appear over other floors.

## Bake timers

The Navigation footer shows elapsed time and estimated remaining time while
opening or rebaking an OBJ. Batch bake shows those times for the whole queue
above the progress bar and records actual seconds per zone in the list.
Stop after current switches the estimate to the active zone alone.

Estimates start from OBJ sizes and adjust to successful bakes in this session.
Cached opens, failures and skipped zones do not train the estimate. Geometry
and resolution can make similar files take different amounts of time.
If a bake runs over its estimate the clock keeps counting elapsed time.

## Batch bake

Save both folders on Installation, set bake options on Navigation, then use
Batch bake → Scan OBJ folder → Bake missing. The scan covers the top level
only. Match by English zone name (ignoring punctuation, spaces and case)
or a numeric ID, such as 231.obj. Check proposed filenames before baking.
Duplicate IDs, unknown names, and existing outputs are skipped. Resolve a
name manually by renaming the OBJ to its known zone ID. Move an older PNAV
outside the output folder to rebake it. Run one Manager instance per folder.

Jobs run one at a time. Each output must pass a PNAV read-back before it
is moved into place. Hover over a failed row for details. Stop after current
finishes that zone. Rescan to resume. A successful export validates the file
structure only. Check stairs, disconnected floors and collision in game.

Zone IDs and names are derived from Windower/Resources, resources_data/zones.lua.
See [Windower-LICENSE.txt](Windower-LICENSE.txt) for redistribution terms.
Keep that notice with any distributed build.

## First test

The practice map has two rooms, two passages, and an isolated center island.
Click in the left room, then in the right room. The green A* route should go around the gap.
Click a room and then the island to test the disconnected case. Right-drag to pan, scroll
to zoom, Fit map to reset. Only the start region hides disconnected surfaces after picking A.

## Local collision data

1. Open a Y-up collision OBJ. Opening automatically bakes using the displayed values.
   Triangles are recommended. Polygon faces are fan-triangulated. OBJ axes map to
   FFXI (X, Y, Z) = (OBJ X, -OBJ Z, -OBJ Y). Source files stay on your computer.
2. The color key shows center Z across visible polygons. Suggested slices are common
   flat elevations, not named floors. Select a preset to fit that band or set Z and
   half-width manually. Polygons touching the band remain visible. Hover reports
   interpolated Z. On overlapping surfaces the closest center elevation draws last
   in slice mode. Use Fit map after changing filters. Routes still use all floors.
3. Change settings and press Bake again. Winding reversal is for reversed source normals.
   Defaults are experimental. Verify stairs, clearance, walls, ledges and doors in game.
4. Export a .pnav outside Windower and reopen it to compare routes. A cache has no
   original triangles. Reopen the OBJ to rebake. PlayerNav 0.7.9-test.1 automatically reads named and numeric PNAVs. Use //pn mesh to refresh after replacing the file.

## Northern San d'Oria

Filter known terrain overlays is on by default. The verified OBJ has two identical
terrain blocks crossing the city. The filter checks vertex data, index ranges,
and face correspondence before excluding both blocks from the bake and wireframe.
It leaves 131,573 triangles. Other layouts pass through unchanged. Uncheck it
and click Bake again to compare against the complete OBJ. Keep the original.
Run `dotnet run --project Tests/GeometryChecks.csproj -- --road 231.pnav`
to check connectivity at two in-game positions. This does not simulate live collision.

## Windows x64

To refresh the repository executable, publish from a clean checkout and copy only the resulting EXE to the repository root before committing the matching source and binary.

`dotnet publish PlayerNavManager.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true`

To rebuild the standalone app from source use
`dotnet publish PlayerNavManager.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true`.


## Scope

Single-mesh offline Recast bake, convex polygon A* using centroid to shared-edge
midpoint cost, no funnel smoothing or special links yet. Mesh limits are 9 million
raster cells, fewer than 32768 polygons and 65535 vertices. No painting or telemetry.
The demo and Tomb are for validation, not proof of collision accuracy.

PNAV v1 is experimental. Little endian PNAV magic, uint16 version, vertex count and
polygon count, then float32 XYZ vertices, then per polygon a byte corner count,
uint16 vertex IDs and uint16 neighbor IDs in edge order (65535 = boundary).
No zone ID or source data. Keep your original OBJ.

## Regression tests

Run `dotnet run --project Tests/GeometryChecks.csproj` for the synthetic mesh, or
append `-- "C:\Maps\King Ranperre's Tomb.obj"` for a local file. Checks include
serialization round-trip, portal agreement, connectivity and truncated file rejection.

The baker ignores unreferenced vertices and coarsens XY or Z resolution if needed to stay within the raster budget. Auto-fit shows the effective resolution. Verify narrow passages and stairs after an adjustment.

### Mesh compression (0.3.13)

The **Mesh compression** tab is independent of Batch bake. Choose the folder
containing existing `.pnav` files and a separate, non-nested destination.

- **Analyze** validates the existing meshes and lists disk and raw sizes.
- **Benchmark** tries Fast (LZ4) and Compact (DEFLATE), checks exact round trips,
  and reports per-file sizes and .NET encode/decode timings without converting
  files on disk. These timings are not Windower loading times.
- **Compress / Resume** publishes only verified, smaller files (or copies
  originals when there is no saving), keeping their `.pnav` names. A rerun
  skips verified matching output; different or damaged existing files are
  reported, not replaced. **Decompress** restores exact original PNAV bytes.
- **Verify** validates Source and compares decoded bytes against Destination;
  clear Destination to check Source alone. Conversion and comparison preserve
  and check `.pnav.maps`, `.points.tsv`, and `world-index.tsv`. Diagnostics,
  logs, personal settings and marks are intentionally not copied.
- Stop cancels between blocks or files; only verified complete files are
  published. TSV reports are in the Manager's local application data
  `diagnostics/compression` directory, accessible from **Reports**.

Install PlayerNav 0.8.8-test.4 or later before using optimized meshes in-game.
Keep the original files as a backup, test a small selection, and only then
replace the data copies while PlayerNav is unloaded. The world index does not
need regeneration after lossless conversion. Manager's geometry viewer and
World Connectivity audit accept either raw or optimized meshes.


### Local game map import (0.3.14)

**Game maps** imports available map textures directly from the user's
installed FFXI DAT files. On Installation confirm the PlayerNav directory,
then select Game maps and use Auto-detect or Browse for FINAL FANTASY XI.
Use the San d'Oria test-zone shortcut (230/231/232) for a small first run;
leave Zone IDs blank to import all 640 cataloged map IDs (231 zones).

The importer resolves each numeric file ID through the installed
`FTABLE.DAT` / `VTABLE.DAT`; it handles RGB/paletted bitmap and DXT map
textures, writes CRC-checked PNGs to `data/map-images/`, and resumes from
valid existing cache files. Refresh explicitly replaces generated images.
Failures (missing DAT, unavailable ID, unsupported texture) are logged per
map in `PlayerNavManager/diagnostics/map-import` in local application data,
and do not prevent the rest of the batch. Stop cancels between maps or PNG
rows without publishing unfinished images.

No FFXI DAT, navigation mesh, or FFXIDB file is modified. Game images stay
local and must not be included in distribution. FFXIDB override images,
when available, retain priority in PlayerNav. Reload PlayerNav
0.8.8-test.5 or newer, enable game maps in Settings, and use Journey's
Current zone view. `//pn ffxidb status` diagnoses the current map source.
Manager 0.3.15 adds local 192×192 BGR thumbnails and a
`projections.tsv` catalog for PlayerNav's Entire journey view. Re-run
Game maps with the existing zone selection; valid PNGs are retained and
missing thumbnails are backfilled. The batch reads (never modifies)
`FFXiMain.dll` from the installed game and uses the map-ID catalog to
identify its coordinate records without a fixed client address. The
completion status reports the number of matched projections. If the
client table cannot be identified, current-zone maps remain available
and future zones use mesh fallbacks. The atlas only projects single-map
zones offline because map bounds alone cannot determine dungeon floors.
All cache files stay under `data/map-images/`. Importing all 640 thumbnails
adds about 71 MB before filesystem overhead. No mesh rebake is needed.

Map metadata layout reference: [boussole](https://github.com/loonsies/boussole/blob/main/src/map.lua).

File-ID provenance: numeric zone/map/file-ID associations in
`Navigation/MapDats.tsv` are from Windower ResourceExtractor's
[MapDats.json](https://github.com/Windower/ResourceExtractor/blob/master/MapDats.json)
(blob 774018d7e2ba7770f7362c02cdcc52349a9c321c); no extractor code or game
image assets are bundled. DAT texture record format was cross-checked
against Windower's documented extractor implementation.

### Static gate-to-gate route database (0.3.16)

Open **World Connectivity**, leave **Precompute gate-to-gate routes**
checked, and press **Validate All Zones**. The batch calculates reachable
directional corridors between audited catalog entrances and exits on
existing PNAV meshes (raw or PNC1). It uses one multi-source shortest path
search per incoming gate with detailed-height portal costs and reciprocal
polygon links. No game files or navigation meshes are modified.

A compact text waypoint stack per route is saved into
`PlayerNav/data/gate-routes/` (one file per zone and fingerprint), and
walking cost rows are published with `world-index.tsv` once the batch
succeeds. Stop cancels the batch without replacing the active index; orphan
cache files are inert. Keep the route folder and index when moving compressed
meshes. Distinct mesh/catalog versions have distinct filenames; the old
version can be removed once the new complete index has been tested.

PlayerNav 0.8.9-test.1 decides which routes to use at runtime; local position,
crossing checks, live recovery and avoidance are not frozen into the offline
database. Real-world batch size and runtime depend on mesh complexity and
number of gate pairs.

### Transportation graph (0.3.19 / PlayerNav 0.9.0 experimental)
Install the matching PlayerNav Feature-Testing version first. Open **Transportation**, select **Load catalog / graph** to search the catalog, or **Build transportation graph** to process existing PNAVs. This independently writes `data/transport-network.tsv` and `diagnostics/transport-audit.tsv`; it does not modify meshes, compression, or the world index. The overview shows endpoint links (not literal terrain paths); gray entries failed or have not yet been validated. Location coordinates from upstream transport tables are candidate arrival positions, not retail NPC confirmations. The game addon verifies its live approach and observed unlocks separately.

Transportation graph builds are incremental when the source catalog and exact
mesh payload fingerprints are unchanged. **Offline simulator** compares all
three route policies over the graph with synthetic unlocks and independent gil
and tab caps; it reports search CPU/wall time separately from preprocessing.

Version 0.3.21 adds a narrowly constrained vertical-sign correction for older
server-coordinate candidates: only when the authored height fails, a unique
mesh floor at the same XY matches the opposite sign, and there are no other
floor components. The live NPC still must be verified. PNTRANS2 invalidates
older incremental graph builds so rejected candidates are checked again.
