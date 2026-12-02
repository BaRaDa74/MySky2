# MySky2 — Coordinate Prototype Spec

**Status:** Draft, awaiting approval. No code written yet.
**Source request:** `Assets/Docs/prompt.txt`
**Scope of this document:** full 5-stage roadmap at design level; Stage 1 specified to implementation depth.
**Deliverable after approval:** Stage 1 only, then stop and review.

---

## 1. Verified project baseline

Everything below was measured against the live project, not assumed.

| Fact | Value |
|---|---|
| Unity version | 6000.3.17f1 (Unity 6.3) |
| Render pipeline | URP 17.3.0 (`PC_RPAsset` / `PC_Renderer`, SSAO feature active) |
| Backend / API level | Mono, .NET Standard 2.1 (`apiCompatibilityLevel: 6`) |
| Test framework | `com.unity.test-framework` **1.6.0** — present, NUnit available |
| Input | `com.unity.inputsystem` 1.19.0, `activeInputHandler: 1` (new Input System only) |
| UI | `com.unity.ugui` 2.0.0 present (IMGUI still available) |
| Assembly definitions | **ZERO** — everything currently compiles into `Assembly-CSharp` |
| Scenes | `Assets/Scenes/SampleScene.unity` only: Main Camera, Directional Light, Global Volume (3 roots) |
| Other content | `Assets/Settings/*` (URP defaults), `Assets/TutorialInfo/*`, `Assets/Readme.asset` |
| Console | 0 errors, 0 warnings |
| MCP editor bridge | Connected, `ready_for_tools: true`, `execute_code` + `run_tests` available |

**Consequence of "zero asmdefs":** unit tests are discovered only from assemblies that reference
`nunit.framework.dll` + `UnityEngine.TestRunner` + `UnityEditor.TestRunner`. Creating assembly
definitions is therefore **mandatory**, not stylistic, and is folded into Stage 1.

**No new packages are required.** In particular: `com.unity.mathematics` is *not* installed and must
not be added — no `double3`, so all double-precision vectors are hand-rolled.

### Research note (precision)

Unity recommends keeping float-based transforms inside roughly 50,000 units; camera-relative
rendering is an HDRP feature and does **not** help URP. Therefore the camera must never hold an
absolute galaxy position. It always sits at the current frame's local coordinates (0–1000 units from
that frame's origin), and absolute positions only ever exist as `double`. The 5,000-unit view distance
and 1,000-unit sectors are what make that safe.

---

## 2. Decisions taken (from interview)

| # | Decision | Chosen answer |
|---|---|---|
| 1 | Spec scope | Full 5-stage roadmap, Stage 1 fully detailed |
| 2 | Assemblies | Create asmdefs now (justified in §4) |
| 3 | Visible proof | EditMode tests **+** on-screen debug HUD **+** scene gizmos |
| 4 | Player | Real flyable rig in Play mode (not math-only) |
| 5 | Sector semantics | **Zero-based:** sector `N` covers local `[N*1000, (N+1)*1000)`; local ∈ `[0,1000)` |
| 6 | Sector integer width | `int` (32-bit) |
| 7 | Flight model | FPS-style, world-up locked (no roll accumulation) |
| 8 | Input wiring | Direct device polling (`Keyboard.current` / `Mouse.current`); **no edits to `InputSystem_Actions.inputactions`** |
| 9 | Star density model | **Constant for now** — galactic shape modelled later, behind an interface |
| 10 | Star position in cell | Cell min corner + hash offset, inset by a safety margin |
| 11 | Progressive generation metric | **Sector ring distance** (Chebyshev) from the player's sector |
| 12 | Child frames | **Flat single local space** per star system (no sub-sectors) |
| 13 | Generation strategy | **Lazy per-cell, cached on demand** |
| 14 | Persistence | **None** — recompute deterministically from seed |
| 15 | Scene | **New scene**, `SampleScene` left untouched |
| 16 | Test gate | EditMode tests + a manual Play-mode checklist |
| 17 | Core purity | Pure C# math core; Unity allowed in a thin adapter assembly at the edges |
| 18 | Spec depth | Design + API signatures + pseudocode |
| 19 | Warp controls | Yes: warp to arbitrary sector + jump N sectors (debug, always available in the demo rig) |
| 20 | Naming | Feature-first folders, namespaces mirror folders (convention recorded in §4.3) |
| 21 | Cube vs sphere | **Settled:** the 11³ cube is the *data* bound, the 5,000-unit sphere is the *population* truth (§5.1) |
| 22 | Star position representation | **Quantised lattice:** sector-local offset in 1/16 units, three `ushort`, pure integer path (§7.5) |
| 23 | Randomness | **No RNG type.** Every property is an independent channel hash; a seeded stream is unnecessary and its mutable struct invites silent forking (§7.2) |
| 24 | Hash mixing | `Mix` and the finaliser are **specified as code**, not left abstract — adjacent channels differ by one bit (§7.3) |
| 25 | Value-type equality | Every Stage 2 struct carries the same `==`/`Equals`/`GetHashCode` surface as Stage 1 (§6.2); `SpectralClass` is an enum |

---

## 3. Domain model in one paragraph

A galaxy position is **never** a single large number. It is a pair: an `int` sector coordinate plus a
`double` local offset inside that sector, with the invariant `0 <= Local < 1000` on every axis.
Converting between the two representations is the only place large numbers appear, and those
computations are always done in `double` on demand. Stars live at deterministic addresses
`(sector, cell)`, generated by a pure function of `(galaxySeed, sector, cell, channel)` — never by
`UnityEngine.Random`. Sectors hold plain C# data, not GameObjects. Coordinate frames (galaxy →
star system → planet) each carry an origin, rotation and unit scale relative to their parent, so the
player's logical position can be re-expressed in another frame without loading a scene.

---

## 4. Project structure

### 4.1 Assemblies (3 asmdefs)

**`Assets/Scripts/MySky2.Core/MySky2.Core.asmdef`**

```json
{
    "name": "MySky2.Core",
    "rootNamespace": "MySky2.Core",
    "references": [],
    "includePlatforms": [],
    "excludePlatforms": [],
    "allowUnsafeCode": false,
    "overrideReferences": false,
    "precompiledReferences": [],
    "autoReferenced": true,
    "defineConstraints": [],
    "versionDefines": [],
    "noEngineReferences": true
}
```

**`Assets/Scripts/MySky2.Game/MySky2.Game.asmdef`**

```json
{
    "name": "MySky2.Game",
    "rootNamespace": "MySky2.Game",
    "references": [ "MySky2.Core" ],
    "includePlatforms": [],
    "excludePlatforms": [],
    "allowUnsafeCode": false,
    "overrideReferences": false,
    "precompiledReferences": [],
    "autoReferenced": true,
    "defineConstraints": [],
    "versionDefines": [],
    "noEngineReferences": false
}
```

**`Assets/Tests/EditMode/MySky2.Core.Tests.EditMode.asmdef`**

```json
{
    "name": "MySky2.Core.Tests.EditMode",
    "rootNamespace": "MySky2.Core.Tests",
    "references": [
        "MySky2.Core",
        "UnityEngine.TestRunner",
        "UnityEditor.TestRunner"
    ],
    "includePlatforms": [ "Editor" ],
    "excludePlatforms": [],
    "allowUnsafeCode": false,
    "overrideReferences": true,
    "precompiledReferences": [ "nunit.framework.dll" ],
    "autoReferenced": false,
    "defineConstraints": [ "UNITY_INCLUDE_TESTS" ],
    "versionDefines": [],
    "noEngineReferences": false
}
```

`.asmdef` files are strict JSON — no comments inside them. Unity generates the accompanying `.meta`
files on import; do not hand-author those.

`UnityEngine.TestRunner` and `UnityEditor.TestRunner` are **required** references, not decoration: per
§1, tests are discovered only from assemblies that reference `nunit.framework.dll` *together with* both
TestRunner assemblies. With `references: [MySky2.Core]` alone, Unity does not treat the assembly as a
test assembly and the Test Runner stays empty. `autoReferenced: false` keeps it out of player builds.

Because `SectorMath` is `internal` (§6.4) and the tests that exercise it live in this assembly,
`MySky2.Core` also carries `Assets/Scripts/MySky2.Core/AssemblyInfo.cs`:

```csharp
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MySky2.Core.Tests.EditMode")]
```

`System.Runtime.CompilerServices` is a BCL namespace, so `noEngineReferences: true` is unaffected by
this line.

**Why this split and not `Assembly-CSharp`:** the prompt requires "keep coordinate logic independent
of rendering and physics" and "do not proceed until tests pass". `noEngineReferences: true` turns
that requirement into a compile error rather than a code-review opinion, and it makes EditMode tests
run without engine initialisation (sub-second suite). Migration cost now is three small JSON files;
migration cost later is moving every script and re-binding every scene reference, so it is done first.

Note: `Assets/TutorialInfo/Scripts/Readme.cs` stays in `Assembly-CSharp` and is untouched. Unused
URP template content (`Assets/TutorialInfo/*`, `Assets/Readme.asset`) is **not** deleted as part of
this spec — that's a separate cleanup decision.

### 4.2 Folder layout

