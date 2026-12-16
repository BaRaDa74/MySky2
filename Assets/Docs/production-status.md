# MySky2 — Production Status

**Last updated:** 2026-12-14
**Specs:** `mysky2-stage1-spec.md` (Stages 1–5 + rig), `starfield-renderer-spec.md` (Phase 1),
`solar-system-entry-spec.md` (Stages 6.1–6.2), `planet-geography-spec.md` (implemented),
`landing-spec.md` (revision 4, implemented), `noise4d-spec.md` (not implemented)
**State:** Stages 1–5, the rig, the pixel starfield, solar system entry, moons, the body
distance scale, Earth-like planet geography and the landing surface space are implemented.
**161 EditMode tests green** (live editor run over MCP, 2026-12-16). Starfield, solar system entry, the drawn
bodies and the surface space are **not yet observed in Play mode**. The 4D noise function is
specified only.

---

## 1. Where production stands

| Stage | Scope | State |
|---|---|---|
| 1 | `Vec3d`, `SectorCoord`, `GalaxyPosition`, `SectorMath` | Complete, green (`Coordinates` 37 tests) |
| 2 | Procedural addressing: hashing, `StarId`, `StarLocal`, `StarFactory` | Complete, green |
| 3 | Progressive generation: relevance rings, `SectorStarCache` | Complete, green (`Galaxy` 33 tests for Stages 2+3) |
| 4 | Sector streaming: `SectorStreamer`, `StreamDiff` | Complete, green (`Streaming` 12 tests) |
| 5 | Scale-space transitions: `FrameKind`, `CoordinateFrame`, `PlayerState`, `FrameGraph`, `FrameTransitionService`, `TestPlanet`, `TestSystem`, `Quatd` | Complete, green (`Frames` 11 tests) |
| 5.5 | Star approach: `StarApproachEvaluator`, `StarApproach`, `EntryGate`, `GlideProfile`, `ApproachTuning`, `ApproachStage` | Complete, green (`Approach` 9 tests) |
| Rig | `GalaxyTest` scene + `MySky2.Game/Rig/*` wired to Stage 5 | Implemented, compiles; **Play mode not yet observed** |
| Art P1 | Starfield renderer: pixel sky quad, compute splat, close-star VFX handoff | Implemented; **not yet observed on screen** |
| 6.1 | Solar system entry: layout, star-anchored frame, glide, star + planets, backdrop, exit | Implemented, green (`Systems` tests); **Play mode not yet observed** |
| 6.2 | Body distance scale + moons: `BodyVisualScale`, `SolarMoon`, moons in the layout, per-frame placement | Implemented, green in Core (`Systems` tests); **drawn result not yet observed** |
| 6.3 | Earth-like geography: `PlanetGeography`, `GradientNoise3`, icosphere, marching triangles, landing projection, land/sea materials | Implemented, green (`Geography` 18, `Systems` 24); **drawn result not yet observed** |

**Suite total: 161 tests, 161 passed, 0 failed, 0 inconclusive, 0 skipped.**
Folder counts, verified by attribute count and by `Logs/editmode-results.xml`:
Coordinates 37, Galaxy 33, Systems 41, Geography 18, Streaming 12, Frames 11, Approach 9.
The run is dated **2026-12-16** via the live editor MCP (`run_tests`, EditMode);
the earlier batchmode copy run was 160/160 on 2026-12-14.

The spec specifies 16, 12, 17 and 11 test cases for Stages 2–5; the implementation groups
some cases into one method and splits others, so use the folder counts above, not the
spec counts.

---

## 2. What the recent sessions added

### 2.0 Landing: the surface space (2026-12-14, spec `landing-spec.md`)

Core (`MySky2.Core`, no `UnityEngine`):

- `Systems/BodyGravity.cs` — the surface normal and the plane clamp. The pull, fall speed and up
  blend are removed.
- `Systems/PlanetOrbit.cs`, `Systems/PlanetOrbitPlace.cs` — the planet-space link: the height band
  (100 → 1.02 radii, 2000 → 1.05 radii), the orbit angle from a tile offset (a 5 km tile on a
  6,000 km planet is 0.000833 rad), and the orbit place with its parallel-transported tangent frame.
- `Systems/SurfaceFeatureGrid.cs` — a cell id hashed from the sphere direction it stands for, one
  shape per land cell, `SurfaceFeature`.
