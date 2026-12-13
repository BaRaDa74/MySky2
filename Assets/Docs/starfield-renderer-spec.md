# MySky2 — Starfield Renderer Prototype Spec

**Status:** Phase 1 implemented in `Assets/Scripts/MySky2.Game/Starfield/`; Phase 2 is design
only. The layer is **not yet observed on screen** — see `production-status.md` §4.
**Source request:** interview session, 2026-11-30 (verbatim intent in §1).
**Scope:** Phase 1 — background pixel starfield — specified to implementation depth.
Phase 2 — near-star VFX handoff — specified as a buffer contract and design sketch only.
**Deliverable after approval:** Phase 1 only, then stop and review on screen.

---

## 1. The request, and what it actually means

> "i cant see any progressive generation of stars by distance. i think we need to implement a prototype
> renderer that will help get the desired effect. i think this can be a a background layer where all
> stars are generated as single pixels directly drawn to a screen sized buffer that we can place in the
> scene on a view fostrum scaled quad. if its a child it can just be scaled at its curant distance maybe
> 999 units and will be a purmanant background and static. to keep it simple we dont need to order the
> stars, just cull out of screen bounds drawing. after that we can pass the stars from the closes sectors
> to another buffer where we can use a vfx graph to plot particles to world space positions"

In interview the complaint was sharpened: **the Scene-view markers pop in and out abruptly, with no
sense of distance.** There is no rendering in the Game view at all today — stars exist only as editor
gizmos, so the progressive generation that already runs is invisible in Play mode.

### 1.1 The progression the renderer must expose already exists

This was the one point where the docs were suspected of having lost the design. **They have not.** The
behaviour is present in both the spec and the code, and nothing in `MySky2.Core` needs to change:

| Where | What it does |
|---|---|
| `mysky2-stage1-spec.md` §8.1 | "A larger threshold therefore means *exists from farther away*: importance 1.0 stars exist from five sectors out, unimportant ones only on approach." Includes the full ring table. |
| `StarProgression.GenerationRingFor` | `MinRing + round(importance × (MaxRing − MinRing))` → importance 0 = ring 1, importance 1 = ring 5 |
| `StarProgression.WithinGenerationRing` | ring 0 always eligible; otherwise `sectorRing <= GenerationRingFor(importance)` |
| `StarProgression.WithinViewDistance` | exact sphere cut at `PopulationMargin × ViewDistance` = 5,250 |
| `SectorStarCache` | scans a sector once, keeps ungated stars in a `Pending` list, promotes them as the player approaches |

So: bright stars appear from far out, dim stars only close in, and **only the nearest sector volumes
contain their full population**. That is exactly the intended effect. What is missing is a renderer.

### 1.2 Why it still reads as abrupt

Two properties of the existing gate are coarse, and a 1-pixel renderer will make both more visible, not
less:

1. **The ring is Chebyshev in whole sectors.** Importance snaps to five steps (ring 1…5), so a whole
   shell of stars becomes eligible at once rather than a smooth distance ramp.
2. **The sphere cut is hard at 5,250** for every star regardless of importance.

Phase 1 renders the gate **as it is**. No fade, no softening, no Core change. This is a deliberate
decision (D2) so the first on-screen result measures the existing design honestly; softening is a
follow-up once the layer is visible at all.

---

## 2. Verified project baseline

Measured against the live project on 2026-11-30, not assumed.

| Fact | Value |
|---|---|
| Unity | 6000.3.17f1 (Unity 6.3) |
| Render pipeline | URP 17.3.0, `PC_RPAsset` / `PC_Renderer`, renderer mode 2, SSAO feature active |
| **VFX Graph** | **`com.unity.visualeffectgraph` 17.3.0 — installed** (`manifest.json`, package cache present) |
| Camera (`Main Camera` in `GalaxyTest.unity`) | near **0.3**, far **6000**, FOV **60 vertical**, HDR on, depth −1, culling mask all, post-processing on |
| Background quad | `Background Quad`, **child of `Main Camera`**, local `(0, 0, 3.6)`, rotation identity, scale 1, built-in Quad mesh, URP material |
| VFX object | `Close stars Visual Effect`, scene root, `VisualEffect` component, asset `Assets/CloseStarsVFX.vfx`, exposed `GraphicsBuffer` parameter named **`Closestars`** |
| Existing tests | 93 tests, 93 passed (Coordinates 37, Galaxy 33, Streaming 12, Frames 11) |
| Console | 0 `error CS`, 0 `warning CS` |
| Bloom | active in `DefaultVolumeProfile.asset` — the pixel layer can lean on it |
| Assemblies | `MySky2.Core` (`noEngineReferences: true`), `MySky2.Game`, `MySky2.Core.Tests.EditMode` |
| Git | not a repository — no commits, no push |

**Correction to an earlier statement in the session:** VFX Graph was reported as absent. It is present;
it was added to the project between that check and this spec. No package exception is required.

### 2.1 Two pre-existing details that will bite silently

1. **The built-in Quad's normal is −Z, which means identity rotation is already correct.** At local
   `+Z` with identity rotation the quad's front face points back at a camera looking `+Z`. An early
   draft turned it 180° to "face the camera"; because the shader is `Cull Off` that still rendered, but
   a 180° yaw mirrors the texture in X — the sky then moved the wrong way against mouse input while
   looking correctly lit (§16.2). The shipped component uses `Quaternion.identity`.
2. **The camera's skybox paints over the quad.** URP draws the skybox after opaque geometry with
   `ZTest LEqual`, and the quad writes no depth, so the skybox covered the entire screen. The layer now
   clears with `SolidColor` while it is visible and restores the original flags when hidden (§16.2).
2. **The quad carries a `MeshCollider`.** Harmless for rendering, but it will be a stray collider in the
   scene. Removing it is optional and not part of this spec.

---