```
Assets/
  Scenes/
    SampleScene.unity            (untouched)
    GalaxyTest.unity             (new: rig + HUD, Stage 1)
  Scripts/
    MySky2.Core/                 (noEngineReferences)
      Coordinates/
        Vec3d.cs
        SectorCoord.cs
        GalaxyPosition.cs
        SectorMath.cs              (internal: SplitAbsolute; no public API)
        CoordinateConstants.cs
        Quatd.cs                   (Stage 5 only — not part of Stage 1)
      Galaxy/
        CellCoord.cs
        CellId.cs
        StarId.cs
        StarLocal.cs                (1/16-unit sector-local offset — §7.5)
        Hashing.cs
        IStarDensity.cs
        ConstantStarDensity.cs
        StarData.cs
        SectorStarCache.cs           (Stage 3 — API unspecified until then)
        StarProgression.cs
      Streaming/
        SectorStreamer.cs
        StreamDiff.cs
      Frames/
        FrameKind.cs
        CoordinateFrame.cs
        FrameGraph.cs
        PlayerState.cs
        FrameTransitionService.cs
    MySky2.Game/
      Rig/
        GalaxyDebugDriver.cs     (owns PlayerState + streamer, drives camera)
        FlycamInput.cs           (direct device polling)
        WarpController.cs        (warp + jump keys, typed sector entry)
        DebugHud.cs              (IMGUI overlay)
        SectorGizmos.cs          (editor-only gizmo drawing)
  Tests/
    EditMode/
      Coordinates/ (…)
      Galaxy/      (…)
      Streaming/   (…)
      Frames/      (…)
  Docs/
    prompt.txt
    mysky2-stage1-spec.md        (this file)
```

### 4.3 Naming convention (adopted for all later stages)

- Folders and namespaces are **feature-first** and mirror each other 1:1:
  `Assets/Scripts/MySky2.Core/Coordinates/Vec3d.cs` → `namespace MySky2.Core.Coordinates`.
- Root namespace prefix is `MySky2`. Unity-facing code lives under `MySky2.Game.*`, engine-free
  code under `MySky2.Core.*`, tests under `MySky2.Core.Tests.*`.
- Types are named plainly, no `Manager`/`Helper`/`System` suffixes. The physics-free suffix for
  double-precision primitives is a lowercase `d` (`Vec3d`, `Quatd`) to distinguish them from
  `Vector3`/`Quaternion` at a glance.
- `I` prefix only for real polymorphic seams (currently exactly one: `IStarDensity`).
- One public type per file, file name == type name.
- `readonly struct` for all value types; no public mutable fields.
- No `UnityEngine.Random`, `System.Random`, or any ambient/global RNG anywhere in `MySky2.Core`.

---

## 5. Constants

```csharp
public static class CoordinateConstants
{
    public const int    SectorSize          = 1000;   // units per sector edge
    public const int    CellsPerSectorAxis  = 10;      // 10 x 10 x 10 candidate star cells
    public const double CellSize            = 100.0;   // SectorSize / CellsPerSectorAxis
    public const double ViewDistance        = 5000.0;  // spherical, units
    public const int    SectorRadius        = 5;      // => 11 x 11 x 11 = 1331 active sectors
    public const double CellInsetFraction   = 0.10;   // star offset inset inside its cell
    public const double PopulationMargin    = 1.05;   // generate at 1.05x view distance (anti-churn)
    public const ulong  DefaultGalaxySeed   = 0x5EED_5EED_5EED_5EEDUL;
}
```

`SectorRadius` is a `const int` literal whose derivation is enforced by **test 37**
(`SectorRadius_MatchesViewDistanceDerivation`): `SectorRadius == Ceiling(ViewDistance / SectorSize)` and
`(2·SectorRadius + 1)³ == 1331`. This keeps "11" a consequence of view distance rather than a magic
number, matching the prompt's pair of constraints, while remaining a compile-time constant.

It cannot be *derived in code*, for two independent reasons. `Mathf.CeilToInt` is `UnityEngine`, and
`MySky2.Core` is `noEngineReferences: true` (§4.1), so it does not resolve at all. And a `const` cannot
call a method even in the BCL: using `Math.Ceiling` would demote `SectorRadius` — and `StarProgression.MaxRing`
in §8 — to `static readonly`, removing every constant-expression use in Stages 2–5 (attribute arguments,
array bounds, `case` labels). A test carries the guarantee instead, at the cost of one test.

### 5.1 Neighbourhood shape — SETTLED: cube is the data bound, sphere is the population truth

The prompt states two constraints that do not describe the same volume: an `11 × 11 × 11`
neighbourhood (a cube of half-extent 5 sectors = 5,500 units) and a 5,000-unit view distance (a
sphere). Resolution, now fixed:

- **Data bound = the cube.** `SectorStreamer` keeps all 1,331 sector records. This is required by the
  prompt and it is a **provable superset** of the sphere. The minimum distance from a player at local
  `L` to any point of a sector at offset `d` is
  `1000 · sqrt(Σ max(|dᵢ| − 1, 0)²)` — note `|d| − 1`, because a neighbouring sector touches the
  player's own sector. Any sector with `|dᵢ| ≥ 6` is therefore at least 5,000 units away, and because
  stars are inset ≥ 10 units inside their cells it is strictly more than 5,000. **Nothing visible can
  exist outside the cube.**
- **Population truth = the sphere.** A star is populated only when its real 3-D distance from the
  player is within `ViewDistance`, whatever sector it lives in.

The sphere is *not* redundant — measured over all 1,331 offsets:

| Offset class | Min distance from player | Ever within 5,000? |
|---|---|---|
| `(1,0,0)` … `(1,1,1)` (touching sectors) | `0` | always |
| `(5,0,0)` — face centre | `4,000` | yes |
| `(4,4,0)` — cube edge | `4,243` | yes |
| `(5,5,0)` — cube edge | `5,657` | **never** |
| `(5,5,5)` — cube corner | `6,928` (farthest point `8,660`) | **never** |

Consequences, all measured rather than estimated:

- **316 of 1,331 sectors (23.7%) can never hold a visible star** for *any* player local position. The
  72 offsets sitting exactly on the 5,000 boundary are excluded as well, because the 10-unit cell
  inset pushes their nearest possible star outside the view distance.
- At any given moment far fewer matter: **720** sectors are relevant at local `(0,0,0)`, **823** at
  `(500,500,500)`, **756** at `(999.99, …)` — roughly 54–62% of the cube.
- **`MaxRing` must be 5, not 3.** The 5,000 sphere has **1.53×** the volume of the ring-3 cube, so a
  ring-3 importance cap would leave the outer band of the view sphere permanently starless. Importance
  now spans rings `1…SectorRadius`, and the sphere is the exact cut.

Both properties become tests: `SectorRelevance_NeverExceedsCube` and
`NeverRelevantSectors_ContainNoVisibleStars` (§9).

---

## 6. Stage 1 — Coordinate foundation (implementation depth)

### 6.1 `Vec3d`

```csharp
namespace MySky2.Core.Coordinates;

public readonly struct Vec3d : IEquatable<Vec3d>
{
    public readonly double X, Y, Z;
    public Vec3d(double x, double y, double z);
    public static Vec3d Zero { get; }
    public double Length { get; }
    public double SqrLength { get; }          // no sqrt: the one every cull test uses
    public Vec3d  Normalized { get; }         // returns Zero for zero-length, never NaN

    public static double Distance(in Vec3d a, in Vec3d b);
    public static double SqrDistance(in Vec3d a, in Vec3d b);

    public static Vec3d operator +(in Vec3d a, in Vec3d b);
    public static Vec3d operator -(in Vec3d a, in Vec3d b);
    public static Vec3d operator -(in Vec3d a);
    public static Vec3d operator *(in Vec3d a, double s);
    public static Vec3d operator /(in Vec3d a, double s);

    // Value equality is exact (bitwise-value), never epsilon: tolerances belong to tests.
    public static bool operator ==(in Vec3d a, in Vec3d b);
    public static bool operator !=(in Vec3d a, in Vec3d b);
    public bool Equals(Vec3d other);
    public override bool Equals(object other);
    public override int GetHashCode();        // deterministic mix of the raw bits
    public override string ToString();        // invariant culture, "R" round-trip format
}
```

Rules: every `ToString` uses `CultureInfo.InvariantCulture` (the project may run under a comma-decimal
locale, which would otherwise corrupt logs and test messages). No epsilon comparisons inside the
type — tolerances belong to tests.

All three value types in §6 carry the **full equality surface** (`==`, `!=`, `Equals(T)`,
`Equals(object)`, `GetHashCode`). `IEquatable<T>` alone is not enough: without an `operator ==`, `a == b`
does not compile for a struct (test 8 depends on exactly that), and without `GetHashCode` the type
silently inherits the struct default — the first field's hash — the moment it becomes a dictionary key.
`GetHashCode` mixes `BitConverter.DoubleToInt64Bits` of each component through the same deterministic
`Mix64` used by `SectorCoord`, so no hash in this layer depends on a per-process seed.

### 6.2 `SectorCoord`

```csharp
public readonly struct SectorCoord : IEquatable<SectorCoord>
{
    public readonly int X, Y, Z;
    public SectorCoord(int x, int y, int z);

    public static SectorCoord FromAbsolute(in Vec3d absoluteUnits);   // via SectorMath.SplitAbsolute, see 6.4
    public Vec3d OriginInAbsoluteUnits { get; }                        // ((double)X*1000, ...)
    public SectorCoord Offset(int dx, int dy, int dz);                 // checked
    public int ChebyshevDistanceTo(in SectorCoord other);              // saturating; long intermediates

    public static bool operator ==(in SectorCoord a, in SectorCoord b);
    public static bool operator !=(in SectorCoord a, in SectorCoord b);
    public bool Equals(SectorCoord other);
    public override bool Equals(object other);
    public override int GetHashCode();       // deterministic mix; stable across processes
    public override string ToString();       // "S(-3, 0, 2)"
}
```

`GetHashCode` is a **deterministic integer mix**, not `System.HashCode`. `HashCode` draws a random
per-process seed, so equal values hash differently between runs — harmless for a `HashSet`, but it makes
hashes unreproducible in a debugger or a logged diagnostic, for no benefit. Two lines fix it:

```csharp
h = Mix64((ulong)(uint)X * 0x9E3779B1UL)
  ^ Mix64((ulong)(uint)Y * 0x85EBCA77UL)
  ^ Mix64((ulong)(uint)Z * 0xC2B2AE3DUL);
```

`Mix64` is the same finaliser the galaxy hash uses (§7.2), so this layer introduces no second
distribution to reason about. Nothing may depend on hash *order* for star identity — that is
`CellId`/`StarId` — so bucket order cannot influence generation.

**Overflow policy:** `Offset` uses `checked` arithmetic and throws `OverflowException` on int
overflow. `OriginInAbsoluteUnits` casts to `double` *before* multiplying. Reasoning:

> With `int` sectors the largest representable absolute coordinate is
> `2,147,483,647 × 1,000 ≈ 2.15e12` units. `double` represents all integers exactly up to `2^53 ≈
> 9.0e15`, so every sector origin and local offset converts to `double` with **zero** rounding, with
> ~3 orders of magnitude of headroom. A `long` sector index would allow coordinates beyond `9.0e15`
> where `double` can no longer distinguish adjacent integers — the extra range would be unusable
> precision. `int` is therefore the correct width, not merely the cheaper one.

`ChebyshevDistanceTo` is the deliberate exception to that policy: it computes each axis difference in
`long` (`(long)other.X - X`) *before* `Math.Abs`, because `Math.Abs(int.MinValue)` throws and the `int`
subtraction can overflow first. The result saturates at `int.MaxValue` rather than throwing, so a ring
query is total over the whole `int` domain. `Offset`, by contrast, fails loudly on purpose — a silently
wrapped sector index would corrupt every downstream cache, while a clamped *distance* only affects a
comparison that is already meaningless at `2.1e9` sectors. The asymmetry is intentional and carries a
dedicated test (`ChebyshevDistance_Saturates_AtIntExtremes`).

### 6.3 `GalaxyPosition`

Invariant, asserted in the constructor and after every mutation: `0 <= Local.X,Y,Z < 1000`.

```csharp
public struct GalaxyPosition : IEquatable<GalaxyPosition>
{
    public SectorCoord Sector { get; private set; }
    public Vec3d      Local  { get; private set; }      // always normalised: 0 <= axis < 1000

    public GalaxyPosition(SectorCoord sector, in Vec3d local);  // normalises if needed
    public static GalaxyPosition FromAbsolute(double x, double y, double z);
    public static GalaxyPosition FromAbsolute(in Vec3d absoluteUnits);

    public Vec3d  ToAbsoluteUnits();                     // sector * 1000 + local, in double
    public Vec3d  DeltaTo(in GalaxyPosition other);       // other - this; the only place this maths lives
    public double SqrDistanceTo(in GalaxyPosition other); // DeltaTo().SqrLength — no sqrt
    public double DistanceTo(in GalaxyPosition other);    // sqrt(SqrDistanceTo)

    public GalaxyPosition Offset(in Vec3d delta);        // normalises after add
    public SectorCoord SectorAt(int dx, int dy, int dz);

    public static bool operator ==(in GalaxyPosition a, in GalaxyPosition b);
    public static bool operator !=(in GalaxyPosition a, in GalaxyPosition b);
    public bool Equals(GalaxyPosition other);
    public override bool Equals(object other);
    public override int GetHashCode();
    public override string ToString();                   // "S(1,-2,0) + (345.20, 0.00, 999.90)"
}
```

Mutation is via `Offset`, not public setters (keeps the invariant unbreakable from outside).

`Equals`/`==` compare `Sector` and `Local` **exactly**, with no normalisation call: the constructor
invariant already makes every position canonical, so a given absolute point has exactly one
`(Sector, Local)` pair and exact comparison is sound. That is what lets test 8 assert round-trip
exactness with `==` instead of a tolerance.

### 6.4 Normalisation pseudocode (the heart of the maths)

```
Normalize(sector, local):
    x = local.X
    if (x < 0 || x >= 1000):
        shift = (int)Math.Floor(x / 1000.0)     # NOT integer division: must floor for negatives
        sector.X += shift
        local.X   = x - shift * 1000.0
    (repeat for Y, Z)
    # post-condition: 0 <= local.X < 1000 (guaranteed by construction; clamp -0.0 to 0.0)
```

`Math.Floor` is mandatory: C# `/` on negative ints truncates toward zero, so `-0.5 / 1000` as integer
division would give `0` instead of `-1`, misplacing the position by a whole sector. This is the single
most common bug in sector systems and gets a dedicated test.

`GalaxyPosition.FromAbsolute` and `SectorCoord.FromAbsolute` must **not** each carry their own copy of
that trick — it is the highest-risk line in the project, and two copies means two bug surfaces. Both
delegate to one internal helper:

```csharp
namespace MySky2.Core.Coordinates;

internal static class SectorMath
{
    /// Largest absolute coordinate that still has an int sector index: int.MaxValue * SectorSize.
    public const double MaxSplitMagnitude = 2_147_483_647_000.0;

    /// Splits one absolute axis into (sector index, local in [0, 1000)).
    /// Throws ArgumentException for NaN/Infinity, ArgumentOutOfRangeException beyond MaxSplitMagnitude.
    public static void SplitAbsolute(double value, out int sector, out double local);
}
```

```
SplitAbsolute(value):
    if (!double.IsFinite(value))      throw ArgumentException              # (int)Floor(NaN) is undefined
    if (|value| > MaxSplitMagnitude)  throw ArgumentOutOfRangeException
    shift  = Math.Floor(value / 1000.0)   # exact for |shift| < 2^43
    sector = (int)shift                   # safe: the guard above bounds it to int range
    local  = value - shift * 1000.0       # exact: shift*1000 is representable
    if (local == 0.0) local = 0.0         # normalise -0.0 -> +0.0 (test 27)
    # post-condition: 0 <= local < 1000
```

The domain guard is `int.MaxValue × 1000 ≈ 2.147e12` units — **not** `2^53` — because past that point
the *sector index* stops fitting in `int`, which is the binding constraint. Within the domain the ulp
reaches `2⁻¹² = 2.44e-4` units at the very edge: the cap `2,147,483,647,000 ≈ 2.147e12` sits **below**
`2^41 ≈ 2.199e12`, so the largest exponent the domain reaches is 40, and `2^(40−52) = 2.44e-4`. (`4.8e-4`
is the ulp of the next binade, `[2^41, 2^42)`, which the domain never reaches.) Sub-millimetre resolution
therefore survives everywhere a position is allowed to exist — 0.244 mm at the edge — which is precisely
the property test 22 asserts at `1e10` (ulp `1.9e-6` there).

`SectorMath` is `internal` deliberately: it is the highest-risk code in the project (§13 risk 2) and has
exactly one legitimate caller shape, so publishing it would invite the second copy §6.4 exists to prevent.
Tests 31–32 still reach it through the `InternalsVisibleTo` declared in §4.1, without widening the public
API.

### 6.5 Distance — one primitive, squared by default

```
DeltaTo(other):
    dx = ((double)other.Sector.X - (double)Sector.X) * 1000.0 + (other.Local.X - Local.X)
    dy = … ; dz = …
    return (dx, dy, dz)

SqrDistanceTo(other) = DeltaTo(other).SqrLength        # no sqrt — the default for every limit test
DistanceTo(other)    = Math.Sqrt(SqrDistanceTo(other))
```

`DeltaTo` is the **only** place this arithmetic exists; `DistanceTo`, `SqrDistanceTo` and the later
frame conversions all route through it. Widening each `int` to `double` *before* subtracting and
multiplying keeps the result exact for coordinate differences below `2^53` units.

**Squared distance is the default, not a convenience.** Every limit test in the project is a
comparison against a fixed radius (`ViewDistance²`, cell extent, the `SectorRelevance` closed form),
and comparing squares is both cheaper — no `sqrt` per star per frame, ~10.5k stars strictly inside
the view sphere (16.5k across every relevant sector) — and *more* exact, because the radius itself is
never rounded. `DistanceTo` exists for display
and logging; culling uses `SqrDistanceTo`.

### 6.6 Stage 1 tests (EditMode, all must pass)

Files: `Assets/Tests/EditMode/Coordinates/{Vec3d,SectorCoord,GalaxyPosition,SectorMath}Tests.cs`.