- `Systems/SolarSystemFrame.cs` — `BuildWithSurface` (a fourth frame under `StarSystem`) and
  `SurfaceRotation` (yaw-only, world up).
- `Systems/SolarSystemLayout.cs` — `TryGetNearestBody` (now also gives the radius in km),
  `ClampToBodyStandoff`, `IsAtPlanetSpaceDoor` (1.05 radii), `IsOutsideSurfaceDoor`, plus the
  landing constants in `SolarSystemConstants`.
- `Frames/FrameKind.cs` — `Surface = 3`.

Game (`MySky2.Game`):

- `SolarSystem/TileCameraController.cs` — the component on the scene `Tile Camera`: owns the logical
  tile-space pose (unwrapped plane offset, height, world-up facing), reads the shared `FlycamInput`,
  ignores Space and Ctrl there, clamps the height, and places its transform inside `tile4` of the
  fixed `Tile space` rig. The logical offset wraps into the tile square, so the camera snaps to the
  opposite edge at a tile crossing while the orbit camera and tile content stay continuous. Its
  inspector mirrors the Core tile-space values.
- `SolarSystem/SurfaceLayer.cs` — the tile layer: clears depth and draws nine fixed tile objects
  under `Tile space` (each with a `Features` mesh child) on the tile camera; centred 500-unit planet
  patches, rebuilt when the logical place enters a new patch; `SurfaceFeature.shader`.
- `Rig/SystemEntryController.cs` — the `Planet` state between system flight and the surface: it
  enters at 1.05 radii, ticks the tile camera controller, draws the tile layer in the surface render
  space, places the main camera from the tile camera through `PlanetOrbit` (normal up, heading kept),
  and leaves when the player climbs past height 2000 back to system flight. The `Surface` state is
  kept for the later `L` move. System flight keeps world up.
- `Rig/GalaxyDebugDriver.cs` — the surface render origin and 1,000:1 render scale, the `L` key, the
  surface wheel scale, and the debug frame keys off in planet space and on the surface.
- `Rig/FlycamInput.cs` — an up axis under the stored yaw and pitch (world up now; the normal-up
  path is kept for later).
- `SolarSystem/SystemBodyView.cs` — positions and radii re-derived each frame, so a landing moves
  and rescales the bodies without rebuilding a mesh; `SetUnitsPerSystemUnit`, `GeographyOf`.

The look is not observed: it needs Play mode. The tiles are a fake overlay on the planet's flat
colour, and the surface coast does not exactly match the globe's.

### 2.1 Star approach and solar system entry (2026-12-02, commit `15ff451f`)

Core (`MySky2.Core`, no `UnityEngine`):

- `Approach/` — `ApproachStage`, `ApproachTuning` (250 / 60 / 25 galaxy units, 0.15 floor),
  `StarApproach`, `StarApproachEvaluator`, `EntryGate`, `GlideProfile`.
- `Systems/` — `SolarSystemLayout` (deterministic layout from `(galaxySeed, StarId)`),
  `SolarSystemFrame` (galaxy → star-anchored StarSystem at 1000:1 → Planet),
  `SolarPlanet`, `SolarSystemConstants`.

Game (`MySky2.Game`):

- `Rig/SystemEntryController.cs` — the visit state machine: automatic entry, the 2.5 s
  glide, frame swap, input lock, star-distance clamp, exit volume, debug exit.
- `SolarSystem/` — `SystemBodyView` (star geosphere, wireframe planets, galaxy-space proxy),
  `VectorMeshFactory` (procedural meshes), `PlanetPalette`, `VectorUnlit.shader`.
- `StarFieldRenderer` — retained backdrop mode while a system is active, and omission of the
  proxy's `StarId` from the near buffer while the proxy is visible.
- `GalaxyDebugDriver` owns one `SystemEntryController` (`Entry` property) and delegates.

The `SolarSystemRoot` object is created at run time by `SystemBodyView`, not stored in
`GalaxyTest.unity`. The scene still holds only Main Camera, Directional Light, Global
Volume, `GalaxyDebugRoot`, `Background Quad` and `Close stars Visual Effect`.

### 2.3 Body distance scale and moons (2026-12-12)

Core:

- `Systems/BodyVisualScale` — the pure distance rule: `k = clamp(8 / (d / R), 0.4, 1)`; the
  drawn radius is `R * k`. True size within 8 radii, then it shrinks with the distance and
  stops at 0.4x true. Constants `BodyNearRadii`, `BodyFarVisualScale`.
