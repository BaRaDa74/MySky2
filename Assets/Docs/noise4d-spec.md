# MySky2 — 4D Noise Function Spec

**Status:** Draft, awaiting approval. No code written yet.
**Source request:** interview session, 2026-12-09 (verbatim intent in §1).
**Scope:** one reusable, deterministic 4D gradient-noise function in `MySky2.Core`, plus a
minimal IMGUI probe that draws one slice of it. Nothing else.
**Deliverable after approval:** `Noise4D.cs`, its EditMode tests, and the probe overlay.
Then stop for review.

---

## 1. The request, and what it actually means

> "i just want to save an idea for this project. im thinking of adding a overlay system for how
> factions can own different star systems over time. this would be procedurally generated via a
> noise overlay at amaybe a lower grid resolution than the sectors and the sectors interpolate
> gradient change depending on game time. this would probably be a form of 4d gradient or simplex
> noise. there could multiple gradients also with a seed value for different play throughs"

In interview the request was narrowed deliberately. The faction/ownership layer is **not** part of
this document and **must not** be designed or built here. What is wanted is the primitive that
layer would need, expressed generically:

> "because this may be used for many things i think this function should be able to be called with
> perameters generated seperatly. we dont define the system externaly, we just ask for whatever
> value from a noise given a set of coordinates and seed values. this way we can use it to generate
> values for other things easily. dont construct the ownership system just this function"

So the deliverable is a **pure function**: give it a position in 4D, a seed, and scaling
parameters, and it returns one value. It knows nothing about factions, sectors, stars, time, or
territory. Everything about *what the value means* stays with the caller.

The fourth dimension is what makes it useful for the original idea: a caller that passes elapsed
game time as `w` gets a field that evolves instead of one that is frozen. A caller that passes a
constant `w` gets a static field. A caller that passes a spatial axis as `w` gets a completely
different structure. The function does not care which.

### 1.1 What "gradient noise" means here

Four-dimensional **Perlin gradient noise**: an integer lattice, one pseudo-random gradient per
lattice corner, the dot product of that gradient with the offset from the corner to the sample
point, and a smooth interpolation between the sixteen corner contributions of the containing
4D cell.

The specific variant chosen in interview is the **cheapest defensible one**: axis-aligned
`±eᵢ` gradients (a unit vector along one of the four axes, or its negative), selected from a
32-bit hash. There is no gradient table to build, no normalisation per corner, and no
trigonometry. The cost is lower contrast and some structural symmetry, both of which are
documented in §13 rather than hidden.

---

## 2. Verified project baseline

Measured against the live project, not assumed.

| Fact | Value |
|---|---|
| Unity | 6000.3.17f1 (Unity 6.3) |
| `MySky2.Core` asmdef | `noEngineReferences: true`, `"references": []` — **no `UnityEngine`, no `Mathf`** |
| Packages | **No new packages.** `com.unity.mathematics` is not installed and must not be added |
| Existing RNG policy | No `UnityEngine.Random`, no `System.Random` anywhere in Core (§7.2 of the stage spec) |
| Existing hash primitives | `HashMix.Mix64`, `Hashing`, `HashChannel`, `HashToUnit` — all 64-bit, all in `MySky2.Core` |
| Existing precision convention | **All `double`.** `Vec3d`, `GalaxyPosition`, `StarLocal` (integer), `SectorMath` |
| Coordinate constants | `SectorSize = 1000`, `CellsPerSectorAxis = 10`, `ViewDistance = 5000`, `SectorRadius = 5` |
| Test framework | `com.unity.test-framework` 1.6.0, EditMode assembly `MySky2.Core.Tests.EditMode` exists |
| Current suite | **93 tests, 93 passed, 0 failed, 0 skipped** (`production-status.md` §1) |
| Rig | `GalaxyTest.unity`, `MySky2.Game/Rig/*`; direct Input System polling; `DebugHud` owns `Tab` and `G` |
| Git | not a repository — no commits, no push |

### 2.1 Why this cannot reuse the existing hashing as-is

`Hashing.Hash` is 64-bit and channelised for **star identity**: it absorbs a `SectorCoord`, a
`CellCoord` and a `ulong` channel. Its contract is "same cell, same channel, same value" — not
"arbitrary lattice corner, arbitrary seed". Reusing it would mean widening `HashChannel` with
noise entries, which conflates two unrelated identity spaces and invites a future channel
collision. Noise therefore gets its **own 32-bit mix** (§6.2), which is also what the
`uint seed` decision requires: a 64-bit path truncated to 32 bits would throw away most of the
input entropy for no benefit.