| # | Test | Expected |
|---|---|---|
| 1 | `FromAbsolute_AtOrigin` | `S(0,0,0)`, local `(0,0,0)` |
| 2 | `FromAbsolute_PositiveInsideFirstSector` | `(999.999, 0, 0)` → `S(0,0,0)` + local `999.999` |
| 3 | `FromAbsolute_ExactlyOnSectorBoundary` | `(1000, 0, 0)` → `S(1,0,0)` + local `0` |
| 4 | `FromAbsolute_NegativeJustBelowZero` | `(-0.5, 0, 0)` → `S(-1,0,0)` + local `999.5` |
| 5 | `FromAbsolute_NegativeBoundary` | `(-1000, 0, 0)` → `S(-1,0,0)` + local `0` |
| 6 | `FromAbsolute_NegativeWellBelow` | `(-1000.5, 0, 0)` → `S(-2,0,0)` + local `999.5` |
| 7 | `FromAbsolute_AllAxesNegative` | `(-1,-1,-1)` → `S(-1,-1,-1)` + local `(999,999,999)` |
| 8 | `RoundTrip_ToAbsoluteAndBack_IsExact` | 1000 random positions, `FromAbsolute(ToAbsolute()) == original` — exact, via the equality operators, not epsilon |
| 9 | `Offset_CrossesPositiveBoundary` | `S(0,0,0)+500` then `+600` → `S(1,0,0)` + `100` |
| 10 | `Offset_CrossesNegativeBoundary` | `S(0,0,0)+50` then `-100` → `S(-1,0,0)` + `950` |
| 11 | `Offset_LargeDelta_CarriesMultipleSectors` | `+12345.5` from local `0` → `S(12,0,0)` + `345.5` |
| 12 | `Offset_LargeNegativeDelta_CarriesMultipleSectors` | `-12000` from local `500` → `S(-12,0,0)` + `500` |
| 13 | `Offset_Zero_LeavesPositionUnchanged` | identity |
| 14 | `Invariant_LocalAlwaysInRange` | after 10,000 random offsets of magnitude up to 1e6, all axes in `[0,1000)` |
| 15 | `Offset_IsAdditive` | `p.Offset(a).Offset(b)` equals `p.Offset(a+b)` within **relative** `1e-15` of the larger coordinate magnitude; inputs pinned to `\|delta\| <= 1e6` (a flat absolute `1e-9` would fail at `1e9` coordinates, where one ulp is `1.2e-7`) |
| 16 | `DistanceTo_SameSector` | 3-4-5 triangle → `5.0` exactly |
| 17 | `DistanceTo_AdjacentSectors` | `S(0,0,0)+local(999,0,0)` → `S(1,0,0)+local(1,0,0)` = `2.0` exactly |
| 18 | `DistanceTo_AcrossOrigin` | origins `S(-1,0,0)`↔`S(1,0,0)` = **2000** exactly; `S(-1,0,0)`↔`S(0,0,0)` = **1000** exactly (the earlier "1000 across the origin" was arithmetic-wrong for ±1) |
| 19 | `DistanceTo_IsSymmetric` | `a.DistanceTo(b) == b.DistanceTo(a)` |
| 20 | `DistanceTo_ZeroForSamePosition` | `0.0` |
| 21 | `DistanceTo_TranslationInvariant` | shifting both endpoints by `+1,000,000` sectors yields identical distance |
| 22 | `Precision_SubMillimetreAtTenBillionUnits` | `ToAbsoluteUnits` of a `1e10`-magnitude position retains `0.001` resolution (the whole point of `double`) |
| 23 | `SectorOrigin_MatchesFromAbsolute` | `S(n).OriginInAbsoluteUnits == FromAbsolute(n*1000).ToAbsoluteUnits()` |
| 24 | `ChebyshevDistance_MatchesDefinition` | `S(0,0,0)↔S(-5,3,7)` → `7` |
| 25 | `SectorCoord_Offset_ThrowsOnOverflow` | `int.MaxValue + 1` → `OverflowException` |
| 26 | `SectorCoord_EqualityAndHashing` | equal coords equal & same hash; usable in `HashSet` |
| 27 | `Local_IsNeverNegativeZero` | `-0.0` normalises to `+0.0` (prevents `-0` in logs/HUD) |
| 28 | `Local_NeverEqualsOrExceedsSectorSize` | boundary value `1000.0` carried into sector |

Tests 29–37 cover the code the first draft left unguarded: `DeltaTo`, `SplitAbsolute`, the shared equality surface, and the `SectorRadius` derivation that §5 cannot enforce in code.

| # | Test | Expected |
|---|---|---|
| 29 | `SqrDistanceTo_MatchesSquaredDistance` | 1000 random pairs: `SqrDistanceTo == DistanceTo²` within 1 ulp; never negative, never NaN |
| 30 | `DeltaTo_IsAntisymmetric` | `a.DeltaTo(b) == -b.DeltaTo(a)` exactly, no tolerance |
| 31 | `SplitAbsolute_RejectsNonFinite` | `NaN`, `+∞`, `-∞` throw `ArgumentException` — never the silent `0` that `(int)Math.Floor(NaN)` produces |
| 32 | `SplitAbsolute_RejectsBeyondIntSectorRange` | `2,147,483,648,000` throws `ArgumentOutOfRangeException`; `2,147,483,647,000` is accepted |
| 33 | `RoundTrip_AtDomainEdge_IsExact` | `FromAbsolute(2147483647000.0 - 0.5)` round-trips exactly; the ulp there is `2.44e-4`, so sub-millimetre survives at the edge of the domain |
| 34 | `ChebyshevDistance_Saturates_AtIntExtremes` | `S(int.MinValue,0,0)`↔`S(0,0,0)` returns `int.MaxValue`, no `OverflowException` |
| 35 | `EqualitySurface_IsConsistent` | for all three types: `==`, `!=`, `Equals(T)`, `Equals(object)` and equal hashes agree; differing values report unequal |
| 36 | `GetHashCode_IsDeterministic` | equal instances hash identically, and `S(1,-2,3)` / `Vec3d(1,2,3)` match a **golden constant** recorded on first run, so any change to the mix shows up as a test diff |
| 37 | `SectorRadius_MatchesViewDistanceDerivation` | `SectorRadius == (int)Math.Ceiling(ViewDistance / SectorSize)` (5) and `(2*SectorRadius+1)^3 == 1331` — guards §5 against a later change to either constant |

Stage 1 is **not** done until all 37 pass in the Test Runner and the console is error-free.

---

## 7. Stage 2 — Procedural addressing (design)

### 7.1 Types

```csharp
public readonly struct CellCoord { public readonly byte X, Y, Z; }        // each 0..9
public readonly struct CellId   { public readonly SectorCoord Sector; public readonly CellCoord Cell; }

public readonly struct StarId   { public readonly CellId Cell; }          // stable, value-equal identity
```

`CellCoord` validates `0..9` in its constructor (throws `ArgumentOutOfRangeException`), so an invalid
cell can never be hashed.

All three carry the full Stage 1 equality surface (`IEquatable<T>`, `==`, `!=`, `Equals(object)`,
`GetHashCode`, decision 25). This is not ceremony: `StarId` is documented as *value-equal identity* and
test 12 puts it in a `Dictionary`, and a struct without `IEquatable<T>` boxes and compares by
reflection on every lookup.

### 7.2 Randomness: none — hash to unit, stateless

There is **no RNG type**. Every property is drawn from its own channel hash (§7.3), so nothing in
Stages 2–5 consumes a sequential stream. A stateful `Rng64` would be an unused type, and a *mutable
struct* is a footgun: `NextULong()` mutates `_state`, and C# copies a struct on every call unless it
is passed by `ref`, so `var r = MakeRng(); Foo(r); Bar(r);` silently forks the stream. Three Stage 2
tests existed only to describe that type; they are gone with it.

The one conversion actually needed is hash → `[0,1)`, which cannot be misused:

```csharp
public static class HashToUnit
{
    /// Exact: 53 mantissa bits, scale factor is a power of two, no state, no division.
    public static double FromHash(ulong h) => (h >> 11) * (1.0 / 9007199254740992.0);   // [0,1)
}
```

`(h >> 11)` is exact in `double` and `2⁻⁵³` is exact, so the result is precisely `k/2⁵³` — the same
value on every platform and runtime, unlike a fold over `System.Random` whose sequence is
implementation-defined.

`MySky2.Core` **cannot** reference `UnityEngine.Random` at all: `noEngineReferences: true` (§4) makes
that a compile-time guarantee, which is strictly stronger than the reflection-based test the first
draft proposed. That test is deleted, and there is now no `System.Random` call site to police either.

If a stream is ever genuinely required (a planet terrain walk in a later stage), it arrives then, as a
`ref`-passed struct **with a real caller** — not now.

### 7.3 Channelised hashing (critical design point)

```csharp
public static class Hashing
{
    private const ulong Golden = 0x9E3779B97F4A7C15UL;

    /// Absorb one value. Multiplication by an odd constant is a bijection mod 2^64,
    /// so for a fixed h no two distinct v can land on the same state.
    private static ulong Mix(ulong h, ulong v) => (h ^ v) * 0x100000001B3UL;

    /// SplitMix64 finaliser: the avalanche that makes adjacent channels independent.
    /// Also a bijection, so it cannot introduce a collision.
    private static ulong Avalanche(ulong z)
    {
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    public static ulong Hash(ulong galaxySeed, in SectorCoord sector, in CellCoord cell, ulong channel)
    {
        ulong h = Avalanche(galaxySeed + Golden);
        h = Mix(h, (ulong)(uint)sector.X);   // (uint) first, so -1 and +1 cannot collide
        h = Mix(h, (ulong)(uint)sector.Y);
        h = Mix(h, (ulong)(uint)sector.Z);
        h = Mix(h, (ulong)cell.X);
        h = Mix(h, (ulong)cell.Y);
        h = Mix(h, (ulong)cell.Z);
        h = Mix(h, channel);                 // CHANNEL is the freedom we need
        return Avalanche(h);                 // final avalanche
    }
}
```

The first draft called this the critical design point and then left `Mix` undefined, while the channel
constants `0x01`–`0x07` differ by a single bit — so channel independence rested entirely on an
unspecified finaliser. The function is now pinned down, and it has a provable property worth stating:
the channel is absorbed **last**, with `h` fixed, so `h ^ channel` is injective in `channel`, the
multiply is a bijection mod 2⁶⁴, and `Avalanche` is itself a bijection. Therefore **distinct channels
cannot collide for the same cell**, and the same argument shows `Hash` is injective in `galaxySeed` for
a fixed cell and channel. Channel independence is structural, not statistical — test 5 verifies the
property instead of hoping for it.

Channels are **named constants**, never sequential magic numbers:

```csharp
public static class HashChannel
{
    public const ulong Existence     = 0x01;
    public const ulong PositionX     = 0x02;
    public const ulong PositionY     = 0x03;
    public const ulong PositionZ     = 0x04;
    public const ulong Importance    = 0x05;
    public const ulong Radius        = 0x06;
    public const ulong SpectralClass = 0x07;
    // new properties append new constants; existing values remain stable forever
}
```

