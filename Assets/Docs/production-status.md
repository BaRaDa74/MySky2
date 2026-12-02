# MySky2 — Production Status

**Last updated:** 2026-11-29
**Spec:** `Assets/Docs/mysky2-stage1-spec.md` (Stages 1–5 + rig)
**State:** Stages 1–5 implemented, rig wired to frames, EditMode suite green. **Paused for review before any further work.**

---

## 1. Where production stands

| Stage | Scope | State |
|---|---|---|
| 1 | `Vec3d`, `SectorCoord`, `GalaxyPosition`, `SectorMath` | Complete, green (`Coordinates` folder: 37 tests) |
| 2 | Procedural addressing: hashing, `StarId`, `StarLocal`, `StarFactory` | Complete, green |
| 3 | Progressive generation: relevance rings, `SectorStarCache` | Complete, green (`Galaxy` folder: 33 tests for Stages 2+3) |
| 4 | Sector streaming: `SectorStreamer`, `StreamDiff` | Complete, green (`Streaming` folder: 12 tests) |
| 5 | Scale-space transitions: `FrameKind`, `CoordinateFrame`, `PlayerState`, `FrameGraph`, `FrameTransitionService`, `TestPlanet`, `TestSystem`, `Quatd` | Complete, green (`Frames` folder: 11 tests) |
| Rig | `GalaxyTest` scene + `MySky2.Game/Rig/*` wired to Stage 5 | Implemented, compiles; **Play mode not yet observed** |

**Suite total: 93 tests, 93 passed, 0 failed, 0 inconclusive, 0 skipped.**
(Verified per folder from `Logs/editmode-results.xml`: Coordinates 37, Galaxy 33, Streaming 12, Frames 11.
The spec specifies 16, 12, 17 and 11 test cases for Stages 2–5; the implementation groups some cases
into one method and splits others, so use the verified folder counts above, not the spec counts.)
**Console: 0 `error CS`, 0 `warning CS` on the verification build.**
Evidence: `Logs/editmode-results.xml` (run 2026-11-29 15:54:06Z).

No Stage 6 exists. The spec defines no work past Stage 5; the next decision is the user's
(review of the frame behaviour, then a new spec section or an art/visual-systems spec).

The first art/visual-system spec now exists: `Assets/Docs/starfield-renderer-spec.md`. Its Phase 1
(background pixel starfield) is implemented in `Assets/Scripts/MySky2.Game/Starfield/`. It touches no
`MySky2.Core` file and adds no test, so the 93-test baseline below is unchanged.

---

## 2. What the last working session changed

- `Assets/Scripts/MySky2.Game/Rig/GalaxyDebugDriver.cs` — rewritten so the authoritative state is a
  `PlayerState` in the active frame; galaxy position derived via `FrameGraph.Convert`.
  - `ActiveFrame`, `ActiveFrameLocalPosition`, `GalaxyUnitsPerActiveFrameUnit`, `TestSystem`,
    `SwitchFrame(FrameKind)`.
  - `F1` / `F2` / `F3` switch Galaxy / StarSystem / Planet.
  - Movement is in active-frame units (direction rotated through `RotationToGalaxy(frame).Inverse`).
  - Warp, ±50-sector jumps and `F9` reset preserve the active frame and convert the target point.
- `Assets/Scripts/MySky2.Game/Rig/DebugHud.cs` — added `Frame` (with scale) and `Frame local` rows,
  corrected the `Absolute` row to derive from the frame, new key-hint rows, `LineCount = 11`.
- Frame switches are **position-preserving**: `FrameTransitionService.TryTransition` keeps the logical
  point, so the camera does not move and only the HUD's units change (§10.2).
- `ProjectSettings/EditorBuildSettings.asset` — `GalaxyTest.unity` added (only ProjectSettings change;
  required to enter Play mode on the rig).

---

## 3. Verification recipe (project lock safe)

The open editor holds the project lock, so batchmode runs from a throwaway copy:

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
Copy the results back over `Logs/editmode-results.xml` when done.

---

## 4. Not yet verified — do this first on resume

1. **Enter Play mode on `Assets/Scenes/GalaxyTest.unity`** (editor free, no batchmode).
2. HUD shows 11 rows within the 720 px panel, including `Frame` and `Frame local`.
3. `F1`/`F2`/`F3` change the frame readout **without moving the camera**; `Frame local` and the scale
   change consistently (Galaxy/StarSystem 1.0, Planet 0.001 galaxy units per frame unit).