## 3. Decisions taken (from interview)

| # | Question | Decision |
|---|---|---|
| D1 | VFX Graph availability | **Installed and available.** No exception needed. |
| D2 | Fixing the pop-in | **Render the current data as-is.** No fade, no Core change; refine after the layer is visible. |
| D3 | Buffer path | **Compute shader writes a `RenderTexture`.** |
| D4 | Intent | **Background layer is foundation; near-star layer is a prototype.** |
| D5 | Sky population | **Only the stars the gates already populate** (`SectorStarCache.Visible`), not the full 11³ cube. |
| D6 | Pixel collisions | **Additive accumulation** — no ordering, no sort. |
| D7 | Quad attachment | **First child of `Main Camera`, chosen at startup**; no serialized reference, no name matching. |
| D8 | Quad placement | **Code positions, scales and fixes the far clip on enable** — one shot. |
| D9 | Buffer resolution | **Tunable scale, default half resolution**, point-upscaled. |
| D10 | Handoff rule | **Exclusive, by sector** — own sector + ring 1 are particles, everything else is background pixels. |
| D11 | Particle population | **Own sector + ring 1** ≈ 540 stars at 2% density. |
| D12 | Brightness | **Static radiance from `Importance`, faded in from a floor (`fadeFloor`, 20% of radiance) at the star's generation-ring distance to full at the handoff distance** — a drawn star is never invisible. |
| D13 | Colour | **Reuse the `SectorGizmos` spectral palette** (extracted, not copied). |
| D14 | Frames | **Galaxy frame only** for now. |
| D15 | Upload | **Full visible list every frame; screen culling on the GPU.** |
| D16 | Failure mode | **Fail loudly** — error and disable on missing quad / shader / compute support. |
| D17 | Instrumentation | **None.** HUD untouched, no toggle key. |
| D18 | Automated tests | **None.** Pure visual prototype; the existing 93-test suite must stay green because nothing in it is touched. |
| D19 | VFX depth | **Design sketch only** — the buffer contract is pinned, the graph is authored by the user. |
| D20 | Who authors the scene | **The user** has already added the quad and the VFX object; Phase 1 adds one component to `Main Camera`. |

---

## 4. Design in one paragraph

Every frame, the component walks `SectorStarCache.Visible` once and partitions it by Chebyshev sector
ring into two lists: stars at ring ≤ 1 (~540, "near") and everything else (~10k, "sky"). The sky list is
copied into a `GraphicsBuffer` of 32-byte records and uploaded. A compute kernel projects each record to
a pixel on a half-resolution target, culls anything behind the camera or outside the viewport, and
accumulates its radiance additively into a fixed-point buffer; a second kernel resolves that buffer to
an `RGBAHalf` `RenderTexture`. The near list is copied into a second `GraphicsBuffer` that the existing
`Close stars Visual Effect` binds as `Closestars`. The `RenderTexture` is assigned to the quad under
`Main Camera`, which the component positions at 999 units and scales to exactly cover the frustum, so
the sky is rotation-locked, parallax-free and permanent. Nothing is ordered: contributions are additive,
so write order cannot change the result.

```
SectorStarCache.Visible  (~10.5k stars inside the 5,000 sphere)
        │
        ├── ring ≤ 1  (~540) ──► nearStarBuffer ──► VFX Graph "Closestars"   (Phase 2)
        │
        └── ring ≥ 2  (~10k)  ──► skyStarBuffer  ──► compute: project + cull + accumulate
                                                          │
                                                    accum (R/G/B planes, 16.16)
                                                          │
                                                    compute: resolve + exposure
                                                          │
                                                   RenderTexture (RGBAHalf, point)
                                                          │
                                            Quad @ 999 u, child of Main Camera
```

---

## 5. Files

New folder, namespace mirrors it 1:1 (project convention, spec §4.3):

```
Assets/Scripts/MySky2.Game/Starfield/
  StarFieldRenderer.cs      MonoBehaviour on Main Camera; owns buffers, RT, dispatch, quad
  SkyStarRecord.cs          the 32-byte GPU record + factory from StarData (one public type per file)
  NearStarRecord.cs         the 16-byte float4 record consumed by the VFX graph
  SpectralPalette.cs        the shared M K G F A colour table (extracted from SectorGizmos)
  StarField.compute         Clear / Splat / Resolve kernels
  StarFieldQuad.shader      unlit, point-sampled, Cull Off, Background queue

Assets/Scenes/GalaxyTest.unity        one component added to Main Camera (already has the quad + VFX)
Assets/Scripts/MySky2.Game/Rig/SectorGizmos.cs   palette reference swapped to SpectralPalette
```

Rules:

- **`MySky2.Core` is not touched.** No new Core types, no test changes, no new `noEngineReferences`
  friction. All rendering lives behind the adapter boundary the spec already anticipates (§13 risk 5).
- One public type per file, `readonly struct` for the GPU records.
- `.compute` and `.shader` files get Unity-generated `.meta` files; they are not hand-authored.
- The `Assets/Docs/*.meta` for this document is generated on the next import.

---

## 6. Data contract

### 6.1 `SkyStarRecord` — 32 bytes

```csharp
public readonly struct SkyStarRecord
{
    public readonly Vector3 Position;   // render space: camera-relative float, from driver.ToRenderSpace
    public readonly float   Radiance;   // [0,1] from Importance, before distance attenuation
    public readonly Vector3 Colour;     // linear RGB from SpectralPalette (Color.linear)
    // 4 bytes implicit padding to a 32-byte stride
}
```

`Position` is **render space**, not galaxy space: `GalaxyDebugDriver.ToRenderSpace` already produces
camera-local floats near the origin, and the whole project depends on never handing a large absolute
coordinate to a float path. The star's absolute position is computed once per frame in `double` and
narrowed exactly once.