- `Systems/SolarMoon` — index, orbit radius, phase, offset from the planet, radius.
  `SolarPlanet` now carries 0–2 moons as `IReadOnlyList<SolarMoon>`.
- `SolarSystemLayout` — hash channels `0x25`–`0x28` draw the moon count (35% none, 45% one,
  20% two), phase, orbit radius (4–10 planet radii) and moon radius (0.04–0.14 of the
  planet). Moons share the system's XZ plane and stay inside the exit volume.
- Moons have their own distance rule, `BodyVisualScale.MoonFactor`: near 16 moon radii and a
  floor of 0.2x true, against the planet's 8 radii and 0.4x. Far away a moon is drawn at
  half its true fraction of the planet; close to the moon it is at true size. The far floor
  is ten times smaller than the 4x enlargement the rule used to cap at.
- `Systems/BodySpeedLimit` — the body speed limit: the brake starts at 1.2x the near radius
  (9.6 planet radii, 19.2 moon radii) and holds the craft at 2 (3) radii. It is a fraction of
  the wheel's speed, from 1 down to `BodyOrbitSpeedFraction` (0.1) at the orbit band, so it
  multiplies the existing `SpeedScale` and needs no second speed path. The craft keeps moving at
  the orbit band. A body slows only a craft that moves toward it, so a craft can always leave.
- Spec §6.4 (moons), §6.5 (distance scale) and §8.1 (body speed limit) written into
  `solar-system-entry-spec.md`.

Game:

- `SystemBodyView` — `CreatePlanets` became `CreateBodies`; it now builds a moon per
  layout moon, reusing the planet's material, and keeps a `Body` record per object.
  `PlaceBodies(cameraPosition)` runs once per frame: each body's own `localScale` is set
  from `BodyVisualScale`, and a moon's offset is drawn at its planet's factor.
- `SystemEntryController` — calls `PlaceBodies` in `Gliding` and `InSystem`;
  `SetPlanetsVisible` became `SetBodiesVisible`. It exposes `BodySpeedFraction`, in `[0, 1]`.
- `PlaceBodies` also takes the craft's move direction and sets `SpeedFraction`, the smallest
  fraction over every body; `GalaxyDebugDriver` multiplies the system's `SpeedScale` by it.

Every body is a direct child of `SolarSystemRoot`; no body is parented to another body.

### 2.4 Earth-like planet geography (2026-12-13)

Core:

- `Geography/PlanetGeographySettings` — every land and sea number in one value: seed, 1–8
  continents, secondary islands, coverage, size, elongation, rotation, irregularity, three noise
  bands (frequency and amplitude each) and the domain warp. Defaults are the prototype values.
- `Geography/GradientNoise3` — seeded 3D gradient noise sampled on the direction itself, so no
  UV, no date-line seam and no polar stretch.
- `Geography/PlanetGeography` — `Create` places seeded equal-area continent centres, draws
  secondary islands (75% near a continent, 25% independent) and solves the sea level once from
  4,096 equal-area directions so the requested land coverage is met. `Field` and `IsLand` take a
  unit direction only; landmass influence is the maximum over stretched angular distances, plus
  large/medium/detail noise after a domain warp.
- `Geography/PlanetProjection` — azimuthal equidistant projection, both ways.
- `Geography/PlanetLocalSurface` — the landing hook: projects a local point back to the sphere and
  calls the same `Field`. No Unity object, no terrain.
- `Geography/Icosphere`, `PlanetSurfaceMesh`, `PlanetSurfaceMeshBuilder` — marching triangles at
  the sea level, with crossing points keyed by the undirected edge so land and sea share the same
  coastline vertices and cannot crack. Each level re-samples the field; nothing is interpolated
  from a coarser mesh.
- `Systems/PlanetSurface` and `SolarPlanet.Surface` / `SolarPlanet.GeographySeed` — the surface
  type and the land seed. The seed is `SolarSystemLayout.GeographySeedFor(systemSeed, index)`,
  from its own channel, so changing the surface rule cannot move a coastline. At least one planet
  per system is Earth-like.
- Constants `PlanetMeshLevel` 4, `PlanetCloseMeshLevel` 5, `PlanetCloseMeshRadii` 6.

Game:

- `PlanetMeshFactory` — Core vertices and triangles to a Unity mesh, land submesh 0, sea submesh 1.
- `PlanetPalette` — Earth sea and land colours, one pair per planet index.
- `SystemBodyView` — an Earth-like planet draws the geosphere with a land material and a sea
  material; a barren planet keeps the built-in sphere and `BodySolid`. The close level is built
  once when the craft is inside 6 planet radii. Moons reuse the planet's land material.
- `PlanetGeographyOptions` on `GalaxyDebugDriver` — the inspector knobs. Defaults match Core, so
  `GalaxyTest.unity` needs no saved values.

Tests: 11 geography + 7 mesh in `Assets/Tests/EditMode/Geography`, plus systems tests 23 and 24.

### 2.2 Earlier session (2026-11-29)

- `GalaxyDebugDriver` — authoritative state is a `PlayerState` in the active frame; galaxy
  position derived via `FrameGraph.Convert`.
- `DebugHud` — `Frame` and `Frame local` rows.
- `ProjectSettings/EditorBuildSettings.asset` — `GalaxyTest.unity` added.

---

## 3. Deviations from the specs (verified in the files, not on screen)

| Item | Reality |
|---|---|
| Stage 4 spec edge/corner figures (11 / 1) | Wrong. Cube bound `SectorRadius` 5 gives **231 edge cells, 331 corner cells**; tests assert 231/331 |
| Stage 3 cache | Evicts sectors leaving the 11³ cube (spec does not pin eviction; accepted) |
| Stage 4 rig budget | `Update` processes 32 sectors per refresh via `GalaxyDebugDriver.StarSectorsPerRefresh` |
| `Quatd.FromAxisAngle` | Right-handed; `Quatd.FromYaw` left-handed (needed by the rig's yaw convention) |
| `ConvertOrientation` | `R_to⁻¹ · R_from · rot` |
| Debug HUD width | Split onto two hint rows to stay inside 720 px |
| Build settings | `GalaxyTest` added (necessity) |
| Solar system folder name | `MySky2.Game/SolarSystem/`, not the spec's `System/` |
| Vector shader location | `Scripts/MySky2.Game/SolarSystem/VectorUnlit.shader`, not a `Shaders/` folder |
| HUD rows (spec §9.6) | **Not applied.** `DebugHud.LineCount` is still 12 and the row is still `Approach`; there is no `Entry` / `System` row and no `ENTRY READY` / `IN SYSTEM` text. The row still shows distance, stage and speed fraction, and `Speed` shows effective u/s and the base value |
| Scene `SolarSystemRoot` | Not in the scene; created at run time |
| Extra art assets | `Assets/AmplifyShaderEditor/`, `Assets/galstar.shadergraph`, `Assets/wire.shader`, `Assets/BGstars Render Texture.renderTexture` are present and undocumented |
| Extra scenes | `Mysky.unity` and `Player.unity` exist beside `GalaxyTest.unity` and `SampleScene.unity`; no doc describes them |

---

## 4. Not yet verified — do this first on resume

Nothing visual has been observed in Play mode since the starfield and the solar system
entry were written. In this order:

1. **Enter Play mode on `Assets/Scenes/GalaxyTest.unity`.**
2. HUD shows all rows within the 720 px panel, including `Frame` and `Frame local`.
3. `F1`/`F2`/`F3` change the frame readout **without moving the camera**; `Frame local` and
   the scale change consistently (Galaxy/StarSystem 1.0, Planet 0.001 galaxy units per
   frame unit).
4. Starfield: stars appear as pixels in the Game view; near stars become VFX points; no
   pop-in seam between the two layers.
5. Approach a star: the proxy appears at ≤600 u and grows; the well brakes the craft.
6. Entry: automatic at 25 u when facing within 30°, ~2.5 s glide, view locked, control
   returns; star ~30% of screen height; 3–5 wireframe planets between 100k and 450k u.
6b. Bodies: a planet holds a roughly constant apparent size between 8 and 32 of its radii
   and grows as the craft closes in; its moons stay outside it at every distance and grow
   with the distance to each moon, not to the planet.
6c. Earth-like planet: it shows land and sea in flat colours, the coast is a polygon line
   that does not crawl or crack as the craft moves, and the finer mesh appears inside 6
   planet radii. The same star always shows the same coast.
7. Exit past 500,000 u in the plane or 50,000 u vertically: instant swap back, pixel sky
   restored, no visible jump in the star's size.
8. Re-enter the same star: identical layout.
9. `F5`, `F6`/`F7`, `F9` keep the active frame and land where expected.
10. Live-editor Console: 0 errors, 0 warnings.
11. Walk `mysky2-stage1-spec.md` §12 and `solar-system-entry-spec.md` §12.2 item by item.

A visual or UI claim is unverified until these steps are actually observed — do not report
the HUD or the starfield as "looking right" before then.

---

## 5. Verification recipe (project lock safe)

**Quick check in the live editor (MCP).** With the editor open, use the MCP endpoint
`http://127.0.0.1:8080/mcp` (see `mcp-notes.md`): call `run_tests` with `mode: "EditMode"`,
then poll `get_test_job` until the status is `succeeded`. This takes about 7 s. Use it for a
fast signal; it runs in the open editor.

**Batchmode copy** (authoritative record; the open editor holds the project lock):

```bash
TMP=$(mktemp -d)
cp -r Assets Packages ProjectSettings "$TMP"/
WIN=$(cygpath -w "$TMP")

"/c/Program Files/Unity/Hub/Editor/6000.3.17f1/Editor/Unity.exe" \
  -batchmode -nographics -projectPath "$WIN" \
  -runTests -testPlatform EditMode \
  -testResults "$WIN\\results.xml" -logFile "$WIN\\unity.log"
echo "UNITY_EXIT=$?"
grep -o 'total="[0-9]*" passed="[0-9]*" failed="[0-9]*"' "$WIN\\results.xml"
grep -E "error CS|warning CS" "$WIN\\unity.log"
ls -l "$TMP/Library/ScriptAssemblies/MySky2.Game.dll"   # proves the rig compiled, not just tests
```

First import ~60 s, full run ~2–3 min, suite ~5 s, `UNITY_EXIT=0` on success.
Copy the results back over `Logs/editmode-results.xml` when done, and update the counts in
§1.

An attribute count that matches the results file is a cheap cross-check:

```bash
for d in Assets/Tests/EditMode/*/; do
  grep -rcE '\[(Test|TestCase)' "$d" | awk -F: -v d="$d" '{s+=$2} END{print d, s}'
done
```

---

## 6. Hard constraints (still binding)

- `MySky2.Core` asmdef: `noEngineReferences: true`, `"references": []`. No `UnityEngine` types there.
- **No new packages.** `com.unity.mathematics` must not be added.
- No `UnityEngine.Random` or `System.Random` in `MySky2.Core` — deterministic hashing only.
- Exact equality for sector maths; no epsilon in integer/sector paths.
- Folder ↔ namespace 1:1; one public type per file.
- Do not modify `SampleScene`, `Assets/TutorialInfo/*`, `Assets/Readme.asset`,
  `Assets/InputSystem_Actions.inputactions`, or `ProjectSettings/*` (except the already-applied
  `EditorBuildSettings.asset` entry).
- Suite must be green (all pass, none skipped) and the console clean before moving past a stage.

---

## 7. File map

```
Assets/Docs/mysky2-stage1-spec.md        Stages 1–5 spec (authoritative for those)
Assets/Docs/production-status.md         this file
Assets/Docs/starfield-renderer-spec.md   pixel starfield (Phase 1 implemented)
Assets/Docs/solar-system-entry-spec.md   Stage 6.1 solar system entry (implemented)
Assets/Docs/planet-geography-spec.md     Earth-like land and sea (implemented)
Assets/Docs/noise4d-spec.md              4D noise primitive (spec only, no code)
Assets/Docs/mcp-notes.md                 how to drive the editor over MCP
Assets/Docs/artStyle.txt                 art direction
Assets/Docs/prompt.txt                   original request

Assets/Scenes/GalaxyTest.unity           rig scene (in build settings)
Assets/Scenes/Mysky.unity                undocumented extra scene
Assets/Scenes/Player.unity               undocumented extra scene

Assets/Scripts/MySky2.Core/
  Approach/      ApproachStage, ApproachTuning, EntryGate, GlideProfile, StarApproach,
                 StarApproachEvaluator
  Coordinates/   CoordinateConstants, GalaxyPosition, HashMix, Quatd, SectorCoord, SectorMath,
                 Vec3d
  Frames/        FrameKind, CoordinateFrame, PlayerState, FrameGraph, FrameTransitionService,
                 TestPlanet, TestSystem
  Geography/     GradientNoise3, Icosphere, Landmass, PlanetGeography,
                 PlanetGeographySettings, PlanetLocalSurface, PlanetProjection,
                 PlanetSurfaceMesh, PlanetSurfaceMeshBuilder
  Galaxy/        CellCoord, CellId, ConstantStarDensity, HashChannel, Hashing, HashToUnit,
                 IStarDensity, SectorRelevance, SectorStarCache, SpectralClass, StarData,
                 StarFactory, StarId, StarLocal, StarProgression
  Streaming/     SectorStreamer, StreamDiff
  Systems/       BodyVisualScale, BodySpeedLimit, PlanetSurface, SolarMoon, SolarPlanet,
                 SolarSystemConstants, SolarSystemFrame, SolarSystemLayout

Assets/Scripts/MySky2.Game/
  Rig/           FlycamInput, DebugHud, SectorGizmos, GizmoMode, GalaxyDebugDriver,
                 WarpController, SystemEntryController
  SolarSystem/   BodySolid.shader, PlanetGeographyOptions, PlanetMeshFactory, PlanetPalette,
                 SystemBodyView, VectorMeshFactory, VectorUnlit.shader
  Starfield/     StarFieldRenderer, SkyStarRecord, NearStarRecord, SpectralPalette,
                 Editor/StarFieldLookDefaults, Editor/StarFieldRendererEditor

Assets/Tests/EditMode/
  Approach/      StarApproachTests                                                    (9)
  Coordinates/   GalaxyPosition, SectorCoord, SectorMath, Vec3d                     (37)
  Frames/        FrameGraphTests, TestSystemTests                                   (11)
  Geography/     PlanetGeographyTests, PlanetSurfaceMeshTests                        (18)
  Galaxy/        CellCoord, Hashing, HashToUnit, SectorRelevance, SectorStarCache,
                 StarFactory, StarId, StarLocal, StarProgression                   (33)
  Streaming/     SectorStreamerTests                                                (12)
  Systems/       SolarSystemEntryTests                                              (24)

Logs/editmode-results.xml                last green NUnit3 result (2026-12-13, 144/144)
```

---

## 8. Controls on the rig

| Key | Action |
|---|---|
| `W A S D` + `Space` / `Left Ctrl`, `Shift` boost | Fly |
| Mouse | Look |
| `F1` / `F2` / `F3` | Frame: Galaxy / StarSystem / Planet (`F1` inside a system = debug exit) |
| `F5` | Warp to serialized warp fields |
| `F6` / `F7` | Jump ±50 sectors along dominant heading |
| `F9` | Reset to start point |
| `G` | Cycle gizmo mode (M K G F A) |
| `Tab` | Hide HUD |

Entry into a solar system needs no key: fly within 25 galaxy units of a star, facing it
within 30°. Exit by flying past 500,000 system units in the plane or 50,000 vertically.

Rig anchor: `TestSystem.Create(GalaxySeed, StartAbsoluteUnits)` from serialized `startSector`
(default 0) and `startLocal` (default 500, 500, 500) — deterministic across Play sessions.

---

## 9. Repository state

- The project **is** a git repository, with **one commit**: `15ff451f` "stars and sols",
  2026-12-02.
- The working tree holds **160 uncommitted entries**. Many are deletions of
  `Assets/blender/*.blend`, `*.glb` and preview images. Check them before any commit: they
  are the only copy if they are not in the commit.
- Earlier versions of this file said "not a git repository". That is no longer true.

---

## 10. Resume checklist

1. Free the editor (no other Unity process holding `Temp/UnityLockfile`).
2. Enter Play mode on `GalaxyTest`; walk §4 above and both specs' manual checklists.
3. Run the §5 batchmode recipe once more after any code change; update
   `Logs/editmode-results.xml` and the counts in §1.
4. Record any newly accepted gap in §3 rather than silently fixing it.
5. Ask the user for the next scope. The open candidate is `noise4d-spec.md` (written
   2026-12-09, no code yet).

---

## 11. Project facts

- Unity 6.3 (`6000.3.17f1`), URP `17.3.0`, Input System `1.19.0`, Test Framework `1.6.0`,
  VFX Graph `17.3.0`.
- Unity will generate `.meta` files for any doc added outside the editor; keep them with the
  doc.