Each property is drawn from **its own independent hash**. This is why "use independent random values
for star characteristics and generation priority" is satisfiable: adding a `StarColor` property in a
later stage cannot perturb existing positions or importance, because it uses an unused channel rather
than an extra draw from a sequential stream.

### 7.4 Existence and density

```csharp
public interface IStarDensity
{
    /// Probability [0,1] that a cell contains a star. Constant today; galaxy shape later.
    double ProbabilityAt(in SectorCoord sector, ulong galaxySeed);
}

public sealed class ConstantStarDensity : IStarDensity   // returns e.g. 0.02
{
    public ConstantStarDensity(double probability);        // throws unless 0 <= p <= 1
}

public static class StarFactory
{
    public static bool Exists(in CellId id, ulong seed, IStarDensity density);
    public static StarData Create(in CellId id, ulong seed);      // assumes Exists
}
```

`galaxySeed` is part of the contract rather than of the implementation: `ConstantStarDensity` ignores
it, but shape noise (§9) must be able to depend on it without changing this interface.

`Exists` handles the density extremes explicitly instead of letting them fall through the comparison:

| Density | Result |
|---|---|
| `p <= 0` | `false`, without hashing |
| `p >= 1` | `true`, without hashing |
| `0 < p < 1` | `HashToUnit.FromHash(Hash(…, Existence)) < p` |
| `NaN` | throws `ArgumentException` |

The short-circuits matter: `p = 1` would otherwise lose roughly one cell in 2⁵³ to rounding, and a
future shape function returning `1.0000000001` must mean *always*, not *usually*. Values are never
silently clamped — a density outside `[0,1]` that is not 0- or 1-saturating is a caller bug, and
clamping would turn it into a galaxy that is subtly wrong instead of an exception that is obviously
right. `NaN` is the one case a comparison cannot catch (`x < NaN` is always false, so it would silently
produce an empty galaxy), hence the explicit throw.

### 7.5 Quantised positions (`StarLocal`)

Stars never move in the galaxy frame, so a star's position is a pure function of its identity and
belongs on a lattice, not on the continuum. Sector-local offsets are stored in **1/16 units** (decision
22):

```csharp
public readonly struct StarLocal : IEquatable<StarLocal>
{
    public const int UnitsPerUnit = 16;
    public const int CellUnits    = (int)(CoordinateConstants.CellSize * UnitsPerUnit);  // 1,600 = 100 units
    public const int SectorUnits  = CoordinateConstants.SectorSize * UnitsPerUnit;   // 16,000 = 1,000 units
    public const int InsetUnits   = 160;                     // 10 units — asserted against CellInsetFraction
    public const int SpanUnits    = CellUnits - 2 * InsetUnits;   // 1,280 = 80 units

    public readonly ushort X, Y, Z;                          // invariant: each < SectorUnits

    public StarLocal(ushort x, ushort y, ushort z);           // throws at 16,000
    public Vec3d ToLocalDouble();                             // (X * 0.0625, …) — exact

    /// The whole position formula, in integers. No floating point on this path at all.
    public static StarLocal ForCell(in CellCoord cell, ulong hx, ulong hy, ulong hz);
}
```

The `(int)` cast on `CellUnits` is mandatory, not stylistic: `CellSize` is a `double` constant, so the
product is a `double`, and CS0134 rejects a `const int` initialised from it. An explicit cast of a constant
whose value is in range *is* legal in a constant expression, and it keeps `CellUnits` derived from
`CellSize` rather than repeating `1600` as a second literal that could drift from it.

```csharp
// Uniform on [0, span) from the top 32 bits: no division, no rounding, cannot overflow
// ((h>>32) < 2^32, times 1,280 < 2^43).
static int MulHigh32(ulong h, int span) => (int)(((h >> 32) * (ulong)span) >> 32);

static ushort Axis(int cellAxis, ulong h) =>
    (ushort)(cellAxis * StarLocal.CellUnits + StarLocal.InsetUnits + MulHigh32(h, StarLocal.SpanUnits));
```

**Why 1/16 and not 1/8.** At 60° FOV and 720 lines one pixel spans `0.145 × distance` units, so 1/16 is
0.43 px at 100 units and 0.04 px at 1,000 — sub-pixel everywhere the camera can legally be. 1/8 is
0.86 px at 100 units, which only just holds. Both fit `ushort`; 1/16 costs one constant and doubles
the headroom.

**Why integers at all** — measured, not assumed:

| Property | Value |
|---|---|
| Fits `ushort` | 16,000 ≤ 65,535, so a sector up to **4,096 units** is representable (4× headroom on 1,000) |
| Exact in `double` | every `n/16` is a terminating binary fraction, so conversion both ways is lossless |
| Uniformity | the top-32-bit mapping is uniform to within `3e-7`; no modulo bias, no rejection loop |
| Distinct positions per cell | `1,280³` ≈ 2.1 × 10⁹ — intra-cell collisions cannot occur |
| Inset guarantee | **exactly** 10.0 units to the nearest border and 90.0 to the farthest, not `10.000000000000002` |

**Only static things are quantised.** Stars are static, so their positions become integers; the player
moves continuously, so `GalaxyPosition`/`Vec3d` stay `double`. That is why this is a simplification
rather than a trade-off: the continuous thing stays continuous. It also makes the hash → position path
floating-point-free, so "same seed, same galaxy" is structural rather than a property of IEEE-754
arithmetic. Only `Importance` and `Radius` still need `HashToUnit`.

A star is never closer than 10 units to a cell border, so two stars in orthogonally adjacent cells are
always at least **20 units** apart on the separating axis — unchanged from decision 10, now exact.

`StarData` (immutable, `readonly struct`). The position is **derived**, so the sector is stored once:

```csharp
public readonly struct StarData
{
    public readonly StarId       Id;          // sector + cell: the single source of truth
    public readonly StarLocal    Offset;      // sector-local, 1/16 unit
    public readonly double       Importance;  // [0,1], drives generation order
    public readonly double       Radius;      // placeholder scale, [0.5, 20] deterministic
    public readonly SpectralClass Spectral;   // 5 members, byte-backed

    /// Computed, never stored: the two copies of the sector cannot disagree.
    public GalaxyPosition Position => new(Id.Sector, Offset.ToLocalDouble());
}

public enum SpectralClass : byte { M = 0, K = 1, G = 2, F = 3, A = 4 }
```

Storing `Id` *and* a `GalaxyPosition` (as the first draft did) keeps two sectors that must agree with
nothing enforcing it — a bug in one path leaves a star whose `Id` says `S(3,0,0)` while its position
lives in `S(4,0,0)`, and every idempotence test still passes because both copies are deterministic.
Deriving `Position` removes the entire class of bug, and drops the struct from ~80 to ~48 bytes
(1.26 MB → 0.76 MB at 16,460 stars).

`SpectralClass` is an enum rather than a bare `int 0..4` because it is the only field that
`CellCoord`-style validation cannot reach.

### 7.6 Stage 2 tests

| # | Test | Expected |
|---|---|---|
| 1 | `SameSeedSameCell_ProducesIdenticalStar` | every field compares with `==` exactly — integer position, no tolerance — over 10 repeated calls |
| 2 | `DifferentSeed_ProducesDifferentStar` | over 1,000 cells, ≥99% differ in position or importance (a single pair is a 1-in-2⁵³ flake) |
| 3 | `DifferentCell_ProducesDifferentStar` | idempotent, not all-equal across cells |
| 4 | `GenerationOrder_DoesNotAffectResult` | 1,000 cells in 5 shuffled orders → every `StarData` compares `==` (now literally byte-identical) |
| 5 | `ChannelsAreIndependent` | over 10,000 inputs all 7 channels return distinct hashes — the structural property proved in §7.3 — and the quantised position is unchanged when only the importance channel's value varies |
| 6 | `Position_RespectsInsetMargin` | exact integer bounds: `cell*1600 + 160 <= axis < cell*1600 + 1440` for 10,000 stars; also asserts `InsetUnits` equals `CellInsetFraction * CellUnits` |
| 7 | `StarLocal_RejectsOutOfRange` | axis `16,000` throws `ArgumentOutOfRangeException`; a star can therefore never escape `[0,1000)` |
| 8 | `Exists_MatchesDensityOverLargeSample` | 100k *distinct* cells at p=0.02 → 2000 ± 200. σ = 44.3, so ±200 is ±4.5σ; do not tighten |
| 9 | `Exists_IsStable` | repeated queries agree for 1000 random cells |
| 10 | `ExistsHandlesDensityExtremes` | `p=0` → never (1,000 cells); `p=1` → always (1,000 cells); `NaN` throws |
| 11 | `CellCoord_RejectsOutOfRange` | `-1`, `10` throw |
| 12 | `StarId_EqualityAndHashing` | value equality; usable in `Dictionary` with the expected count; implements `IEquatable<StarId>` so no lookup boxes |
| 13 | `HashToUnit_InUnitInterval` | 1M draws in `[0,1)`, mean `0.5 ± 0.005`, never 64 identical consecutive outputs |
| 14 | `NegativeSectorCells_HashConsistently` | `S(-1,-2,-3)` stable and distinct from mirrored positive |
| 15 | `StarLocal_ConversionIsExact` | every `n/16` for `n` in `[0,16000)` round-trips through `double` exactly |
| 16 | `SectorUnits_FitsUshort` | `StarLocal.SectorUnits <= ushort.MaxValue` — guards decision 22 against a later sector-size change |

Stage 2 is **not** done until all 16 pass in the Test Runner and the console is error-free.

---

## 8. Stage 3 — Progressive generation (design)