---

## 3. Decisions taken (from interview)

| # | Question | Decision |
|---|---|---|
| D1 | Purpose | **Core data + gameplay queries.** A deterministic API other systems read; the probe is only a look-check |
| D2 | Ownership representation | **Deferred.** Explicitly "isn't important" at this stage; this document does not model ownership at all |
| D3 | Spatial domain | **Full 3D** (plus time as the 4th axis). No 2D plane assumption anywhere in the primitive |
| D4 | Time behaviour | **Continuous slow drift** — achieved by the caller passing a float `w`; the function has no clock |
| D5 | Overlay grid resolution | **4 sectors per coarse cell** — recorded as caller intent, exposed only as the probe's serialized `sectorsPerCell = 4` |
| D6 | Noise family | **4D gradient (Perlin) noise** |
| D7 | Faction count / roster | **Out of scope.** The function takes a `uint` seed per call; rosters belong to a future system |
| D8 | Seed source | **Supplied with the query**, per call. No seed is stored, cached or implied |
| D9 | API output | **Scalar only.** No gradient/derivative, no vector return |
| D10 | Octaves | **Single octave, caller-parameterised.** Frequency and amplitude are arguments; no fBm type |
| D11 | Precision | **float throughout** (see the Core policy change in §8) |
| D12 | Output range | **Unsigned `[0,1]`** at unit amplitude; `[0, amplitude]` otherwise |
| D13 | Parameter semantics | **All parameters caller-supplied** (coordinates, seed, frequency, amplitude); the `[0,1]` contract is documented for the unit-amplitude case only |
| D14 | Lattice-point degeneracy | **Document + test, change nothing.** Perlin is exactly 0 at lattice corners; the mapping sends that to 0.5 |
| D15 | Determinism | **Design intent, not a bit-exact contract.** No RNG, no global state, no allocation; cross-platform bit equality is not promised |
| D16 | Seed width | **32-bit `uint`**, with its own mixing |
| D17 | Gradient set | **Hashed axis-aligned `±eᵢ`** — cheapest option, axial bias accepted and documented |
| D18 | On-screen proof | **IMGUI noise texture** — a static slice under a key, no animation |
| D19 | Ownership idea in this doc | **Not included.** Noise function only |
| D20 | Float vs Core convention | **Make Core float-friendly** — this is the first float API in Core; existing double types are untouched |
| D21 | API shape | **Static method, all arguments**, no params struct, no instance |
| D22 | Demo behaviour | **Static slice generated on key press** at the player's position |
| D23 | Performance envelope | **Main-thread only, allocation-free.** No thread-safety or Burst promise |

---

## 4. Scope

### 4.1 In scope

1. `Assets/Scripts/MySky2.Core/Noise/Noise4D.cs` — one public static class, one public method.
2. `Assets/Tests/EditMode/Noise/Noise4DTests.cs` — EditMode tests per §10.
3. `Assets/Scripts/MySky2.Game/Rig/NoiseSliceProbe.cs` — IMGUI overlay drawing one slice,
   toggled with `N`.
4. One component added to `GalaxyTest.unity`.

### 4.2 Explicitly out of scope

- **Any ownership, faction, diplomacy, or territory type, field, enum or query.** Not even a
  placeholder. The primitive is the deliverable.
- Fractal/octave summation, domain warping, ridged or billow variants, turbulence.
- Seamless tiling / periodic noise.
- Gradient or derivative output, noise-driven normals, noise-driven colour ramps.
- Rewriting any existing double API into float.
- Jobs, Burst, `NativeArray`, compute-shader, or GPU noise.
- Changes to `SectorStarCache`, `StarFactory`, `Hashing`, `HashChannel`, `StarProgression`,
  `SectorGizmos`, `DebugHud`, `FlycamInput`, or `MySky2.Core`'s asmdef.
- HUD rows, new keybindings inside existing components, tuning UI beyond the probe's fields.
- New packages.

---

## 5. API