Colour is baked on the CPU rather than indexed on the GPU, because the palette already exists in C# and
D13 requires reusing it. 32 bytes × 10k stars = ~320 KB per frame.

### 6.2 `NearStarRecord` — 16 bytes, one `float4` (VFX)

```csharp
public readonly struct NearStarRecord
{
    public readonly Vector3 Position;   // render space, matches the VFX object at the origin
    public readonly float   Ramp;       // 0..1 gradient lookup, from SpectralPalette.Ramp
}
```

The graph reads this as a `float4`: xyz is the world position, w is the parameter for its colour
gradient. 16 bytes is already a multiple of 16, so there is no padding to reason about — the struct
*is* a `float4`, field for field.

**Changed twice from the first draft.** The draft specified 28 bytes (position, colour, radiance). Four
bytes were added to reach 32, because a `float3, float3, float` HLSL struct pads to 48 while the buffer
would be allocated at 28, so every record after the first would be misread. Then the buffer became a
`float4` when the graph was authored: the graph does its own colour lookup and its own brightness, so
radiance, linear RGB and distance no longer travel — only position and the gradient parameter.

`Ramp` is `index / (Count - 1)` over the shared table, so M is 0, A is 1, and the interior classes land
exactly on evenly spaced stops. A gradient authored with five stops reproduces `SpectralPalette`, which
keeps D13 intact: one palette, two consumers.

Bound to the existing graph:

```csharp
visualEffect.SetGraphicsBuffer("Closestars", nearBuffer);
```

The parameter name `Closestars` is taken from `Assets/CloseStarsVFX.vfx` and is **case-sensitive**; it is
the graph's only exposed property today.

**Two constraints the graph imposes on the buffer, both handled in `StarFieldRenderer`:**

1. **Length.** The graph's `Single Burst` spawns a literal **5000** particles and indexes the buffer by
   `particleId`. That count is *not* an exposed property, so the renderer cannot read it and cannot drive
   it. The buffer is floored at 8192 records (§7.6); a shorter buffer would be read past its end.
2. **Empty slots.** Slots past the live star count are still sampled by particles 547..4999. They are
   filled with a position 100,000 units below the origin, not zero: an empty slot left at zero sits on
   top of the camera, which is where the player is.

### 6.3 Why additive needs fixed point

There are no float atomics in HLSL. `InterlockedAdd` exists only for integers, so additive accumulation
into a `RWTexture2D<float4>` is impossible. The spec uses one `RWStructuredBuffer<uint>` holding three
pixel-planes (R, G, B) at **16.16 fixed point**, one `InterlockedAdd` per channel:

```
max representable per pixel = 65535.0     (plenty of HDR headroom for bloom)
resolution                  = 1/65536     (~1.5e-5, far below one 8-bit step)
```

A 10-10-10 packed single word was rejected: it caps at 1.0 linear, which kills the bloom response that
makes bright stars read as bright.

---

## 7. Implementation

### 7.1 `StarFieldRenderer` lifecycle

```csharp
[DefaultExecutionOrder(100)]          // LateUpdate after GalaxyDebugDriver (-100) has moved the camera
public sealed class StarFieldRenderer : MonoBehaviour
{
    [SerializeField] private float quadDistance     = 999f;
    [SerializeField] private float bufferScale      = 0.5f;    // 0.25 … 1.0
            [SerializeField] private float exposure         = 2f;      // HDR multiplier before bloom
    [SerializeField] private float frustumOverscan  = 1.02f;   // hides point-sampling edge seams
    [SerializeField] private int   nearSectorRing   = 1;       // Chebyshev ring that becomes particles
    [SerializeField] private int   nearBufferCapacity = 2048;
    [SerializeField] private ComputeShader starFieldCompute;
}
```

Order of operations, and why each step exists:

| Callback | Work | Failure behaviour |
|---|---|---|
| `Awake` | resolve `GalaxyDebugDriver`; take `transform.GetChild(0)` as the quad; fetch `Camera` on this object | `LogError` naming the missing object, then `enabled = false` |
| `OnEnable` | validate compute support (`SystemInfo.supportsComputeShaders`) and the compute asset; find `Kernel`s; create `RenderTexture`; create buffers; create the runtime material; **position, orient and scale the quad**; enforce the far clip | `LogError` once, `enabled = false` |
| `LateUpdate` | partition `Visible`; upload; dispatch Clear → Splat → Resolve; bind buffers to the VFX object | exception logged once, then disabled |
| `OnDisable` / `OnDestroy` | `Release()` buffers, RT and material | — |

`enabled = false` after a `LogError` is the loud-failure contract (D16): a black sky must never be the
only symptom, because a black sky is also what "the feature is not wired up" looks like.

### 7.2 Quad placement (one shot, on enable)

```
sizeY = 2 · quadDistance · tan(fovY / 2) · frustumOverscan
sizeX = sizeY · aspect                      // overscan once, to the height, or the image is stretched
quad.localPosition = (0, 0, quadDistance)
quad.localRotation = Quaternion.identity            // the Quad's -Z normal already faces the camera (§2.1)
quad.localScale    = (sizeX, sizeY, 1)
camera.farClipPlane = Mathf.Max(camera.farClipPlane, quadDistance * 1.01f)
```

At FOV 60 vertical and 16:9 this is `2 × 999 × 0.5774 × 1.02 ≈ 1177` tall and `≈ 2093` wide. The
camera's far clip is already 6000, so the `Max` is a no-op today; it exists so a later camera change
cannot silently clip the sky away.

Because the quad is a child of the camera, rotation is exactly rigid: no parallax, no jitter, no
re-projection. **The sky is therefore only correct if the pixel positions are computed with the same
projection the camera uses** — hence §7.4 reconstructs the basis explicitly rather than trusting a
`UNITY_MATRIX_VP` constant that may be one frame stale.

### 7.3 Per-frame partition (CPU, ~10.5k iterations)