```csharp
public static class StarProgression
{
    public const int MinRing = 1;                            // adjacent sectors always eligible
    public const int MaxRing = CoordinateConstants.SectorRadius;   // = 5 (see §5.1)

    /// Coarse gate: the ring at which a star of this importance becomes eligible.
    public static int  GenerationRingFor(double importance);   // MinRing + round(imp*(MaxRing-MinRing))
    public static bool WithinGenerationRing(int sectorRing, double importance);

    /// Exact gate: squared distance against the anti-churn margin (§5.1). Squared form per §6.5.
    public static bool WithinViewDistance(double sqrDistanceToPlayer, double radius);
}

public static class SectorRelevance
{
    /// Minimum possible distance from a player at `playerLocal` to any point of `sector`.
    /// g(d,L) = d*1000 - L  (d>0) | 0 (d==0) | L + (|d|-1)*1000  (d<0)
    public static double MinDistanceTo(in SectorCoord sector, in SectorCoord playerSector, in Vec3d playerLocal);

    /// True when the sector can hold a star inside the view sphere.
    public static bool CanHoldVisibleStar(in SectorCoord sector, in SectorCoord playerSector,
                                          in Vec3d playerLocal, double viewDistance);

    /// Currently relevant sector count (720–823 typical); drives HUD and the population loop.
    public static int CountRelevant(in SectorCoord playerSector, in Vec3d playerLocal,
                                    int radius, double viewDistance);
}
```

### 8.1 Ring gate semantics — SETTLED

`WithinGenerationRing` compares **sector ring ≤ threshold**. The ring is the Chebyshev distance in
sectors from the player's *current* sector to the star's sector, so it is always measured from the
player: a star's address is fixed, but its ring shrinks from 5 to 0 as the player closes on it. The player
never travels "through" a ring, and the gate is not a spatial boundary — it is an admissibility rule:
given how far away this star currently is and how important it is, may it exist yet?

```
GenerationRingFor(importance) = MinRing + round(importance * (MaxRing - MinRing))
    importance 0.0 -> 1        importance 1.0 -> 5

Eligible(sectorRing, importance) =
       sectorRing == 0                                    // own sector: always
    || sectorRing <= GenerationRingFor(importance)        // threshold = how far out it may exist
```

A larger threshold therefore means "exists from farther away": importance 1.0 stars exist from five
sectors out, unimportant ones only on approach. That is exactly the prompt's "important stars first, with
additional stars introduced as the player approaches", and exactly what Stage 3 tests 1 and 4 assert
(`importance 1 → ring 5`, `ImportantStarsAppearBeforeUnimportant`). The reverse comparison would make the
most important stars appear *last* and would contradict both.

**Ring 0 is always eligible.** `MinRing` is 1, so without this rule a star in the player's own sector
would need `importance >= 0.125` to exist at all — even though the sphere gate can never reject it (the
maximum distance inside one sector is `sqrt(3)·1000 ≈ 1,732 < 5,000`). The ring gate must never be the
reason a star beside the player is missing, and warping into a fresh sector therefore always shows its own
stars immediately.

The name `MinRing` is retained even though ring 0 also generates. It names the **threshold floor** for the
least important star; ring 0 is an admissibility exception to the threshold rule, not a second threshold.
A rename to `MinGeneratedRing` was considered and rejected: it would still need the ring-0 exception
explained beside it, so it buys no clarity for the churn in every Stage 3 test message.

| Star's current ring | importance 0.0 | importance 0.5 | importance 1.0 |
|---|---|---|---|
| 0 (own sector) | exists | exists | exists |
| 1 | exists | exists | exists |
| 2 | **no** | exists | exists |
| 3 | **no** | exists | exists |
| 4 | **no** | **no** | exists |
| 5 | **no** | **no** | exists |
| 6 | **no** | **no** | **no** (outside the cube) |

**Known behaviour, tuned later:** a star of importance ≈0 can still appear at ring 1, up to ~2,000 units
away. If that reads badly, the fix is a larger `MinRing` — a constant, which is exactly why the threshold
is a constant and not a curve. Decide during Stage 3 with eyes on the rig; nothing in Stage 1 depends on it.

The population rule applies three gates, cheapest first:

```
shouldPopulate(star) =
       SectorRelevance.CanHoldVisibleStar(star.Sector, player.Sector, player.Local, ViewDistance)  # cheap reject
    && StarProgression.WithinGenerationRing(ring, star.Importance)                                  # ordering
    && StarProgression.WithinViewDistance(player.SqrDistanceTo(star.Position), PopulationMargin * ViewDistance)   # exact
```

The **ring gate keeps decision 11's metric**: importance is expressed in sector rings, so important
stars appear first while unimportant ones wait until adjacent. The **sphere gate removes the corners
those rings over-reach** — a ring-3 corner star can be 6,928 units away, and a star two sectors out
along a face is only ~1,000 units away. Ring alone is a poor proxy for distance; ring + sphere is
both cheap and correct.

The extra margin (`1.05×`, i.e. generate at 5,250) prevents a star from being generated, dropped and
regenerated while the player hovers on the 5,000 boundary. Generation only ever *adds*, and the count
shown in the HUD uses the strict `ViewDistance`, not the margin.

Stability guarantee: generation is a pure function of `(seed, sector, cell)` and the cache never
mutates a stored `StarData`. A star that leaves the sphere is *not* deleted — it simply stops counting
as visible; if its sector later leaves the cube and the cache is discarded, regenerating it produces
bit-identical data. Nothing ever moves, changes identity, or comes back different, which is exactly
the prompt's stability requirement.

### Stage 3 tests

| # | Test | Expected |
|---|---|---|
| 1 | `Importance_DeterminesGenerationRing` | importance 0 → ring 1; 1 → ring **5**; monotonic across 1000 samples |
| 2 | `Approach_OnlyAddsStars` | walk a line from ring 5 → 0; generated id set is monotonically growing |
| 3 | `RegeneratedStar_IsIdentical` | drop cache entirely, regenerate, all fields bit-identical |
| 4 | `ImportantStarsAppearBeforeUnimportant` | at the outermost eligible ring (5), every populated star has importance above that ring's threshold |
| 5 | `GenerationThreshold_IsNeverLoosenedByOrder` | two different query orders produce identical final sets |
| 6 | `TotalGenerated_MatchesAnalyticCount` | for a fixed seed, count equals the closed-form expected count |
| 7 | `RingGateAlone_OverReaches_CornerStarNotPopulated` | importance 1.0, ring 3 corner star at `6,928` units → `WithinGenerationRing` true but **not** populated |
| 8 | `StarAt4999_IsPopulated` / `StarAt5001_IsNot` | the sphere cut is exact at the boundary |
| 9 | `MaxRing_CoversTheViewSphere` | sampling stars inside a 5,000 sphere never trips the ring gate (regression guard against reverting `MaxRing` to 3) |
| 10 | `StarWithinMargin_IsGeneratedOnce_ThenStable` | hovering at 5,050 units never regenerates; data stays bit-identical |
| 11 | `StarsBeyondViewDistance_AreNeverInVisibleSet` | 10,000 samples: no generated star reports `distance > ViewDistance` as visible |

---

## 9. Stage 4 — Sector streaming (design)

```csharp
public sealed class SectorStreamer
{
    public SectorStreamer(ulong galaxySeed, IStarDensity density, int radius = CoordinateConstants.SectorRadius);
    public SectorCoord Center { get; }
    public int         ActiveCount { get; }             // 1331 at radius 5
    public IReadOnlyCollection<SectorCoord> ActiveSectors { get; }

    /// Idempotent. Returns only the difference; never iterates intermediate sectors.
    public StreamDiff Update(in GalaxyPosition player);
}

public readonly struct StreamDiff
{
    public readonly IReadOnlyList<SectorCoord> Entered;
    public readonly IReadOnlyList<SectorCoord> Left;
    public readonly bool Changed;
    public static StreamDiff Empty { get; }
}
```

`Update` algorithm:

```
if player.Sector == Center and initialised: return Empty        # fast path, no work per frame
compute target set = { Center + (dx,dy,dz) : |dx|,|dy|,|dz| <= radius }
Entered = target - current            # set difference, O(1) amortised per sector
Left    = current - target
current = target; Center = player.Sector
return diff
```

Teleport correctness falls out of set difference: jumping 1,000 sectors yields one `Entered`/`Left`
diff of at most 1331+1331 entries instead of 1000 intermediate updates. Combined with lazy per-cell
generation (decision 13), *creating* a sector object is O(1) — it stores an index and an empty cache —
so a full neighbourhood rebuild on teleport is cheap and needs no frame spreading.