```csharp
namespace MySky2.Core.Noise
{
    /// <summary>
    /// Deterministic 4D Perlin gradient noise with hashed axis-aligned gradients. Pure function:
    /// no state, no allocation, no engine dependency. See Assets/Docs/noise4d-spec.md.
    /// </summary>
    public static class Noise4D
    {
        /// <summary>
        /// Samples one octave of 4D gradient noise.
        ///
        /// Coordinates are scaled internally by <paramref name="frequency"/> before the lattice is
        /// entered, so a caller never pre-multiplies by hand.
        ///
        /// Returns a value in [0, amplitude]; with amplitude 1 the result is in [0, 1] and the
        /// midpoint 0.5 is "no displacement". Exactly on a lattice corner the raw noise is 0 and the
        /// result is therefore exactly 0.5 * amplitude (see §7.4).
        /// </summary>
        /// <exception cref="ArgumentException">
        /// Any coordinate, frequency or amplitude is NaN or infinite.
        /// </exception>
        /// <exception cref="ArgumentOutOfRangeException">
        /// frequency &lt;= 0, or any scaled coordinate magnitude exceeds
        /// <see cref="Noise4D.MaxLatticeMagnitude"/>.
        /// </exception>
        public static float Sample(
            float x, float y, float z, float w,
            uint seed,
            float frequency = 1f,
            float amplitude = 1f);

        /// <summary>
        /// Largest scaled coordinate the float lattice can address without losing unit resolution
        /// (2^23). Values beyond this are rejected rather than silently collapsed onto one lattice cell.
        /// </summary>
        public const float MaxLatticeMagnitude = 8388608f;

        /// <summary>Number of gradient axes; a corner gradient is ±e_i for i in [0, 4).</summary>
        public const int GradientAxes = 4;
    }
}
```

### 5.1 Why these names and this shape