```csharp
SectorCoord playerSector = driver.Position.Sector;

foreach (StarData star in cache.Visible)               // strict 5,000 sphere, already computed
{
    int ring = star.Id.Cell.Sector.ChebyshevDistanceTo(playerSector);

    if (ring <= nearSectorRing) { write NearStarRecord; }
    else                        { write SkyStarRecord;  }
}
```

Cost: one Chebyshev call and one `ToRenderSpace` per star, ~10.5k times per frame. No allocation: both
lists are reused `List<T>` fields sized once, and a `NativeArray`-free path keeps the buffer upload a
plain `GraphicsBuffer.SetData`.

**Known consequence, accepted:** the partition boundary is a cube. Crossing a sector boundary flips a
whole 121-sector slab between layers in one frame, so ~2,400 stars switch from pixels to particles
simultaneously at 1–2 km. This is the single most visible artefact Phase 1 will have, and it is
deliberate: the layers must be proven before the handoff is softened. Fix candidates are recorded in
§10.

### 7.4 Compute — `Splat`

Projection is done from an explicit camera basis, passed as uniforms, so it cannot disagree with the
quad and does not depend on a view matrix captured earlier in the frame.

```hlsl
struct SkyStar { float3 position; float radiance; float3 colour; float spawnDistance; };

StructuredBuffer<SkyStar> _Stars;
RWStructuredBuffer<uint>  _Accum;      // 3 planes: [0, n) R, [n, 2n) G, [2n, 3n) B
uint   _StarCount;
float3 _CameraPosition, _CameraRight, _CameraUp, _CameraForward;
float  _TanHalfFovY, _Aspect, _HandoffDistance, _FadeFloor, _Exposure;
uint2  _BufferSize;

[numthreads(64, 1, 1)]
void Splat(uint id : SV_DispatchThreadID)
{
    if (id >= _StarCount) return;

    float3 delta = _Stars[id].position - _CameraPosition;
    float  z     = dot(delta, _CameraForward);
    if (z <= 0.0) return;                                  // behind the camera: cull

    float2 ndc;
    ndc.x =  dot(delta, _CameraRight) / (z * _TanHalfFovY * _Aspect);
    ndc.y =  dot(delta, _CameraUp)    / (z * _TanHalfFovY);
    if (abs(ndc.x) >= 1.0 || abs(ndc.y) >= 1.0) return;    // off screen: cull

    int2 px = (int2)((ndc * 0.5 + 0.5) * _BufferSize);
    px = clamp(px, int2(0, 0), (int2)_BufferSize - 1);

    // Linear ramp from the star's generation ring to the handoff distance (D12), floored so that a
    // drawn star is always visible.
    float fade = saturate((_Stars[id].spawnDistance - length(delta))
                          / max(_Stars[id].spawnDistance - _HandoffDistance, 1.0));
    fade = max(fade, _FadeFloor);
    float intensity = _Stars[id].radiance * fade * _Exposure;
    float3 contribution = _Stars[id].colour * intensity;

    uint n = _BufferSize.x * _BufferSize.y;
    uint i = px.y * _BufferSize.x + px.x;

    InterlockedAdd(_Accum[i],         (uint)(contribution.r * 65536.0));
    InterlockedAdd(_Accum[n + i],     (uint)(contribution.g * 65536.0));
    InterlockedAdd(_Accum[2 * n + i], (uint)(contribution.b * 65536.0));
}
```

Notes that belong in code comments, not just here:

- `z <= 0` is the behind-camera test. It must be `<= 0` and not `z < nearClip`, because a star exactly
  on the camera plane projects to infinity.
- The `abs(ndc) >= 1` test is the "cull out of screen bounds" the request asked for; it runs on the GPU
  and costs nothing.
- Additive accumulation is order-independent, which is what makes "we don't need to order the stars"
  literally true rather than an approximation.

### 7.5 Compute — `Clear` and `Resolve`

```hlsl
[numthreads(64, 1, 1)]
void Clear(uint id : SV_DispatchThreadID)          // 3 · pixelCount elements
{
    if (id < 3 * _BufferSize.x * _BufferSize.y) _Accum[id] = 0;
}

[numthreads(8, 8, 1)]
void Resolve(uint3 id : SV_DispatchThreadID)
{
    if (id.x >= _BufferSize.x || id.y >= _BufferSize.y) return;

    uint n  = _BufferSize.x * _BufferSize.y;
    uint i  = id.y * _BufferSize.x + id.x;
    float3 c = float3(_Accum[i], _Accum[n + i], _Accum[2 * n + i]) / 65536.0;

    _Target[id.xy] = float4(c, 1.0);               // alpha 1: the quad is opaque
}
```

`Resolve` writes into `RWTexture2D<float4> _Target` — the `RGBAHalf` `RenderTexture`. Half floats hold
the >1.0 values bloom needs. Dispatch counts: `ceil(pixelCount / 64)` for `Clear`, `ceil(stars / 64)`
for `Splat`, `ceil(w / 8) × ceil(h / 8)` for `Resolve`.

### 7.6 Buffers and texture

| Object | Format | Size (1080p, scale 0.5) | Size (4K, scale 0.5) |
|---|---|---|---|
| `RenderTexture` | `RGBAHalf`, `enableRandomWrite`, no mips, `FilterMode.Point`, `Clamp` | 960 × 540 ≈ 2.1 MB | 1920 × 1080 ≈ 8.3 MB |
| `accum` | `GraphicsBuffer` `Structured`, 3 × pixels × 4 B | ≈ 6.2 MB | ≈ 24.9 MB |
| `skyStarBuffer` | `GraphicsBuffer` `Structured`, 32 B × capacity | ~320 KB used of 16,384 slots (0.5 MB) | same |
| `nearStarBuffer` | `GraphicsBuffer` `Structured`, 28 B × 2,048 | 57 KB | 57 KB |