4. Movement speed feels like 100 u/s in every frame (0.1 galaxy u/s in Planet).
5. `F5`, `F6`/`F7`, `F9` keep the active frame and land where expected.
6. Live-editor Console: 0 errors, 0 warnings.
7. Walk the §12 manual checklist item by item.

A visual or UI claim is unverified until step 1–2 is actually observed — do not report the HUD as
"looking right" before then.

---

## 5. Deviations and corrected spec errors

| Item | Reality |
|---|---|
| Stage 4 spec edge/corner figures (11 / 1) | Wrong. Cube bound `SectorRadius` 5 gives **231 edge cells, 331 corner cells**; tests assert 231/331 |
| Stage 3 cache | Evicts sectors leaving the 11³ cube (spec does not pin eviction; accepted) |
| Stage 4 rig budget | `Update` processes 32 sectors per refresh via `GalaxyDebugDriver.StarSectorsPerRefresh` |
| `Quatd.FromAxisAngle` | Right-handed; `Quatd.FromYaw` left-handed (needed by the rig's yaw convention) |
| `ConvertOrientation` | `R_to⁻¹ · R_from · rot` |
| Debug HUD width | Split onto two hint rows to stay inside 720 px |
| Build settings | `GalaxyTest` added (necessity, see §2) |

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
Assets/Docs/mysky2-stage1-spec.md        the spec (authoritative)
Assets/Docs/production-status.md         this file
Assets/Docs/mcp-notes.md                 how to drive the editor over MCP (verified 2026-11-30)
Assets/Docs/starfield-renderer-spec.md   Phase 1 pixel starfield (implemented 2026-11-30, unverified on screen)
Assets/Scenes/GalaxyTest.unity           rig scene (in build settings)

Assets/Scripts/MySky2.Core/
  Coordinates/   CoordinateConstants, GalaxyPosition, HashMix, Quatd, SectorCoord, SectorMath, Vec3d
  Galaxy/        CellCoord, CellId, ConstantStarDensity, HashChannel, Hashing, HashToUnit,
                 IStarDensity, SectorRelevance, SectorStarCache, SpectralClass, StarData,
                 StarFactory, StarId, StarLocal, StarProgression
  Streaming/     SectorStreamer, StreamDiff
  Frames/        FrameKind, CoordinateFrame, PlayerState, FrameGraph, FrameTransitionService,
                 TestPlanet, TestSystem

Assets/Scripts/MySky2.Game/Rig/
  FlycamInput, DebugHud, SectorGizmos, GizmoMode, GalaxyDebugDriver, WarpController

Assets/Tests/EditMode/
  Coordinates/  GalaxyPositionTests, SectorCoordTests, SectorMathTests, Vec3dTests          (37)
  Galaxy/       CellCoord, Hashing, HashToUnit, SectorRelevance, SectorStarCache,
                StarFactory, StarId, StarLocal, StarProgression                          (33)
  Streaming/    SectorStreamerTests                                                        (12)
  Frames/       FrameGraphTests, TestSystemTests                                           (11)

Logs/editmode-results.xml                last green NUnit3 result
```

---

## 8. Controls on the rig

| Key | Action |
|---|---|
| `W A S D` + `Space` / `Left Ctrl`, `Shift` boost | Fly |
| Mouse | Look |
| `F1` / `F2` / `F3` | Frame: Galaxy / StarSystem / Planet |
| `F5` | Warp to serialized warp fields |
| `F6` / `F7` | Jump ±50 sectors along dominant heading |
| `F9` | Reset to start point |
| `G` | Cycle gizmo mode (M K G F A) |
| `Tab` | Hide HUD |

Rig anchor: `TestSystem.Create(GalaxySeed, StartAbsoluteUnits)` from serialized `startSector`
(default 0) and `startLocal` (default 500, 500, 500) — deterministic across Play sessions.

---

## 9. Resume checklist

1. Free the editor (no other Unity process holding `Temp/UnityLockfile`).
2. Enter Play mode on `GalaxyTest`; walk section 4 above and the spec's §12 checklist.
3. Run the §3 batchmode recipe once more after any code change; update `Logs/editmode-results.xml`.
4. Record any newly accepted gap in §5 rather than silently fixing it.
5. Ask the user for the next scope — there is no Stage 6 in the spec yet.

---

## 10. Project facts

- Unity 6.3 (`6000.3.17f1`), URP `17.3.0`, Input System `1.19.0`, Test Framework `1.6.0`.
- Project is **not** a git repository — all work exists only as files on disk. No commits, no push.
- Unity will generate `Assets/Docs/production-status.md.meta` on the next project import.