- `Noise4D` names the dimension, which is the only thing that distinguishes it from a future
  2D/3D sampler. `Sample` is the verb the interview used ("we just ask for whatever value from a
  noise").
- Static + all arguments (D21) means there is no object to hold, no lifetime, and no place for a
  stale seed to hide. A caller that wants a configured sampler holds its own `uint`.
- Defaults on `frequency` and `amplitude` keep the common case (`Sample(x,y,z,w,seed)`) short
  without introducing a second overload.
- `MaxLatticeMagnitude` is public because a caller composing large coordinates needs to be able to
  check the domain without re-deriving 2²³ (§6.5).

---

## 6. Mathematics

### 6.1 Overview

For a sample point `p` in 4D:

1. Scale: `q = p * frequency`.
2. Split `q` into the containing cell's minimum corner `c0 = floor(q)` and a local offset `t = q - c0`,
   each `tᵢ ∈ [0, 1)`.
3. For each of the 16 corners `c = c0 + (i,j,k,l)` with `i,j,k,l ∈ {0,1}`: hash the corner and the
   seed into a gradient `g`; compute `dot(g, q - c)`.
4. Interpolate those 16 dot products with the quintic fade curve applied per axis.
5. Map the signed result into `[0, amplitude]`.

### 6.2 Corner hash

A 32-bit mix, deliberately separate from `Hashing` (§2.1). Multiplication by odd constants is a
bijection mod 2³², and the shifts decorrelate each axis before the next multiply, so two corners
that differ on a single axis cannot land on the same pre-avalanche state.

```csharp
private static uint Hash(uint seed, int ix, int iy, int iz, int iw)
{
    unchecked
    {
        uint h = seed * 0x9E3779B1u;
        h ^= (uint)ix * 0x85EBCA77u;
        h = (h << 13) | (h >> 19);
        h ^= (uint)iy * 0xC2B2AE3Du;
        h = (h << 17) | (h >> 15);
        h ^= (uint)iz * 0x27D4EB2Fu;
        h = (h << 11) | (h >> 21);
        h ^= (uint)iw * 0x165667B1u;
        return Avalanche32(h);
    }
}

private static uint Avalanche32(uint h)
{
    unchecked
    {
        h ^= h >> 15; h *= 0x2C1B3C6Du;
        h ^= h >> 12; h *= 0x297A2D39u;
        h ^= h >> 15;
        return h;
    }
}
```

`unchecked` is explicit because: the project does not compile in a checked context, but a future
change could, and an `OverflowException` from a hash would be a bizarre bug. Wrapping is the
intent, not an accident.

### 6.3 Gradient selection

Two bits of the corner hash pick the axis, one more picks the sign, one is discarded:

```csharp
int axis = (int)(h & 3u);              // 0..3 -> x, y, z, w
float sign = (h & 4u) == 0u ? 1f : -1f;
```

The contribution is then:

```csharp
float delta =
    axis == 0 ? qx - cornerX :
    axis == 1 ? qy - cornerY :
    axis == 2 ? qz - cornerZ :
                qw - cornerW;
float dot = sign * delta;
```

This is why the variant is cheap: no vector construction, no dot product over four components,
no normalisation. It is exactly one subtraction, one sign and one multiply per corner.

**Bit 2 and above are unused by the gradient and must not be "improved" into more axes.** Reusing
them for a second gradient component would double the cost for a quality gain nobody has asked
for (§13 item 1).

### 6.4 Fade curve and interpolation

```csharp
private static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);
```

The quintic is mandatory, not stylistic. It has zero first and second derivatives at 0 and 1, so
the field is C² continuous across cell boundaries and its *gradient* is continuous too. That is
the property the original idea depended on ("sectors interpolate gradient change"): with the
cubic smoothstep `t²(3−2t)` the value is C¹ but the second derivative jumps at every cell edge,
which reads as faint creasing when the field is used as a colour ramp.

The 16 corners are interpolated by successive lerps (pairwise along `x`, then `y`, then `z`, then
`w`) rather than one weighted sum. Same result to float rounding, but it matches the classic
formulation and makes the `iw` axis structurally identical to the others.

```csharp
float x00 = Lerp(c0000, c1000, tx);   // ... 8 lerps along x
float x10 = Lerp(c0010, c1010, tx);   // ... etc
// then 4 along y, 2 along z, 1 along w
```

### 6.5 Domain, precision and the floor trap

```csharp
private static int FloorToInt(float v) => (int)Math.Floor(v);
```

`System.Math.Floor` is used, not `(int)v`, and not `Mathf` (`MySky2.Core` has no engine
references). `(int)` truncates toward zero, so `(int)(-0.25f)` is `0`, not `-1` — a sample just
below the origin would be attributed to the cell above it, producing a visible discontinuity at
every integer boundary crossing zero. This is the same class of bug the coordinate layer documents
at `SectorMath.SplitAbsolute`, and it gets a dedicated test (§10, test 8).

`MaxLatticeMagnitude = 2²³ = 8,388,608` is the largest magnitude at which a `float` still
distinguishes consecutive integers, so it is the largest scaled coordinate that can address a
lattice cell exactly. Beyond it, two different coordinates collapse onto the same cell and the
function would silently return the wrong field. It is therefore a **rejected** domain, not a
clamped one:

| Input | Result |
|---|---|
| `NaN` coordinate / frequency / amplitude | `ArgumentException` |
| `±Infinity` coordinate / frequency / amplitude | `ArgumentException` |
| `frequency <= 0` | `ArgumentOutOfRangeException` |
| `|qᵢ| > 8,388,608` after scaling | `ArgumentOutOfRangeException` |
| `amplitude == 0` | Valid; returns exactly `0` |
| negative coordinates inside the domain | Valid; floored (§6.5) |

Because the guard bounds `|qᵢ| ≤ 2²³`, `c0 + 1` can never overflow an `int`, so no further
arithmetic guard is needed. Rejecting rather than clamping follows the `SectorMath` precedent:
a wrong galaxy is worse than an exception, and a silently clamped coordinate is the kind of bug
that only surfaces as "the map looks odd far from spawn".

**Callers should sample in small lattice units** (coarse cells, not absolute galaxy units). At
`sectorsPerCell = 4` a coordinate is `sector / 4`, so the domain covers ±33.5 million sectors —
vastly more than `int` sector space allows — which is why this is a documented limit rather than a
practical one.

### 6.6 Output mapping

Perlin gradient noise is signed and, with axis-aligned gradients, bounded: since each
`|g · (q − c)| ≤ 1` and the 16 interpolation weights sum to 1, `|raw| ≤ 1` analytically. The
mapping therefore needs no empirical calibration constant and no chance of a clamp firing:

```csharp
float raw = Interpolate(...);                       // (-1, 1)
return amplitude * Mathf.Clamp01(0.5f + 0.5f * raw);
```

`Mathf` is unavailable in Core, so the clamp is written by hand:

```csharp
float unit = 0.5f + 0.5f * raw;
if (unit < 0f) { unit = 0f; } else if (unit > 1f) { unit = 1f; }
return amplitude * unit;
```

The clamp is a **safety net for float rounding only**. Test 3 measures the observed range over a
large sample and asserts that neither end is ever reached, so if the bound reasoning is ever
wrong the test says so rather than the clamp hiding it.

**Contrast is deliberately not compensated.** With axis-aligned gradients the practical range is
noticeably narrower than `[0,1]` (the observed extremes will be recorded by test 3 on first run).
If a caller needs more spread, that is a caller-side gain (`amplitude` plus a remap), not a second
normalisation constant inside the primitive. Adding a "measured peak" divisor now would mean
baking an unmeasured number into the contract.

### 6.7 Lattice-point degeneracy (D14)

At every integer point `q = c`, each corner's offset is `0` on the selected axis only if that
corner shares all four integer coordinates — which happens for exactly one corner, and its dot is
`0`. All other corners are at distance 1 on the chosen axis, giving `±1`, but their interpolation
weights are 0. The result is therefore **exactly 0**, hence exactly `0.5 * amplitude`.

This is inherent to Perlin noise and is **not compensated** (D14): no 0.5 offset, no per-seed
origin shift. The contract states it, test 1 asserts it, and §13 records the practical
consequence — a caller who samples a coarse grid at exactly integer coordinates gets a flat field
and must offset or scale by a non-integer amount.

---

## 7. Implementation contract

### 7.1 File and namespace

```
Assets/Scripts/MySky2.Core/Noise/Noise4D.cs        -> namespace MySky2.Core.Noise
Assets/Tests/EditMode/Noise/Noise4DTests.cs        -> namespace MySky2.Core.Tests.Noise
```

Folder ↔ namespace 1:1, one public type per file, `static class` because there is no state
(project conventions, stage spec §4.3). Asmdef changes: **none**. `MySky2.Core` already
`autoReferenced` and already referenced by the test assembly.

### 7.2 Skeleton

```csharp
using System;

namespace MySky2.Core.Noise
{
    public static class Noise4D
    {
        public const float MaxLatticeMagnitude = 8388608f;
        public const int GradientAxes = 4;

        public static float Sample(
            float x, float y, float z, float w,
            uint seed,
            float frequency = 1f,
            float amplitude = 1f)
        {
            ValidateInputs(x, y, z, w, frequency, amplitude);

            float qx = x * frequency;
            float qy = y * frequency;
            float qz = z * frequency;
            float qw = w * frequency;

            int cx = FloorToInt(qx);
            int cy = FloorToInt(qy);
            int cz = FloorToInt(qz);
            int cw = FloorToInt(qw);

            float tx = Fade(qx - cx);
            float ty = Fade(qy - cy);
            float tz = Fade(qz - cz);
            float tw = Fade(qw - cw);

            float raw = Interpolate(seed, cx, cy, cz, cw, qx, qy, qz, qw, tx, ty, tz, tw);

            float unit = 0.5f + 0.5f * raw;
            if (unit < 0f) { unit = 0f; } else if (unit > 1f) { unit = 1f; }
            return amplitude * unit;
        }
    }
}
```

`Interpolate` is `private` and takes 16 corner contributions; the public surface stays one method
(D9, D21).

### 7.3 Ordering rules that matter

1. **Validate before scaling.** `x * frequency` with `x = float.MaxValue` is `Infinity`, and the
   domain check must report the *coordinate* problem, not let an infinity reach `FloorToInt`.
2. **Floor, never cast.** `(int)Math.Floor(v)` (§6.5).
3. **One hash per corner, one gradient per hash.** Reusing a hash for two corners (e.g. hashing
   only `x0,y0,z0` and deriving `w`) correlates the `w` axis and destroys the 4D structure. Test 9
   walks `w` alone and would catch a partial collapse, but the rule belongs here too.
4. **No `static` mutable state.** Not even a cached gradient table: axis-aligned gradients need
   none, and adding one would break the "no state" guarantee the whole project depends on.
5. **No allocation.** No arrays for the 16 corners. Locals only. The 16 dot products can be
   computed as 16 `float` locals or a small fixed loop over `0..15` with bit-extracted offsets —
   the loop must not allocate.

### 7.4 Frequency and amplitude semantics (D13)

```csharp
Sample(x, y, z, w, seed, f, a) == a * UnitNoise(x * f, y * f, z * f, w * f, seed)
```

Frequency scales the **lattice**, amplitude scales the **output**. Consequences the spec fixes:

| Call | Meaning |
|---|---|
| `Sample(px, py, pz, pw, seed)` | unit frequency, unit amplitude, result in `[0,1]` |
| `Sample(px, py, pz, pw, seed, 4f)` | features 4× smaller (four cells per unit) |
| `Sample(px, py, pz, pw, seed, 1f, 10f)` | same shape, result in `[0,10]` |
| `Sample(px, py, pz, pw, seed, 1f, 0f)` | exactly `0` |

The `[0,1]` guarantee is therefore **only** promised for `amplitude = 1`, exactly as D13 records.
The XML doc says so in the same words, so a reader of the API never has to find this document.

---

## 8. Precision policy: the first float API in Core

D20 makes this the first deliberately float-typed API in `MySky2.Core`, which is otherwise
uniformly `double`. That is a real change in convention and is scoped narrowly:

- **Only `Noise4D` is float.** `Vec3d`, `GalaxyPosition`, `SectorMath`, `StarLocal`, `StarData`,
  `HashMix` and every other existing type keep their precision and are not touched.
- **The reason is density of work.** A noise field is sampled per coarse cell per octave, by the
  thousand, and its output is a unit interval consumed by colours, weights and thresholds. `float`
  is sufficient for all of them; `double` would double the arithmetic width for no visible gain.
- **The rule that keeps it safe:** a float result must never be fed back into coordinate maths.
  The moment a caller does `GalaxyPosition.FromAbsolute(noise * 1000)` it has converted a
  look-up into a position, and that is exactly what the double layer exists to prevent. The spec
  records this as a code-review rule, not something the type system can enforce.
- **Determinism is design intent only** (D15). The function has no RNG and no global state, so the
  same inputs give the same output in a session and across sessions on the same machine. Bit
  equality across platforms/compilers is *not* promised, and no gameplay may depend on it. If a
  future system needs a reproducible political map across machines, that is a new decision and
  probably a `double` path.

---

## 9. Probe: IMGUI noise slice (D18, D22)

A look-check, not a system. One file, one component, one key.

```
Assets/Scripts/MySky2.Game/Rig/NoiseSliceProbe.cs     -> namespace MySky2.Game.Rig
```

### 9.1 Behaviour

- Polls `Keyboard.current.nKey` (and `rightShift`/`leftShift` for the third axis, if a second
  plane is wanted later). **`N` is free**: `Tab` and `G` are `DebugHud`'s, `F1/F2/F3/F5/F6/F7/F9`
  are the rig's, `WASD/Space/Ctrl/Shift` are `FlycamInput`'s.
- On key press, regenerates a `resolution × resolution` `Texture2D` covering a square in the XY
  plane (in coarse-cell units), at the player's current `Z` and a serialized `W`.
- Draws it in the bottom-right corner with a one-line caption: seed, frequency, `W`, plane.
- **No animation.** The texture is generated once per press so two presses at the same position
  are byte-identical, which is what makes it a *check* rather than a moving picture.
- Pressing `N` while shown hides it; the texture is kept so re-showing is instant.

### 9.2 Fields

```csharp
[SerializeField] private GalaxyDebugDriver driver;     // auto-found in Awake
[SerializeField] private uint  seed        = 0x5EED5EEDu;
[SerializeField] private float sectorsPerCell = 4f;    // D5: the coarse-grid intent
[SerializeField] private float frequency   = 0.125f;   // per coarse cell
[SerializeField] private float w           = 0f;
[SerializeField] private int   resolution  = 192;      // texture edge, clamped 32..512
[SerializeField] private float halfSpan    = 48f;      // coarse cells either side of the player
[SerializeField] private int   screenMargin = 16;      // px from the corner
```

### 9.3 Sampling rule

The probe converts world position to coarse-cell units once per generation:

```csharp
Vec3d absolute = driver.Position.ToAbsoluteUnits();       // double, as everywhere
float cellX = (float)(absolute.X / CoordinateConstants.SectorSize / sectorsPerCell);
float cellY = (float)(absolute.Y / CoordinateConstants.SectorSize / sectorsPerCell);
float cellZ = (float)(absolute.Z / CoordinateConstants.SectorSize / sectorsPerCell);
```

Then for pixel `(i, j)`:

```csharp
float x = cellX + (i / (float)(resolution - 1) * 2f - 1f) * halfSpan;
float y = cellY + (j / (float)(resolution - 1) * 2f - 1f) * halfSpan;
float v = Noise4D.Sample(x, y, z, w, seed, frequency);   // [0,1]
```

The narrowing to `float` happens **after** the double division, exactly once, which is the same
rule `StarFieldRenderer` follows for render space. The probe never samples in absolute galaxy
units: at `sectorsPerCell = 4` those would exceed `MaxLatticeMagnitude` and throw, which is the
guard doing its job.

### 9.4 Cost and lifetime

`resolution²` samples per press: 36,864 at 192², single-digit milliseconds, on the main thread,
on a key press — not a per-frame cost. `Texture2D` is created once, `SetPixels32` + `Apply`, and
`Destroy`ed in `OnDestroy`. Texture uses `FilterMode.Point` so nearest-neighbour sampling shows
the field's actual resolution and does not flatter it with bilinear smoothing.

`GalaxyTest.unity` gets this component added to the existing HUD object; nothing else in the
scene changes.

---

## 10. Tests (EditMode, `Assets/Tests/EditMode/Noise/Noise4DTests.cs`)

All must pass before the probe is wired. The suite total becomes **93 + 12 = 105**.

| # | Test | Expected |
|---|---|---|
| 1 | `LatticePoints_ReturnExactMidpoint` | For 200 integer 4D points and 5 seeds, `Sample` is exactly `0.5f` at amplitude 1 and `2.5f` at amplitude 5 — the D14 degeneracy, asserted rather than papered over |
| 2 | `Range_StaysInsideUnitInterval` | 1,000,000 samples over `[-32, 32]⁴` in `[0,1]`; never `< 0`, never `> 1`; no NaN |
| 3 | `Range_IsNotPathological` | The same sample records observed min/max and asserts the extremes are strictly inside `(0,1)` (the §6.6 clamp never fires) and that the spread (`max − min`) exceeds a floor recorded on first run — a **calibration test**, so a future change in gradient selection cannot quietly flatten the field |
| 4 | `SameInputs_AreBitIdentical` | 10,000 repeated calls return `==` exactly, including negative coordinates and a large seed |
| 5 | `DifferentSeeds_Differ` | Over 1,000 points, ≥ 99% of value pairs differ between two seeds; no seed pair collapses the field |
| 6 | `Frequency_ScalesTheLattice` | `Sample(p, s, f, a) == Sample(p·f, s, 1, a)` for 1,000 random `p`, `f ∈ {0.25, 1, 4, 37}`, exactly (same arithmetic, same order) |
| 7 | `Amplitude_ScalesLinearly` | `Sample(p, s, f, a) == a · Sample(p, s, f, 1)` within 1 ulp; `a = 0` returns exactly `0` |
| 8 | `NegativeCoordinates_UseFloorNotTruncation` | `Sample(-1.5, …) == Sample(0.5, …)` exactly (integer-translation periodicity, §10 test 9) and `Sample(-0.25, …) != Sample(0.25, …)`, which fails if `(int)` truncation replaces `Floor` at the origin |
| 9 | `IntegerTranslation_IsPeriodic` | `Sample(p, …) == Sample(p + (i,j,k,l), …)` exactly for integer shifts in `[-3,3]⁴`; proves the lattice is entered by floor on all four axes |
| 10 | `Output_IsContinuousAlongW` | Walking `w` in 100,000 steps of `0.01`, the largest consecutive delta stays below a bound recorded on first run — no seam where the `w` cell changes (the axis most likely to be short-changed by a copy-paste bug) |
| 11 | `InvalidInputs_Throw` | `NaN`/`±Infinity` on any of the six numeric arguments throws `ArgumentException`; `frequency = 0` and `-1` throw `ArgumentOutOfRangeException`; `|q| > MaxLatticeMagnitude` throws `ArgumentOutOfRangeException` |
| 12 | `DomainEdge_IsAccepted` | A scaled coordinate of exactly `MaxLatticeMagnitude` is accepted and finite; `MaxLatticeMagnitude + 1` throws — the guard's boundary, not just its middle |

Notes:

- Tests 3 and 10 contain **recorded bounds**, filled in on first implementation and then frozen.
  They are regression guards, not thresholds invented up front; each carries a comment saying so.
- No timing test. The performance requirement (D23) is "allocation-free and main-thread", which is
  verified by inspection and by the absence of `new` in the method, not by a stopwatch that fails
  on a busy machine.
- XYZW is used consistently for the fourth axis in names and comments (`w`), matching the
  shader convention the project already uses; never `t` or `time`, because the function has no
  concept of time (D4).

---

## 11. Verification and definition of done

1. **Suite green**: 105 passed, 0 failed, 0 skipped, using the `production-status.md` §3
   batchmode recipe (throwaway copy; the open editor holds the project lock). Update
   `Logs/editmode-results.xml` and bump the counts in `production-status.md`.
2. **Console**: 0 `error CS`, 0 `warning CS` after the final compile, and
   `MySky2.Game.dll` present in `Library/ScriptAssemblies` (proves the probe compiled too).
3. **Probe checked in Play mode**: press `N`, see a varied field, press again and confirm it is
   identical at an unchanged position; fly and press again and confirm the field shifts with the
   world; confirm the caption matches the serialized values.
4. **Reported honestly**: the probe's image is a *look* check. Statistics (range, spread,
   continuity bound) come from the tests; the visual claim is only "I generated and observed a
   slice", not "the noise looks good".