`GraphicsBuffer` capacities are allocated once at enable and only reallocated when the star count
exceeds capacity (doubling) or the screen size changes. **Recreate on resize**, not per frame:
`Screen.width`/`Screen.height` are polled each frame and a change triggers RT + accum rebuild.

Half resolution means one buffer pixel covers a 2×2 screen block, point-upscaled by the quad's sampler.
At `bufferScale = 0.25` that becomes 4×4. The scale is a serialized field so full resolution is one
number away if the stars look too chunky (D9).

### 7.7 Quad shader

```
Shader "MySky2/StarFieldQuad"
  Tags { "Queue"="Background" "RenderType"="Opaque" }
  Cull Off          // the quad's normal is -Z (§2.1)
  ZWrite Off
  ZTest Always      // Background queue draws first; nothing behind it can win
  Pass: sample _MainTex with a point sampler, multiply by (1,1,1,1), return
```

`ZTest Always` plus `ZWrite Off` in the Background queue means later opaque geometry always covers the
sky, while the sky never occludes anything. VFX particles render later in the transparent queue and
draw over it.

The material is created at runtime (`new Material(Shader.Find("MySky2/StarFieldQuad"))`) and released in
`OnDestroy`. The quad's existing URP Lit material is left untouched on disk; it is simply replaced at
runtime, so nothing in the scene's serialized material is destroyed.

### 7.8 Frame gating (D14)

```csharp
bool visible = driver.ActiveFrame == FrameKind.Galaxy;
quadRenderer.enabled = visible;
```

Skipping the dispatch entirely when hidden, not just the renderer, so Planet/StarSystem cost nothing.
Revisit when those frames get their own backdrops.

---

## 8. Radiance and colour

### 8.1 Radiance

Each star owns a **static radiance** — `Importance`, unchanged — and a **spawn distance** inherited from
the gate, so the ring that decides *when* a star exists also decides *where it starts to be visible*:

```
spawnDistance(star) = GenerationRingFor(Importance) · 1000     // 2,000…5,000 for sky stars
fade(star, d)       = max(saturate((spawnDistance − d) / (spawnDistance − handoffDistance)), fadeFloor)
intensity           = Importance · fade · exposure
```

`handoffDistance` is 1,000 units — one sector, the near layer's inner boundary at `nearSectorRing` = 1 —
so a sky star is at its darkest exactly at the distance its gate admits it and lerps to its full static
radiance as the player closes. Two properties follow, and both are the point:

1. **Nothing pops in at full brightness.** The first implementation scaled `Importance` by
   `saturate(1 − d/5000)`, which multiplied the furthest stars by ~0.0–0.2 at exactly the distance the gate
   exists to fill, so "bright stars exist from far away" was true of the population and invisible on
   screen. The fade now starts where the star starts: at its own ring boundary it is at its floor.
2. **The fade belongs to the star, not to the sky.** `Importance` still peaks at `fade = 1`, i.e. at the
   handoff, so the brightest stars remain the ones the gate admits earliest, and brightness encodes
   generation order rather than screen position. The cost is real and measured: because the gate is a
   whole-sector ring, a star's spawn distance is approximately where it already is, so at rest the
   lowest-importance member of every shell sits exactly on its own floor. See §16.4.

**The floor is what makes "drawn" mean "visible".** A first version clamped the ramp at zero, and
measurement showed the consequence: 48% of visible stars accumulated nothing at rest, because a shell's
faintest member lands on its own zero (§16.4). `fadeFloor` (default 0.2, `[Range(0,1)]` on the component)
raises the bottom of the ramp instead of the top, so a star keeps its own static radiance and its own
colour and simply never dims past 20% of them; the ramp above the floor is untouched, so the ordering and
the brightening towards the handoff survive. 0 restores the zero-at-the-ring behaviour, 1 makes distance
irrelevant and every star fully bright wherever it sits. The minimum contribution is
`Importance · fadeFloor · exposure · colour`, about 3,300× the 1/65,536 fixed-point quantum at the
defaults, so nothing is lost to the `uint` truncation in `Splat`.

`handoffDistance` is the only global end of the ramp: it is where every star reaches its full static
radiance. `exposure` is the single dial between "faint dusting" and "blown-out sky"; it exists because
`radiance ∈ [0,1]` alone cannot exceed the bloom threshold. **The default is 2, not the 6 first drafted**:
at 6, 47% of visible stars clipped a channel and 89 pixels were pure white, which destroys the spectral
palette. At 2 the measured frame had 12 clipped pixels of 635 lit, none white, and the warm/cool split
survived (§16).

**First thing to tune on screen:** `fadeFloor` decides how much of the sky reads as a continuous dusting
rather than as shells that appear one at a time; `exposure` sets the overall level, and `handoffDistance`
how steeply a star brightens as it closes. An importance-0 star still has `radiance = 0` and so contributes
nothing at any distance — that is the population's own definition, not the fade's.

### 8.2 Colour

`SpectralPalette` is extracted verbatim from `SectorGizmos`'s private `SpectralColors` array (D13):

| Class | Colour | Reads as |
|---|---|---|
| M | `(1.00, 0.55, 0.35)` | orange |
| K | `(1.00, 0.78, 0.45)` | amber |
| G | `(1.00, 0.95, 0.70)` | warm white |
| F | `(0.85, 0.92, 1.00)` | cool white |
| A | `(0.70, 0.82, 1.00)` | pale blue |

Converted with `Color.linear` before upload, because the `RenderTexture` is linear HDR and the palette
was authored for IMGUI/gizmo display. `SectorGizmos` is updated to read the shared table; its behaviour
does not change, and the 93-test suite does not observe it.