**Shape of the neighbourhood (settled in §5.1):** the cube stays — all 1,331 records — because it is
a provable superset of the 5,000-unit sphere, but only **316 sectors are permanently irrelevant** and
at any moment just **720–823** can hold a visible star. `SectorStreamer` therefore keeps the simple
cube implementation (matching the prompt's explicit `11 × 11 × 11`), while the *population loop* uses
`SectorRelevance.CanHoldVisibleStar` to skip the rest instead of iterating 1,331 dead slots per
frame. The cube is bookkeeping; the sphere is what gets generated. Neither the API nor the diff
semantics change — a teleport still produces one `StreamDiff`, and relevance is evaluated at build
of the entering set, not during the diff.

### Stage 4 tests

| # | Test | Expected |
|---|---|---|
| 1 | `InitialUpdate_Populates1331Sectors` | `ActiveCount == 1331` |
| 2 | `StationaryUpdate_ReturnsEmpty` | `Changed == false`, same instance reuse |
| 3 | `StepOneSector_EnteringIsFaceSlice` | moving +X: `Entered.Count == 121`, `Left.Count == 121` |
| 4 | `DiagonalStep_EnteringIsEdgeSlice` | `Entered.Count == 11` for a single-diagonal move |
| 5 | `CornerStep_EnteringIsSingle` | `Entered.Count == 1` |
| 6 | `TeleportFar_ProcessesOneDiffOnly` | jump 1,000 sectors: `ActiveCount` still 1331, `Entered ∩ Left == ∅` |
| 7 | `Teleport_DoesNotEnumerateIntermediates` | diff counts constant regardless of jump distance |
| 8 | `EnteredAndLeft_AreDisjoint` | set-theoretic check over 100 random moves |
| 9 | `Neighbourhood_MatchesFormula` | every active sector within Chebyshev radius |
| 10 | `NegativeSectors_StreamCorrectly` | move across origin repeatedly |
| 11 | `Update_IsIdempotent` | calling twice with same player returns `Empty` the second time |
| 12 | `LargePath_StaysWithinBounds` | 10,000 random steps: `ActiveCount` always exactly 1331, no leaks |
| 13 | `SectorRelevance_NeverExceedsCube` | every sector reporting `CanHoldVisibleStar == true` has `\|d\| ≤ 5` (the containment proof, 1,331 cases) |
| 14 | `MinDistance_MatchesBruteForce` | `MinDistanceTo` equals a sampled minimum over 10,000 points in the sector, within 1e-6 |
| 15 | `NeverRelevantSectors_ContainNoVisibleStars` | the **316** permanently-irrelevant offsets yield zero stars within `ViewDistance` across 50 seeds |
| 16 | `RelevantCount_AtKnownPlayerLocals` | 720 at `(0,0,0)`, 823 at `(500,500,500)`, 756 at `(999.99, …)` — the measured figures from §5.1 |
| 17 | `Relevance_IsMonotonicInPlayerLocal` | as the player moves toward a sector, its min distance never increases |

---

## 10. Stage 5 — Scale-space transitions (design)

### 10.1 Types

```csharp
public enum FrameKind { Galaxy = 0, StarSystem = 1, Planet = 2 }

public readonly struct CoordinateFrame
{
    public readonly FrameKind Kind;
    public readonly FrameKind? Parent;                 // null for Galaxy
    public readonly Vec3d OriginInParent;              // parent units
    public readonly Quatd RotationInParent;
    public readonly double ChildUnitsPerParentUnit;    // planet: 1000 => finer resolution

    /// p_parent = OriginInParent + RotationInParent * (p_child / ChildUnitsPerParentUnit)
}

public readonly struct PlayerState
{
    public readonly FrameKind Frame;
    public readonly Vec3d LocalPosition;               // in Frame's units
    public readonly Quatd Orientation;                 // in Frame's space
}

public sealed class FrameGraph
{
    public void Register(in CoordinateFrame frame);
    public CoordinateFrame Get(FrameKind kind);
    public Vec3d   ConvertToParent(FrameKind from, in Vec3d childPos);
    public Vec3d   ConvertFromParent(FrameKind from, in Vec3d parentPos);   // exact inverse
    public Vec3d   Convert(FrameKind from, FrameKind to, in Vec3d pos);     // via Galaxy anchor
    public Quatd   ConvertOrientation(FrameKind from, FrameKind to, in Quatd rot);
    public Vec3d   DeepestCommonAncestorPath(...);                          // helper for 3+ levels
}

public sealed class FrameTransitionService
{
    /// Re-expresses the player in another frame; logical position preserved.
    public bool TryTransition(in PlayerState current, FrameKind target, out PlayerState result);
}
```

Default frame table for the prototype (deliberately not astronomical — the prompt says prioritise
stability):

| Frame | Parent | Origin in parent | Rotation | ChildUnitsPerParentUnit |
|---|---|---|---|---|
| Galaxy | — | — | identity | — |
| StarSystem (test system) | Galaxy | derived from a chosen star's `GalaxyPosition.ToAbsoluteUnits()` | deterministic yaw | 1.0 (1:1 for now) |
| Planet (test planet) | StarSystem | a point inside the system | deterministic tilt | 1000.0 (1 system unit = 1000 planet units) |

Non-identity scale on the planet frame is intentional: with a 1:1 planet frame, the reversibility
tests would pass trivially and prove nothing.

### 10.2 Reversibility contract

```
Convert(A→B, p) then Convert(B→A, p') == p  within 1e-9 * max(1, |p|)
```

"Seamless" is defined for this prototype as: **logical position and orientation are preserved
exactly** (within tolerance); the *rendered* representation may change scale instantaneously (a
visual snap), which is accepted because graphics are out of scope. The camera re-parents to the new
frame origin and keeps its float transform near zero, so no jitter is introduced.

### Stage 5 tests

| # | Test | Expected |
|---|---|---|
| 1 | `GalaxyToStarSystem_PreservesPosition` | converted position, converted back, matches within 1e-9 relative |
| 2 | `GalaxyToStarSystemToGalaxy_RoundTrip` | identity over 1000 random positions |
| 3 | `Orientation_PreservedAcrossTransition` | forward vector equal within 1e-9 |
| 4 | `NestedRoundTrip_GalaxySystemPlanet` | 3-level round trip within tolerance |
| 5 | `ScaleAppliedCorrectly` | 1 system unit == 1000 planet units |
| 6 | `RotationAppliedCorrectly` | known case: 90° yaw maps +X to +Z |
| 7 | `InverseFrame_UsesInverseRotation` | `ConvertFromParent(ConvertToParent(p)) == p` |
| 8 | `Transition_DoesNotDependOnHistory` | same state reached via different frame paths is identical |
| 9 | `Quatd_Normalization` | repeated multiplies stay unit-length within 1e-12 |
| 10 | `UnknownFrame_IsRejected` | unregistered target returns `false`, leaves state untouched |
| 11 | `TestSystem_HasDeterministicPlanets` | planet count/positions stable for a fixed seed |

---

## 11. Debug rig (Play mode visualisation)

### 11.1 Scene

`Assets/Scenes/GalaxyTest.unity` — new scene, added to build settings (index 0), `SampleScene` left
untouched. Three objects:

| Object | Requirement |
|---|---|
| `Main Camera` | Tag `MainCamera`; position `(0, 0, -10)`; `UniversalAdditionalCameraData` present with defaults; carries `FlycamInput`, `DebugHud`, `SectorGizmos` |
| `Directional Light` | Default directional light, unmodified |
| `GalaxyDebugRoot` | Empty transform at origin; carries `GalaxyDebugDriver` and `WarpController` |
| Global Volume | Inherited from the URP template; not required by this spec — keep it if present |

Rules:

- The camera must never hold an absolute galaxy position. It is parented to the current frame and driven
  in float units near zero (§1 research note, §11.4).
- `GalaxyTest.unity` is added to Build Settings at index 0. `SampleScene` may keep or lose its build
  entry — either is fine — but the scene file itself is not modified.
- A new scene, not a duplicate of `SampleScene`, so no template content is carried in accidentally.
- `noEngineReferences: true` on `MySky2.Core` is the entire enforcement mechanism for "coordinate logic
  stays independent of rendering and physics". If it is ever flipped to make something compile, that
  change must be reported, because it silently voids a core prompt requirement.

No GameObject is created per star (prompt requirement). Stars exist only as `StarData` in caches and
as gizmo markers.

### 11.2 Controls (direct device polling, no asset changes)

| Input | Action |
|---|---|
| `W A S D` | Thrust forward / strafe left / back / strafe right |
| `Mouse X/Y` (held RMB or free) | Yaw / pitch, **world-up locked** (no roll, no pitch past ±89°) |
| `Space` / `Left Ctrl` | Ascend / descend |
| `Shift` | Boost ×10 |
| `Mouse wheel` | Adjust base speed (1 → 10,000 units/s, logarithmic) |
| `Tab` | Toggle HUD |
| `G` | Cycle gizmos: off → cell grid → 5,000-unit view sphere → both |
| `F5` | Warp to the sector typed into the HUD field |
| `F6` / `F7` | Jump +50 / −50 sectors on the current heading axis (fast streaming/teleport test) |
| `F8` | Cycle frame: Galaxy → StarSystem → Planet → Galaxy (Stage 5) |
| `F9` | Reset to galaxy origin, seed unchanged |

Warp keys are always compiled in (decision 19) — this is a prototype demo scene, not a ship build.

### 11.3 HUD (IMGUI, `OnGUI`)

One panel, monospace, `StringBuilder` reused each frame (no per-frame string garbage):

```
MySky2 — coordinate prototype          seed 0x5EED5EED5EED5EED
Sector        S(  3, -1,   0)          local  ( 345.20, 512.00, 999.90 )
Absolute      ( 3345.20, -488.00, 999.90 )      frame  Galaxy
Active        1331 sectors   relevant 823  entered 121  left 121
Speed         100 u/s        fps 143        stars 118 visible / 402 cached
Warp sector   [  12,  -3,   0 ]  (type, F5)   F8 frame  F9 reset
```

Fields required by the prompt's "provide debug output": sector, local, absolute, active-sector count,
entered/left counts from the last `StreamDiff`, current frame, generated star count.

### 11.4 Gizmos (`SectorGizmos`, editor-only `OnDrawGizmos`)

- **Sector grid:** wire cubes for the current sector (white) and the ±1 ring (dim), ±2 ring (dimmer).
  Full 11³ is 1,331 cubes — too noisy, so draw `±1` as solids/edges and the outer bound as a single
  wire cube plus the `SectorRadius` stated in the HUD.
- **Cell grid:** 10×10×10 light-grey wire box for the current sector only (`G` cycles this on).
- **View sphere:** wire sphere of radius `ViewDistance` (5,000) centred on the player (`G` cycles this
  on). This is the visual check for §5.1 — every star marker must sit inside it, and the dead corners
  of the 11³ cube visibly hold nothing.
- **Stars:** octahedral markers at `StarData.Position`, coloured by `SpectralClass`, sized by
  `Importance`. Because everything is camera-relative and within a few thousand units, float gizmo
  maths is safe (0.0005-unit precision at 5,000 units).
- Colour legend in the HUD.

Note: `Gizmos` only renders in the Scene view, never in a build, so nothing here can leak into a
shipped frame.

---

## 12. Test strategy and the gate

- **Automated:** NUnit EditMode tests in `MySky2.Core.Tests.EditMode`, one test class per unit under
  test. Suite must be green in the Test Runner before the next stage starts (prompt requirement).
- **Tolerance policy:** exact equality for integer/sector maths and for round-trips that cannot
  round; relative `1e-9` only where rotation/scale division occurs. Epsilon is never used to hide a
  bug — every tolerance is justified in a comment.
- **Randomised tests** use a fixed local seed per test (never `DateTime.Now`, never `Guid`), so a
  failure is reproducible.
- **Manual Play-mode checklist** (run after each stage's tests pass):

  - [ ] Enter Play mode in `GalaxyTest`; console shows no errors or warnings.
  - [ ] HUD numbers update smoothly; local X/Y/Z always display within `0.00–999.99`.
  - [ ] Flying +X across a sector boundary increments `Sector.X` exactly once and wraps `local.X`
        to a small value — no jump, no double-count, no flicker in the HUD.
  - [ ] Flying the same boundary backwards decrements `Sector.X` once and shows `local.X` near
        `999.99`.
  - [ ] `entered` / `left` show `121` for a face slice, `11` for an edge, `1` for a corner.
  - [ ] `F5` warp to a distant sector: `Active` stays 1331, entered/left ≤ 2662, no frame-rate hitch.
  - [ ] Gizmos follow the camera without visible jitter at maximum speed.
  - [ ] With the view sphere drawn (`G`), **every** star marker sits inside the 5,000-unit wire sphere
        — no marker ever appears in a cube corner.
  - [ ] HUD `relevant` reads ~720 at the centre of a sector and ~823 near a sector corner, and never
        exceeds 1331.
  - [ ] Camera world position never exceeds ~1000 units from origin (verify via Gizmo/Scene view).
  - [ ] Stopping and re-entering Play mode regenerates the identical star layout (`stars` count and
        HUD star markers unchanged for the same sector).

### 12.1 How the suite is run

**Primary path — MCP editor bridge** (connected, `run_tests` available per §1): run the EditMode platform
only. Expected result for Stage 1: **37 passed, 0 failed, 0 skipped, 0 inconclusive.**

**Fallback path — batchmode.** The editor must be closed first: a second Unity instance holding the
project lock will fail the run.

```bash
"C:/Program Files/Unity/Hub/Editor/6000.3.17f1/Editor/Unity.exe" \
  -batchmode -projectPath . \
  -runTests -testPlatform EditMode \
  -testResults Logs/editmode-results.xml \
  -logFile -
```

- That editor path is the one installed on this machine. If it is missing, resolve it rather than
  pinning a different version.
- `Logs/editmode-results.xml` is a build artefact, not source.
- Batchmode is **not** a substitute for the MCP run when the bridge is available: the bridge uses the
  live editor and surfaces compile errors in the Console, which batchmode reports only in the log.

**What counts as failure:** any failed test, any skipped test, any compile error, or any Console
warning. §6.6's bar is a green suite **and** an error-free console; a warning is not green.

---

## 13. Risks

1. **~~11×11×11 vs a 5,000-unit sphere.~~ RESOLVED — see §5.1.** Cube = data bound (a provable
   superset, and literally what the prompt asks for), sphere = population truth, `MaxRing` raised 3 → 5
   so the view sphere has no starless outer band. **Residual cost accepted:** 1,331 sector records
   exist while at most 823 can matter; each is an index plus a lazily-filled cache, so the bookkeeping
   is cheap.
2. **`Math.Floor` vs integer division** on negative coordinates — covered by tests 4–7, but it is the
   highest-risk line of code in Stage 1.
3. **Domain reload wipes caches.** Acceptable by decision 14 (deterministic regeneration); no user-
   visible effect beyond a re-generation cost on the first frame after a script edit.
4. **HUD allocation.** `OnGUI` is called multiple times per frame (Layout/Repaint); the HUD must not
   allocate per call or it will spike the profiler and mislead later performance work.
5. **`noEngineReferences` friction.** If any coordinate type ever needs `Vector3` (e.g. a quick
   `Physics.Raycast` test), it must go in `MySky2.Game`, not `MySky2.Core`. Expect this to come up
   once visuals arrive; the adapter boundary is the answer.
6. **Frame scale is arbitrary (1:1000 planet).** Chosen only so reversibility tests are non-trivial.
   Revisit when real planet sizes are decided.
7. **Star `Radius` and `SpectralClass` are placeholders** with no visual meaning yet; they exist to
   prove channel-independent characteristics generation.

### 13.1 Accepted gaps (recorded, not fixed)

| Gap | Why accepted |
|---|---|
| No direct `Vec3d` operator tests (add/subtract/scale/divide), no zero-length `Normalized` test, no `ToString` culture test | The 37 tests gate every behaviour Stages 2–5 depend on, and the operators are exercised transitively by every position test |
| `Vec3d.operator /` at `s == 0` yields `Infinity`/`NaN` with no guard, unlike `Normalized` | No caller divides by zero in Stages 1–5; a guard now would mask a caller bug instead of surfacing it |
| No performance budgets (suite duration, per-frame allocation, culling cost) | Stage 1 has no per-frame work beyond the HUD, so a budget would be invented rather than measured |
| No git checkpoint plan | The project is not a git repository, so a plan has nothing to attach to |
| `SectorStarCache` appears in the §4.2 layout with no specified API | It belongs to Stage 3; specifying it now would design it without its consumer |

## 14. Explicitly out of scope

- Rendering stars as meshes, skyboxes, nebulae, post-processing, or any art. `artStyle.txt` stays
  unrepresented by any spec until a dedicated art/visual-systems spec is written before Stage 5 (the
  first stage that renders anything); the Stage 1 HUD and gizmos stay neutral grey/monospace so a debug
  reading is never mistaken for a visual decision.
- Physics, collisions, gravity, orbital motion.
- Actual galaxy shape / density falloff (constant placeholder only, behind `IStarDensity`).
- Save/load, persistence, or editor authoring tools for stars.
- Real astronomical scales or real star catalogues.
- Ship model, cockpit, audio, UI beyond the debug HUD.
- Multiplayer, jobs/Burst, ECS.
- Modifying `SampleScene`, `Assets/TutorialInfo/*`, `Assets/Readme.asset`, or `InputSystem_Actions`.

## 15. Work order after approval

1. Create the three asmdefs (§4.1, including the TestRunner references and `autoReferenced: false`), the
   `AssemblyInfo.cs` holding `InternalsVisibleTo`, and the folder skeleton; confirm Unity compiles and the
   Test Runner shows the new assembly. *(No behaviour yet — a checkpoint you can inspect.)*
2. Implement `Vec3d`, `SectorCoord`, `GalaxyPosition`, `SectorMath` (internal) and their 37 tests.
   `Quatd` is deliberately **not** in Stage 1 — rotation is first needed by child frames in Stage 5 and
   is specified there, so it is not designed without a consumer.
3. Run the suite per §12.1; report pass/fail counts and any failures verbatim.
4. Build `GalaxyTest` per §11.1 and implement the rig under `Assets/Scripts/MySky2.Game/Rig/`
   (`FlycamInput`, `DebugHud`, `SectorGizmos`, `GalaxyDebugDriver`, `WarpController`). Walk the §12 manual
   checklist and report it item by item.
5. **Stop for review before Stage 2** (prompt: do not build everything at once).

The rig is part of Stage 1, not a later stage. Decisions 3, 4 and 19 already make the flyable rig the
visible proof of correctness, and both the §12 checklist and the §16 definition of done depend on it
existing. Building the maths first and the rig second is the order; deferring the rig is not an option.

Each later stage begins only after the previous stage's suite is green and the manual checklist has
been walked.

---

## 16. Reporting and definition of done

The agent reports the following at the Stage 1 checkpoint. Stage 1 is not done until every row is
satisfied.

| Report item | Required content |
|---|---|
| Files created | Exact paths grouped by assembly; confirm nothing outside `Assets/Scripts/MySky2.*`, `Assets/Tests/EditMode`, `Assets/Scenes/GalaxyTest.unity` and `Assets/Docs` changed |
| Corrections applied | One line each for the five spec-review fixes: the `CellUnits` cast (§7.5), the `SectorRadius` const + test 37 (§5), the test asmdef's TestRunner references (§4.1), the `2.44e-4` ulp (§6.4), and `InternalsVisibleTo` (§4.1) — or the deviation and why |
| Test result | Passed / failed / skipped counts, plus any failure verbatim (test name, message, stack) |
| Console | Error and warning counts after the final compile |
| Untouched files | Explicit confirmation that `SampleScene`, `Assets/TutorialInfo/*`, `Assets/Readme.asset`, `Assets/InputSystem_Actions.inputactions` and `ProjectSettings/*` are unmodified |
| Deviations | Anything implemented differently from this document, with reasoning |

**Definition of done for Stage 1:**

1. Three asmdefs exist per §4.1; Test Runner lists `MySky2.Core.Tests.EditMode`.
2. `Vec3d`, `SectorCoord`, `GalaxyPosition` and `SectorMath` implemented per §6.
3. 37/37 tests pass, none skipped (§12.1).
4. Console: 0 errors, 0 warnings.
5. `GalaxyTest` scene exists per §11.1 and enters Play mode with camera, HUD and gizmos working (§15
   step 4).
6. The manual Play-mode checklist in §12 walked and reported item by item.
7. **Stop.** No Stage 2 code.