Definition of done:

1. `Noise4D.Sample` exists, is pure, allocation-free, and throws on its documented domain.
2. All 12 tests pass; the suite is 105/105.
3. The probe draws a static slice under `N` without touching `DebugHud`.
4. Nothing outside the three new files, `GalaxyTest.unity`, `Assets/Docs` and `ProjectSettings`'
   existing build-settings entry has changed.
5. **Stop.** No ownership system, no octaves, no tuning pass.

---

## 12. Risks and accepted limitations

| # | Limitation | Why accepted | Likely fix |
|---|---|---|---|
| 1 | **Axial bias**: axis-aligned `±eᵢ` gradients make the field slightly boxy and lower-contrast than table or hashed-unit gradients | D17 — cheapest option, and no visual target exists yet to justify more | Swap in a 32-entry gradient table behind the same `Hash`; the public API does not change |
| 2 | **Narrow practical range**: values cluster around 0.5 rather than spanning `[0,1]` | §6.6 — no unmeasured calibration constant in the contract | Caller-side gain, or a measured divisor added once the field is seen on screen |
| 3 | **Lattice degeneracy**: exactly 0.5 at integer coordinates | D14 — compensating would hide a real property of the noise | Caller offsets by a non-integer amount (documented in §6.7) |
| 4 | **Float domain limited to ±2²³** in scaled units | Beyond that a float cannot address a cell, so the field would silently alias | A `double` variant if a future caller needs absolute coordinates |
| 5 | **No cross-platform bit equality** | D15 — main-thread, single-machine gameplay has no need | A `double` path and a stated guarantee, if a shared seed ever must reproduce a map exactly |
| 6 | **One octave** | D10 — octaves are a caller loop | fBm wrapper once a caller actually wants it |
| 7 | **Not thread-safe by contract** (it is stateless, so it happens to be safe) | D23 — the promise is "main thread", not "job-safe" | Promote to a stated guarantee plus a Burst-friendly review |
| 8 | **New float convention in Core** | D20 | Keep the rule in §8; revisit if a second float type appears |

---

## 13. Open questions deferred

Deliberately unanswered, to be revisited after the function exists and is on screen:

1. **Is axis-aligned quality enough?** Compare against a 32-entry table once a caller actually
   renders it as territory colour.
2. **Should contrast be normalised inside the primitive?** Only after the measured spread from
   test 3 exists.
3. **Does anything need more than one octave?** The first caller that asks for "more detail"
   answers this.
4. **Is `uint` seed width right for a multi-faction future?** A per-faction seed is a caller's
   `uint`; if a roster ever needs more entropy, the seed widens then, not speculatively.
5. **Does the probe deserve a second plane** (XZ or XW) to expose 4D structure? One key press and
   one more texture if it does.
6. **Should the field ever be sampled on the GPU?** Out of scope; the CPU primitive is the
   reference the GPU version would be checked against.