This is a placeholder palette, consistent with art direction ("White and pale blue for stars and
important highlights") and with `StarData.Radius`/`SpectralClass` being flagged placeholders in the
existing spec (§13 risk 7).

---

## 9. Phase 2 — near-star handoff (design sketch only, D19)

**What Phase 1 delivers for it:** `nearStarBuffer`, filled and bound every frame to `Closestars` on the
existing `Close stars Visual Effect`. Nothing else. The graph is the user's to author.

**The contract:**

| Property | Value |
|---|---|
| Graph asset | `Assets/CloseStarsVFX.vfx` (exists) |
| Exposed parameter | `Closestars`, type `GraphicsBuffer` (exists) |
| Binding | `visualEffect.SetGraphicsBuffer("Closestars", nearBuffer)` |
| Record stride | 32 bytes — `float3 position; float radiance; float3 colour; float distance;` |
| Capacity | 2,048 slots, fixed; unused slots written with zero radiance |
| Coordinate space | render space (the VFX object sits at the origin, so buffer positions are world positions) |
| Population | own sector + Chebyshev ring 1, ~540 stars at 2% density |

**What the graph must do (sketch):** one particle per buffer slot, quad output, position from the
buffer, size and intensity from `radiance`, colour from `colour`. Slots with zero radiance should be
collapsed to zero size — VFX iterates the buffer's full capacity, so a count or a radiance threshold is
needed to keep empty slots invisible. The exact mechanism is deliberately unspecified; it depends on the
graph structure, which the user owns.

**Exclusive handoff (D10):** a star is either a pixel or a particle, never both. That is why §7.3
partitions rather than duplicates, and why the layer-swap artefact in §7.3 exists.

**Deferred:** fading across the boundary, cross-dissolve between layers, per-star temporal smoothing.
All require the two layers to exist first.

---

## 10. Known limitations and risks

| # | Limitation | Why accepted now | Likely fix |
|---|---|---|---|
| 1 | The sky is not perfectly static: the population set changes as the player moves, so new stars enter at the 5,250 population rim | D2 — render what exists, measure first | **Partly fixed**: the §8.1 fade enters every star at its floor (20% of its static radiance, ≤ 0.35 intensity at exposure 2) rather than at full brightness, so an arrival at the rim is faint rather than a flash. It is still a jump, because a star drawn below the floor would be an invisible star. The remaining seam is the pixel → particle handoff (item 2) |
| 2 | ~2,400 stars change layer at every sector boundary (whole slab flips pixels → particles) | Layers must exist before the handoff can be softened | Fade band around `nearSectorRing`, or distance-based handoff |
| 3 | 16.16 fixed point saturates at 65535 per channel | Unreachable in practice at this star count; the alternative caps at 1.0 and kills bloom | — |
| 4 | One buffer pixel = 2×2 screen pixels at half resolution; stars are blocks, not points | D9 — 4× cheaper, tunable | `bufferScale = 1.0` |
| 5 | No automated tests, no HUD readout | D17, D18 — look decisions are not testable assertions | Add a Core projection type and a HUD row once the look is agreed |
| 6 | Sky is rotation-locked, so there is no parallax at all; a 5,000-unit-away star and a 500-unit-away star subtend the same pixel | This is the requested behaviour: a permanent background | Near stars carry depth via the particle layer, which is exactly what Phase 2 is for |
| 7 | Colour palette is shared with gizmos and is a placeholder | D13 | New palette when art direction picks one |
| 8 | `MySky2.Core` gains nothing, so the projection maths is untestable in the current design | D18 | Extract a `SkyProjection` value type into Core if the layer survives review |

---

## 11. Verification

No automated tests are added. The gate is:

1. **The existing suite stays green.** Nothing in `MySky2.Core`, `Assets/Tests/**` or the three asmdefs
   changes, so the expectation is exactly **93 passed, 0 failed, 0 skipped** using the
   `production-status.md` §3 batchmode recipe (run from a throwaway copy; the open editor holds the
   lock).
2. **Console: 0 errors, 0 warnings** after the final compile.
3. **The visual checklist below, walked and reported item by item.**

### 11.1 Visual checklist (Play mode, `GalaxyTest`)

- [ ] On entering Play mode, `Background Quad` is at local z ≈ 999, scaled so its edges sit outside the
      viewport at FOV 60 — no black border at any aspect, no visible quad seam.
- [ ] Stars are visible in the Game view at all (the first result the project has ever had).
- [ ] Turning the camera moves the sky exactly with it: no lag, no swim, no parallax, no jitter.
- [ ] **Bright stars are visible at long range; dim ones only appear when close.** Fly slowly outward
      and watch a sector's faint population arrive later than its bright stars — this is the original
      complaint and the primary pass/fail item.
- [ ] Colour varies by spectral class; the sky is not monochrome.
- [ ] Bloom lights the brightest pixels; the sky is not a flat white sheet at default exposure.
- [ ] Nothing appears behind the camera; nothing appears at the screen edge that is not a real star.
- [ ] `F9` reset and `F5`/`F6`/`F7` warps rebuild the sky without a black frame or a permanent hole.
- [ ] `F2` (StarSystem) and `F3` (Planet) hide the layer entirely; `F1` brings it back.
- [ ] Frame rate does not visibly drop versus the pre-change baseline at 1080p.
- [ ] Console shows no errors or warnings during any of the above.

### 11.2 Failure injection (do once, on purpose)

- [ ] Delete the child quad in the editor and enter Play mode → one clear `LogError` naming the quad,
      component disabled, rest of the rig still runs. Restore the quad afterwards.

---

## 12. Explicitly out of scope

- Any change to `MySky2.Core`, `StarProgression`, `SectorStarCache`, `SectorStreamer` or the gates.
- Softening the generation stair step, distance fades, cross-dissolves (§10 items 1–2).
- Authoring the VFX graph, particle look, particle physics or shader work for Phase 2.
- Star twinkle, scintillation, atmospheric effects, nebulae, galactic band, skybox.
- StarSystem and Planet backdrops.
- HUD instrumentation, toggles, profiling counters.
- New test files.
- Editing `SampleScene`, `Assets/TutorialInfo/*`, `Assets/Readme.asset`,
  `Assets/InputSystem_Actions.inputactions`, or `ProjectSettings/*`.
- Removing the quad's `MeshCollider`, or changing its serialized material.

---

## 13. Work order after approval

1. **Extract `SpectralPalette`** from `SectorGizmos` and repoint the gizmo to it. Behaviour-identical
   refactor; confirms the suite is still 93/93 before any new surface exists. *(Checkpoint.)*
2. **Add `StarField.compute` and `StarFieldQuad.shader`**, then `SkyStarRecord`, `NearStarRecord` and
   `StarFieldRenderer`. Compile only; no scene changes yet. *(Checkpoint: 0 errors, 0 warnings.)*
3. **Wire the component** onto `Main Camera` in `GalaxyTest.unity` and assign the compute shader.
   Nothing else in the scene is touched. *(Checkpoint.)*
4. **Enter Play mode** and walk §11.1 item by item, then the §11.2 failure injection.
5. **Run the batchmode suite** per `production-status.md` §3 and report the counts.
6. **Stop for review.** Do not start Phase 2, and do not add fades or HUD rows, until the look is agreed
   on screen.

---

## 14. Reporting and definition of done

| Report item | Required content |
|---|---|
| Files created | Exact paths under `Assets/Scripts/MySky2.Game/Starfield/`; confirm nothing outside that folder, `GalaxyTest.unity`, `SectorGizmos.cs` and `Assets/Docs` changed |
| Confirmation | `MySky2.Core`, `Assets/Tests/**` and all three asmdefs are byte-identical to before |
| Suite | 93 passed / 0 failed / 0 skipped, with the batchmode evidence |
| Console | Error and warning counts after the final compile |
| Checklist | §11.1 and §11.2 walked, each item reported pass/fail, with the starfield *observed* — a visual claim is unverified until Play mode has actually been watched |
| Deviations | Anything implemented differently from this document, with reasoning |
| Screenshot | One Play-mode frame at default exposure, so the look can be reviewed without re-entering the editor |

**Definition of done for Phase 1:**

1. Stars render as pixels in the Game view on a rotation-locked quad at 999 units.
2. Bright stars are visible from farther away than dim ones — the item this whole spec exists for.
3. No ordering, no sort, additive accumulation; screen culling on the GPU.
4. `nearStarBuffer` is filled and bound to `Closestars` even though the graph is not yet authored.
5. 93/93 tests still pass; console clean.
6. §11 walked and reported.
7. **Stop.** No Phase 2 work, no tuning beyond the serialized fields.

---

## 15. Open questions deferred

These were deliberately not answered, and should be revisited after the first on-screen result:

1. **Should the rim fade?** D2 defers it. The likely first refinement is a brightness ramp over the last
   500 units of the view sphere, which would remove limitation 1 without touching the gate.
2. **Is own-sector + ring 1 the right particle population?** ~540 is a reasonable field, but the seam at
   the boundary (§10 item 2) may force a distance-based rule instead.
3. **Should `radiance` get a floor?** An importance-0 star is invisible even at close range (§8.1).
4. **Does the near layer want a cross-dissolve?** Requires Phase 2 to exist.
5. **Does the projection maths deserve a `MySky2.Core` type and tests?** If the layer survives review,
   yes — the cull boundary is exactly the kind of silent error the project's test gate exists for.
6. **Full resolution instead of half?** One serialized field; decide by eye.

---

## 16. Implementation notes — Phase 1 as built (2026-11-30)

Phase 1 is implemented. This section records what differs from the design above, and the measurements
that drove those differences.

### 16.1 Measured in Play mode (`GalaxyTest`, Game view 1048×584)

| Observation | Value |
|---|---|
| Background stars splatted | **5,704** |
| Near stars handed to `Closestars` | **547** (own sector + ring 1 — matches the ~540 estimate) |
| Quad | local `(0, 0, 999)`, scale `(2111.46, 1176.62, 1)`, identity rotation — frustum-covering, aspect correct |
| Camera clear flags | `SolidColor` while the layer shows, original (`Skybox`) restored when hidden |
| Camera far clip | 6000, unchanged (the 999-unit quad is well inside it) |
| Render target | `ARGBHalf`, 524×292 at `bufferScale 0.5` |
| Lit pixels (exposure 6) | 639, of which 298 clipped a channel and 89 were pure white — **too hot** |
| Lit pixels (exposure 2) | 635, of which 12 clipped and 0 pure white; 300 warm / 137 cool |
| Frame gating | `FrameKind.StarSystem` → quad renderer off; `Galaxy` → on |
| Console | 0 errors, 0 warnings through compile, Play and frame switching |

### 16.2 Deviations from the design

| Item | Design | As built | Why |
|---|---|---|---|
| `NearStarRecord` | 28 bytes: position, colour, radiance | **16 bytes: one `float4` — position + gradient ramp** | The authored graph does its own colour lookup and brightness; the record is now exactly the `float4` it samples, and 16 bytes needs no padding argument (§6.2) |
| `exposure` default | 6 | **2** | Measured: at 6, half the sky clipped and the palette was lost (§8.1) |
| Radiance ramp | `saturate(1 − d / 5000)` over the view distance | **Zero at the star's generation ring, full at `handoffDistance` = 1,000** | The old ramp erased the band the gate populates — a ring-4 star averaged ~0.08 at 4,000 units — so distant stars existed but could not be seen (§8.1) |
| Ramp floor | none (zero at the ring) | **`fadeFloor` = 0.2, clamped on the GPU** | With zero at the ring, 48% of sky stars accumulated nothing at rest: a shell's faintest member sits on its own zero. The floor keeps the ramp's shape and ordering and makes every drawn star visible (§8.1, §16.4) |
| Quad rotation | `Quaternion.Euler(0, 180, 0)` | **`Quaternion.identity`** | The 180° turn mirrored the sky in X; identity is correct because the Quad's −Z normal already faces the camera (§2.1) |
| Camera clear flags | untouched | **`SolidColor` while visible** | The skybox was drawn over the quad and hid the entire layer; original flags restored when the layer is hidden (§2.1) |
| Quad width | `sizeY · aspect · overscan` | `sizeY · aspect` | Applying overscan to both axes stretches the image by 1.02 |
| `MySky2.Game.asmdef` | unchanged | **`Unity.VisualEffectGraph.Runtime` added to references** | An asmdef only sees the assemblies it lists; `UnityEngine.VFX` would not resolve otherwise. Socket-level reference, not a new package |
| Compute shader reference | hand-authored scene YAML `fileID` | assigned through the editor | The hand-written `fileID: 4800000` did not resolve for a `.compute` asset; the editor wrote the correct one |
| `SpectralPalette` location | `MySky2.Game/Starfield/` | as designed | `SectorGizmos` now references it, so Scene and Game view cannot disagree |

### 16.3 Alignment verification

The mirror bug was found by eye and then measured, not fixed by inspection. Two independent checks:

| Check | Result |
|---|---|
| Projection vs buffer (601 stars) | **570 hit the computed pixel, 76 the X-mirrored pixel** — the compute shader's projection is correct |
| Quad rotation A/B, 527 on-screen stars | yaw 0 → **185 true / 31 mirror**; yaw 180 → **31 true / 185 mirror** |

The A/B is exactly symmetric, which is what proves the 180° yaw was the sole cause and identity is the
sole fix. (Hit rates are well under 100% because most stars are dim after tonemapping and fall below the
sampling threshold; the symmetry, not the absolute count, is the evidence.)

### 16.4 Brightness fade as built and measured

Implemented exactly as §8.1 describes: `SpawnDistance` replaced the record's `Distance` (same 32-byte
stride), `_ViewDistance` became `_HandoffDistance` in `StarField.compute`, the fade is evaluated on the
GPU from `length(position − camera)`, and the ramp is clamped to `fadeFloor`. One Play-mode frame,
`GalaxyTest`, camera at rest, 5,704 sky stars, `exposure` 2, `fadeFloor` 0.2:

| Gate ring (spawn distance) | Stars | Raw fade, minimum | Mean fade (floored) | Mean intensity | Max intensity |
|---|---|---|---|---|---|
| 2 (2,000) | 487 | 0.000 | 0.201 | 0.103 | 0.283 |
| 3 (3,000) | 1,539 | 0.000 | 0.229 | 0.230 | 0.744 |
| 4 (4,000) | 2,381 | 0.000 | 0.264 | 0.396 | 1.388 |
| 5 (5,000) | 1,297 | 0.000 | 0.320 | 0.600 | 1.631 |

Every ring contains a star whose raw fade is exactly 0, which is the structural point: the gate opens a
whole sector shell at once, so the lowest-importance member of a shell sits on its own ring boundary.
Without the floor those stars accumulate nothing — the same frame read 352 lit pixels of 153,008, total
luminance 98.9, and 2,727 of 5,692 stars (48%) below 0.001. With the 0.2 floor it reads **645 lit pixels**
(pre-fade reference: 635) and total luminance **163.0**, with **0 stars below 0.001** and none below the
1/65,536 fixed-point quantum: the dimmest star in the sky contributes 0.050, about 3,300× the quantum. So
the field is back to its original density while keeping the ordering the ramp exists for — mean intensity
still climbs 0.10 → 0.23 → 0.40 → 0.60 from ring 2 to ring 5.

Remaining levers: `fadeFloor` sets how flat the sky reads (0 restores the shell-by-shell look of the
zero-clamped version, 1 makes distance irrelevant); `exposure` sets the whole level; `handoffDistance`
sets how quickly a star brightens to its static radiance as it closes.

**Tuning by hand.** Every one of those is a serialized field on the component with a `[Range]` and a
tooltip, so the look is dialled in the inspector and not in code. `fadeFloor`, `exposure`,
`handoffDistance` and `nearSectorRing` are read on every dispatched frame; `bufferScale` rebuilds the
render target; `quadDistance` and `frustumOverscan` re-fit the quad on the frame after they change
(`PlaceQuad` compares against the values it last applied), so no field needs a reload to take effect.

Unity reverts Play-mode edits on Stop, which is the one thing that makes eyeballing awkward. The
component's inspector therefore adds *Save Play-mode tuning as defaults* (`StarFieldLookDefaults`, in the
editor-only assembly `MySky2.Game.Starfield.Editor`): while it is armed, the values the component holds as
Play exits are snapshotted into `EditorPrefs` on the way out and written back into the scene's component on
the far side of the transition, as one undoable step with the scene marked dirty. Only serialized numbers
cross — references and the script field are never touched — and disarming clears any snapshot.

### 16.5 Not verified

- **The image was not reviewed by me.** The measurements are buffer and readback statistics; they prove
stars are splatted, culled, accumulated, composited and correctly positioned, not that the result looks
right. The §11.1 checklist — pop-in feel, parallax lock, bloom, colour, aspect edges — is the user's to
walk (and is being walked: the mirror was reported from the screen).
- Warp, `F6`/`F7` jumps and `F9` reset were not exercised with the layer visible.
- The ~2,370-star layer flip at a sector crossing (§10 item 2) is unchanged and unmeasured on screen.
- Two console entries appear during a script reload — an MCP WebSocket message from the bridge and a
Unity "Deleting invalid font reference" from the IMGUI font recreated by `DebugHud`. Neither comes from
the starfield; both clear on their own and the console reads zero entries afterwards.
