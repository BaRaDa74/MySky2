# MySky2 — Solar System Entry (Stage 6.1)

**Status:** implemented (2026-12-02, commit `15ff451f`); 13 EditMode tests green. The Play-mode
checklist (§12.2) is **not yet observed**, and the HUD rows in §9.6 were not applied — see
`production-status.md` §3–§4 for the deviations.
**Date:** 2026-12-02
**Scope owner:** gameplay / rendering boundary
**Related documents:** `Assets/Docs/mysky2-stage1-spec.md` (§10 frames, §11 rig),
`Assets/Docs/starfield-renderer-spec.md`, `Assets/Docs/artStyle.txt`,
`Assets/Docs/production-status.md`

---

## 1. Purpose

Define a small, deterministic, retro-vector way to take the player from interstellar flight
into the solar system of the star they approached, and back out again.

The player experience is:

1. Fly toward a star in galaxy space. It is a point in the VFX star layer.
2. Inside 600 galaxy units a low-poly star body appears at the star's real position and
   grows naturally, replacing the point.
3. Inside 250 units the existing gravity well begins to brake the craft. Inside 25 units,
   if the star is within 30° of the view direction, entry arms (HUD: `ENTRY READY`).
4. Entry fires automatically: the frame changes to the star's system, the craft is locked
   facing the star, and a 2.5 s glide carries it from 25,000 to 20,000 system units.
5. Control returns inside a system containing a faceted star at 30% of screen height and
   3–5 static wireframe planets between 100,000 and 450,000 system units.
6. The galaxy starfield is replaced for the visit by a frozen point cloud built from the
   close-star buffer at the moment of entry; the VFX object is snapped to the camera
   position (translation only) so the cloud has no parallax.
7. Flying out past the exit volume — 500,000 system units in the plane, 50,000 units
   vertically — swaps back to galaxy space instantly at the same logical position; the
   star body is already visible there because the proxy reaches to 600 galaxy units.

The whole system fits inside 1,000 × 1,000 galaxy units in the plane and ±50 vertically,
which is what keeps every rendered coordinate in single-precision comfort.

---

## 2. Non-goals

Explicitly out of scope for this iteration:

- planetary approach, landing, terrain, atmospheres, moons, belts, stations, asteroids;
- collisions, damage, fuel, sound;
- animated orbits, rotation of bodies, or any time-dependent system state;
- system names, maps, scanning, discovery state, saving;
- realistic astronomy, real star catalogues, habitable zones;
- lighting: no directional lights, no PBR, no shadows, no new post-processing;
- new packages, new compute kernels or GPU-side backdrop processing. URP, the existing
  compute shader, VFX Graph and IMGUI only;
- a general-purpose renderer for arbitrary systems; this is one star + N planets.

---

## 3. Current state (facts this spec builds on)

- **Approach already exists.** `StarApproachEvaluator` finds the nearest `StarData` in
  `SectorStarCache.Visible`; `ApproachTuning` is 250 / 60 / 25 galaxy units with a 0.15
  floor; `StarApproach` carries `Star`, `Distance`, `Stage`, `SpeedFraction`,
  `EntryReady`. `GalaxyDebugDriver.UpdateApproach()` applies the speed fraction and, at
  entry, only writes a log line.
- **Frames already exist.** `FrameKind` is Galaxy / StarSystem / Planet. `FrameGraph`
  converts with origin + rotation + `ChildUnitsPerParentUnit`. StarSystem is registered
  at **1:1** on the player's start point, Planet at 1000:1. Switching frames preserves
  logical position; the camera does not move. `TestSystem.Create(seed, starPosition)`
  already accepts an arbitrary star position, but the rig always passes the start point
  and builds the graph once in `Awake`.
- **The starfield is a pixel plate.** `StarFieldRenderer` splats every star outside the
  player's sector ring 1 onto a camera-locked quad at 999 units; ring ≤ 1 goes into the
  `Closestars` buffer as one `float4` (position + palette ramp) per star, consumed by
  `Assets/CloseStarsVFX.vfx` (capacity 5000). The layer is Galaxy-only: in StarSystem the
  quad is disabled and the near buffer is zeroed.
- **The close-star VFX is local-space and its output does not depth-test** (verified in
  the graph). Particles can therefore be moved by moving the object transform, but they
  cannot be occluded by scene geometry, and a filled mesh cannot hide a particle by depth
  alone.
- **There is no system content.** No star mesh, no planets, no scene objects, no
  materials beyond the starfield quad. The only "system" is the `TestSystem` data used by
  the debug frame keys.
- **The rig renders in sector-relative space.** `ToRenderSpace` subtracts the player's
  sector centre, so the camera is always within ±500 of the origin; everything placed
  through it re-bases automatically at a sector crossing.
- **Renderer state:** the scene camera currently clears to the default skybox
  (`m_ClearFlags: 1`); this feature changes it to a solid black clear (`SolidColor`),
  which is the background the close-star VFX was designed against. FOV 60°, near 0.3,
  far 6000 (raised to fit the 999-unit quad), bloom active in the default volume.

---

## 4. Decisions taken in the design interview

| # | Decision | Choice |
|---|---|---|
| D1 | Entry moment | Short scripted glide, symmetric with the approach, not an instant snap |
| D2 | Trigger | Automatic at the existing 25 galaxy-unit entry radius |
| D3 | Minimum contents | Star + 3–5 planets, no orbit lines in this pass |
| D4 | Exit | Fly out past a boundary volume; instant swap back to galaxy space |
| D5 | StarSystem scale | Scaled frame: **1000 system units per galaxy unit** |
| D6 | Glide camera | Locked facing the star; mouse look ignored for the duration |
| D7 | Star body | Low-resolution geosphere in the star's spectral colour |
| D8 | Planets | Wireframe globes, static, no orbital motion |
| D9 | Backdrop | Freeze the close-star buffer on the CPU into a background sphere; snap the VFX object to the camera position |
| D10 | Planet distances | Naturalistic sequential orbit radii, ~10 s between orbits at cruise |
| D11 | Orbits | Static orrery; no time-dependent positions |
| D12 | System speed | Same HUD number, one tenth the galaxy feel (see §10) |
| D13 | Arrival | Fixed standoff in front of the star, system laid out beyond it |
| D14 | Glide speed | Forced glide speed; the wheel setting is preserved and restored afterwards |
| D15 | Facing gate | Entry arms only when the star is within a 30° cone of the view direction |
| D16 | Revisits | Fully deterministic from the star's ID: same system every visit, every session |
| D17 | Exit shape | 500,000 units in the system plane, 50,000 units vertically: the plane is thin, so climbing out is the quick route |

---

## 5. Coordinate and scale model

### 5.1 The frame

`CoordinateFrame(FrameKind.StarSystem, FrameKind.Galaxy, starAbsolute, yaw, 1000.0)`

- Origin in parent: the system star's `GalaxyPosition.ToAbsoluteUnits()`.
- Rotation: deterministic yaw from the system seed (same value used to orient the system).
- Scale: `ChildUnitsPerParentUnit = 1000`, i.e. **1 galaxy unit = 1,000 system units**,
  and `GalaxyUnitsPerActiveFrameUnit` reports `0.001` in the HUD.

The star sits at `(0, 0, 0)` in system space.

### 5.2 Why this scale solves precision

At galaxy scale the system is at most 500 units from its star (50 vertically), and inside a
system the render origin is **the visited star**, not the player's sector centre, so every
body is placed through `ToRenderSpace` within ±500 units. Single-precision resolution there
is about 1e-5 units — far below a wireframe line or a planet's silhouette. No origin
override, no double-precision camera, no scaled parent transform is required.

The rule that makes this true: **system bodies are positioned through `ToRenderSpace` from
their galaxy-space position**, exactly like the starfield stars. Because the origin is the
star, the camera never re-bases while the player flies around inside (§13 risk 6), so the
planets and the star are placed once and stay correct for the whole visit. Galaxy space
keeps its sector tiling; a system explicitly does not need it, and the galaxy streamer is
idle there for the same reason.

### 5.3 Entry and exit are position-preserving

- Entry: the player's galaxy position is 25 units from the star. Converted into the
  system frame it is exactly 25,000 system units along the same bearing. No teleport.
- Exit: the player is at or past the exit volume (§7.5) — at least 500,000 units from the
  star in the plane, or 50,000 vertically. Converted back it is at least 500 (or 50)
  galaxy units from the same star. No teleport.
- Both conversions go through `FrameGraph.Convert`; the 1e-9 reversibility contract holds
  at these magnitudes.

### 5.4 Star angular size

With the star radius `R = 3,500` system units and a standoff `d = 20,000`, the angular
diameter is `2·atan(R/d) = 19.86°`. For a 60° vertical FOV the fraction of screen height is

```
fraction = atan(R / d) / tan(fovY / 2)
         = atan(0.175) / tan(30°)
         = 0.298
```

so the star occupies about **30% of screen height** on arrival, as requested. The standoff
is derived from the desired fraction by

```
d = R / tan(fraction · tan(fovY / 2))
```

and is kept at 20,000 by choosing `R = 3,500`; the target fraction is the tuning value,
the radius is the constant.

The same radius, expressed in galaxy units, is 3.5 — the star proxy in galaxy space uses
exactly this radius, which is what makes the proxy → system handoff continuous:

| Distance | Body | Angular diameter |
|---|---|---|
| 600 galaxy u | proxy | 0.67° |
| 25 galaxy u | proxy | 16.0° |
| 20 galaxy u (standoff) | system star | 19.9° |
| 500 galaxy u (exit) | proxy | 0.80° |

---

## 6. System layout

### 6.1 Determinism

A system is a pure function of `(galaxySeed, StarId)`. No `UnityEngine.Random`, no
`System.Random`, no scene state, no time.

```
systemSeed = HashMix.Mix64(galaxySeed ^ (ulong)starId.Cell.GetHashCode() * 0xD6E8FEB86659FD93UL)
```

(The exact mixing constant is an implementation choice; the contract is that the same
pair always produces the same layout and that two different stars in the same
neighbourhood produce different layouts. Tests assert both.)

Channels follow the existing `TestSystem` pattern: `0x21` orbit angle, `0x22` planet
radius, `0x23` planet count, `0x24` planet colour index.

### 6.2 Star

| Property | Value |
|---|---|
| Position | system origin `(0,0,0)` |
| Visual radius | 3,500 system units (placeholder, fixed) |
| Spectral colour | `StarData.Spectral` through `SpectralPalette` |
| Geometry | low-resolution UV geosphere, 16 longitude segments × 10 latitude bands |
| Shading | unlit flat facets, per-face brightness baked into vertex colours |
| Motion | none |

`StarData.Radius` (0.5–20 in the galaxy model) is deliberately **not** used for the
visual radius in this pass: varying it would break the fixed 30% arrival framing. It can
drive planet sizes or future star classes without changing this spec's entry geometry.

### 6.3 Planets

| Property | Value |
|---|---|
| Count | 3–5, deterministic |
| Orbit radii | 100,000; 200,000; 300,000; 400,000; 450,000 system units, sequential |
| Orbit shape | circle in the system's XZ plane, deterministic start angle per planet |
| Orbital motion | none (static orrery) |
| Body radius | 1,200–4,000 system units, deterministic per planet |
| Surface | `Barren` or `EarthLike`, deterministic per planet; at least one Earth-like per system |
| Geometry | barren: built-in sphere; Earth-like: icosphere with procedural land and sea |
| Colour | muted fixed palette, one entry per planet index; Earth-like adds a sea and a land colour |
| Orbit lines | none in this pass |

The surface type comes from its own hash channel (`0x2A`). The land seed comes from channel
`0x29` and depends on the system seed and the planet index only, so a change to the surface rule
can never move a coastline. See `planet-geography-spec.md` for the land and sea function.

Orbit spacing is 100,000 units ≈ **10 s at the base system speed** (10,000 u/s), with the
outermost compressed to 450,000 so the system never exceeds the exit radius. With 5
planets the last step is 50,000 units ≈ 5 s; that is accepted.

At 100,000 units a 3,000-unit planet is drawn at 0.4x (§6.5), so it subtends 1.4° — about
16 px of a 720-line view: a small disc, not a ball.

### 6.4 Moons

| Property | Value |
|---|---|
| Count | 0–2 per planet, deterministic (35% none, 45% one, 20% two) |
| Orbit radius | 4–10 planet radii, in the system's XZ plane |
| Orbital motion | none (static orrery) |
| Body radius | 0.04–0.14 of the planet's radius |
| Geometry | the built-in sphere, the planet's solid or land material |
| Colour | the planet's colour; no separate palette |

Hash channels `0x25` moon count, `0x26` phase, `0x27` orbit radius, `0x28` moon radius,
keyed by the slot `planetIndex * 2 + moonIndex` so sister moons never share numbers.

The outer planet sits at 450,000 and a moon adds at most 40,000, so no moon starts a visit
outside the exit volume. Bodies stay flat: every planet and moon is a child of
`SolarSystemRoot`, never of another body, so no transform scale can stack.

### 6.5 Distance scale

The drawn radius depends on the distance. Close up it is true; farther away it shrinks,
and it stops at a floor that is a small fraction of true, so a distant body is a point and
not an enlarged ball:

```
k = clamp(BodyNearRadii / (distance / trueRadius), BodyFarVisualScale, 1)
drawnRadius = trueRadius * k
```

with `BodyNearRadii = 8` and `BodyFarVisualScale = 0.4`.

- Closer than 8 radii: true size, and it grows as the craft flies in.
- 8–20 radii: it shrinks with the distance, from true to 0.4x.
- Farther than 20 radii: drawn at 0.4x true, a small point that only changes with the
  distance through its position.

The floor is 0.4, which is **ten times smaller** than the 4x enlargement this rule used
to cap at. The brake radius of the body speed limit (§8.1) is 1.5x the near radius, so the
craft starts to slow just as the body grows toward true size. At 100,000 units a 3,000-unit planet is drawn 1,200 units across the radius and
subtends 1.4° of angle (about 16 px of a 720-line view) instead of 3.4°.

Orbit positions never change. Only each body's own `localScale` changes, once per frame
(`BodyVisualScale.Factor` is the pure function; the tests assert it).

A moon has two rules. Its drawn radius uses the distance to the **moon**, not to its
planet, so it does not pop as the craft passes the planet. Its orbit offset is drawn at the
planet's factor, `drawnOffset = trueOffset * k_planet`, so the moon keeps its 4–10 planet
radii of room at the planet's true size, and at least 1.6 planet radii at its floor, so it can
never end up inside the planet.

A moon also gets its own rule, because it is a small fraction of its planet:

```
k_moon = clamp(MoonNearRadii / (distanceToMoon / moonRadius), MoonFarVisualScale, 1)
```

with `MoonNearRadii = 16` and `MoonFarVisualScale = 0.2`.

- Far away from the moon: drawn at 0.2x true, which is **half** the planet's 0.4x, so a
  moon reads as half its true fraction of the planet.
- Within 16 moon radii (and closer): true size, so a craft beside the moon sees it at its
  true fraction.
- The floor is half the planet's at every distance, so a moon is never drawn larger, in
  proportion, than its planet.

The system is planar: every orbit lies in the system's XZ plane, and the plane is tilted
deterministically relative to the galaxy. That is why the exit volume is much shorter on Y
(§7.5): climbing out of the plane leaves the system in about 5 s at base speed, while
leaving in the plane is the long route.

---

## 7. Entry state machine

`SystemEntryState` (private enum in the controller): `Galaxy` → `Armed` → `Gliding` →
`InSystem` → `Galaxy`.

### 7.1 Galaxy

Normal flight. The existing well applies (slowdown 250, capture 60, entry 25, floor 0.15).
The star proxy (§11.3) is visible when the nearest star is within 600 galaxy units.

### 7.2 Armed

Entered when **all** hold:

1. `ActiveFrame == Galaxy`.
2. `Approach.HasStar`.
3. `Approach.Distance <= 25` galaxy units (`ApproachStage.Entry`).
4. The angle between the camera forward and the direction to the star is **≤ 30°**.

There is no re-entry cooldown: the exit boundary is 20× the entry radius, so returning
requires a real approach, and the debug exit relocates outside the radius (§7.5).

Exits back to `Galaxy` if the distance rises above 25 units or the angle exceeds 30°.
There is deliberately no hysteresis in this pass (D15); the HUD shows the angle so the
gate is explainable. The HUD row reads `ENTRY READY`.

### 7.3 Gliding

On the frame `Armed` is satisfied, entry fires. In order:

1. Build the system layout and frame graph for `Approach.Star` (§6, §5.1).
2. Switch `playerState` to `StarSystem`, converting the current galaxy position —
   this places the craft at 25,000 system units on the approach bearing, facing the star.
3. Record `entryDistance = 25,000`, `standoff = 20,000`, the unit radial direction
   (star → craft), and `glideElapsed = 0`.
4. Lock input: no translation, no mouse look, boost cancelled (`FlycamInput` gains a
   control-lock flag). The wheel value is remembered, not changed.
5. Rotate the craft to face the star over 0.35 s if it is not already within 1°.
6. Capture the backdrop (§9.4) once, on the first glide frame.
7. Each frame: `t = smoothstep(0, 1, elapsed / 2.5)`;
   `distance = lerp(25,000, 20,000, t)` along the stored radial;
   camera orientation stays locked on the star.
8. At `elapsed >= 2.5 s`: state `InSystem`, unlock input, restore the wheel value.

The forced glide speed is 5,000 units / 2.5 s = **2,000 u/s average** (peak ≈ 3,000 u/s at
the middle of the smoothstep), which is about 2 galaxy units/s — slower than the well's
15 u/s floor, so entry reads as the star capturing the craft rather than as an
acceleration.

Edge case: if entry somehow fires closer than 20,000 system units (the player was inside
25 units but not facing, then turned), the glide runs **outward** from the current
distance to 20,000 over the same 2.5 s. This is documented behaviour, not a bug: the well
holds the craft at standoff.

### 7.4 InSystem

- `ActiveFrame == StarSystem`; no well, no approach evaluation, `SpeedScale = 1`.
- System speed multiplier applies (§10).
- Exit check every frame, in the star's system frame: `(x/500,000)² + (y/50,000)² +
  (z/500,000)² >= 1` → exit.
- The craft cannot enter the star: clamp its distance from the system origin to
  `1.1 × StarVisualRadius` (3,850 units) after integration, preserving direction. There is
  no collision system; this is one clamp that stops the most obvious immersion break.
- `F1` is debug: it forces an immediate exit (it first pushes the craft radially to
  26,000 units so it lands outside the 25-unit entry radius). `F2` is a no-op here, `F3`
  still switches to the planet frame for frame-math testing.
- HUD shows the system row (§9.6).

### 7.5 Exit

1. Convert the current system position to galaxy space (at least 500 galaxy units from
   the star in the plane, or 50 vertically).
2. Restore the galaxy-only frame graph and `ActiveFrame = Galaxy`.
3. Unfreeze the starfield: re-enable the pixel layer, restore the VFX object's transform
   to the origin, let `StarFieldRenderer` rebuild the live near buffer.
4. Restore the wheel speed and boost availability.
5. Hide the system bodies; show the star proxy (already visible at 500 units).
6. State `Galaxy` immediately. There is no cooldown: the boundary is 20× the entry
   radius, so re-entry needs a real approach; the debug exit relocates outside it.

The vertical semi-axis is 50,000, not 25,000. A 25,000 semi-axis would equal the entry
radius: a craft arriving from a high system latitude would land on, or outside, the
vertical boundary and exit during the glide. 50,000 leaves 25,000 of margin for the worst
case — entry at 25,000 units straight along the plane normal — and still exits in about
5 s at base speed.

The swap is instantaneous by design (D4). Position and facing are preserved, so the only
visible change is the pixel sky returning and the system bodies disappearing. The star
itself is continuous because the proxy has the same angular size at 500 units as the
system star at 500,000.

---

## 8. Speed model

The wheel number is the player's "feel" number and is unchanged by entry.

| Frame | Units per wheel unit | Wheel 100 means | HUD `Speed` row |
|---|---|---|---|
| Galaxy | 1 | 100 u/s | 100 |
| StarSystem | 100 | 10,000 u/s | 100 (effective 10,000 u/s) |

`systemUnitsPerSecond = wheel × 1000 × 0.1`, i.e. one tenth of the frame-consistent speed.
The `Effective` value is shown as a secondary number so the HUD is never lying:

```
Speed      100  (10,000 u/s)   base 100   boost off
```

- Boost remains ×10 in both frames.
- The wheel range is unchanged in naming (1–10,000 feel units), so system speeds span
  100–1,000,000 u/s. At the top end the system is crossed in about half a second; that is
  the player's choice, not a bug.
- During the glide the speed setting is ignored; the glide is position-interpolated, not
  velocity-integrated. This avoids a second position update in the same frame and keeps
  the 2.5 s duration exact.
- The existing `UpdateApproach()` reset of `SpeedScale` to 1 outside Galaxy stays, but it
  must not fire during `Gliding` (the glide owns the motion).

### 8.1 Body speed limit

A planet or a moon also slows the craft. The band uses the same radii as the drawn size
(§6.5): the brake starts 1.5x the near radius out, where the body is still growing toward true
size, so the craft is close when the speed falls.

| Body | Brake starts | Held at |
|---|---|---|
| Planet | 9.6 radii (`BodyNearRadii x BodyBrakeMultiple`) | 2 radii (`BodyOrbitRadii`) |
| Moon | 19.2 moon radii (`MoonNearRadii x BodyBrakeMultiple`) | 3 moon radii (`MoonOrbitRadii`) |

In system units a moon brakes and holds closer than its planet, because a moon is much smaller:
19.2 moon radii is at most 2.7 planet radii.

Inside the brake radius the body multiplies the wheel's speed by a fraction:

```
fraction = BodyOrbitSpeedFraction + (1 - BodyOrbitSpeedFraction) *
           (distance - orbitRadius) / (brakeRadius - orbitRadius)      in [BodyOrbitSpeedFraction, 1]
```

- One path, no second speed cap: the fraction multiplies the existing `SpeedScale`, so it can
  only make the craft slower. The wheel stays the number the player chose.
- The fraction is 1 at the brake radius and `BodyOrbitSpeedFraction` at the orbit radius. The
  craft keeps moving at the orbit band, so a later step can take it to the surface. Impact with
  the body is not tested here; surface landing covers it.
- The time to cover the band follows the wheel setting: a fast setting arrives sooner, and the
  craft keeps moving at the orbit. At base wheel (100, i.e. 10,000 u/s) a 60 Hz frame moves 167
  units.
- At the maximum wheel with boost a frame step can be larger than the whole band, so the craft
  may reach the body; impact is handled in the surface landing stage.
- A body slows only a craft that moves toward it. A craft that moves away keeps the wheel's
  speed, so the orbit band is never a trap.
- The tightest body wins: the smallest fraction over every planet and every moon of the system.
  A moon is measured from its drawn position, at the planet's scale, like its size.
- `BodySpeedLimit` is the pure function and `SystemBodyView.SpeedFraction` the per-frame result;
  the tests assert both. The HUD has no row for it: the `Speed` row already shows the effective
  speed, which falls when a body applies the brake.

---

## 9. Rendering plan

Everything here is unlit, vertex-coloured, procedural and texture-free: the retro vector
language in `artStyle.txt` §3.

### 9.1 Star geosphere

- One mesh, radius 1, 16 longitude segments × 10 latitude bands, non-indexed triangles so
  every face can carry its own vertex colour.
- Per-face colour: `spectralColour × (0.55 + 0.45 · max(0, dot(n, L)))` with a fixed
  `L = normalize(0.3, 0.7, 0.5)`. This bakes a single hard key light into the mesh and
  needs no Light component; the facets read immediately.
- HDR intensity 1.2–2.0 so the existing bloom catches the bright faces without turning
  the star into a white blob.
- Transform: position at the star's render position, uniform scale 3,500.
- Backface culling on; depth write on. The star occludes the planets behind it; the VFX
  layer is additive and does not depth-test, so backdrop points are handled separately
  (§9.3, §9.4).

### 9.2 Planets

- One wireframe mesh per planet (5 draw calls maximum), radius 1, 12 meridians ×
  6 parallels as a `MeshTopology.Lines` index buffer.
- Muted palette indexed by planet: `(0.55,0.62,0.70)`, `(0.70,0.60,0.45)`,
  `(0.55,0.65,0.55)`, `(0.65,0.55,0.60)`, `(0.45,0.55,0.65)`.
- Unlit, alpha-blended or additive at 0.6–0.9 brightness; 1-pixel lines (URP); no thickness
  expansion, no geometry shaders, no new packages.
- Position from the system layout, placed through `ToRenderSpace` once at entry (the render
  origin is the star for the whole visit); scale by the planet's radius.
- Drawn radius and moon offsets follow §6.5: one placement pass per frame after the camera
  moves, scaling that body only.
- Placement happens **after** the visit state leaves `Galaxy`. `ToRenderSpace` anchors on the
  star only while `InSystemSpace` is true, so placing the planets in the entry frame itself
  offsets every one of them by `star - sector centre` (up to 500 units per axis, Y
  included) — they end up in a different plane from the star and out of reach inside the exit
  volume.
- No labels, no orbit lines, no selection markers in this pass.

### 9.3 Star proxy in galaxy space

A single geosphere mesh, same material as the system star, scaled to **3.5 galaxy units**
and placed at the nearest star's galaxy position through `ToRenderSpace`.

- Visible when `Approach.HasStar` and `Distance <= 600` galaxy units, and only in the
  Galaxy frame.
- Its purpose is to hide the VFX-point → geosphere pop: at 600 units it is 0.67° wide,
  already larger than the VFX point it covers, and it grows continuously to 16° at 25
  units.
- The VFX output does not depth-test, so the filled sphere cannot hide the point. While
  the proxy is visible, `StarFieldRenderer` omits that `StarId` from the near buffer (it
  already rebuilds the buffer every frame), so the point is simply not emitted; the slot
  returns when the proxy hides.
- The proxy is the same body at the same radius in galaxy units as the system star at
  1/1000 scale, so entry and exit are size-continuous.

### 9.4 Frozen backdrop

At the first glide frame the close-star buffer is converted, on the CPU, into a
camera-following background sphere. No kernel, no dispatch, no new GPU state: the renderer
already holds every position in `near` at the moment entry fires.

```csharp
// StarFieldRenderer, called once at entry
void CaptureBackdrop(Vector3 cameraRenderPosition)
{
    for (int i = 0; i < near.Count; i++)
    {
        Vector3 d = near[i].Position - cameraRenderPosition;
        if (d.sqrMagnitude < 1e-6f) continue;
        nearUpload[i] = new Vector4(normalize(d) * BackdropRadius, paletteRamp);
    }
    nearBuffer.SetData(nearUpload);
    backdropMode = true;
}
```

- `BackdropRadius = 4,000` render units: inside the 6,000 far clip, beyond every system
  body. Because the particles are screen-space sized and the output does not depth-test,
  the radius is not load-bearing for look, only for clipping safety.
- Slots at or beyond `near.Count` keep `EmptyNearPosition`; nothing else is written.
- The palette ramp in `.w` is preserved, so the backdrop keeps each star's colour.
- While `InSystem`, the VFX object's transform is set to the camera position every frame
  (translation only; rotation stays identity) so the cloud has no parallax. On exit the
  transform returns to the origin.
- `StarFieldRenderer` gains a retained mode: in StarSystem it must **not** zero the near
  buffer or unbind `Closestars`; it skips `BuildLists`, `UploadStars`, `Dispatch` and
  `BindNearBuffer` and leaves the frozen buffer bound. The pixel quad stays disabled.
- The frozen cloud is additive and not depth-tested, so it draws over planets and the
  star. At the muted body colours this reads as background noise rather than an occlusion
  error; the play checklist checks it. If it is distracting, enable depth test on the VFX
  output (the cloud sits at 4,000, behind everything) — a graph setting, not a code
  change.

Known limitation: the close-star buffer contains only the player's sector ring (roughly
hundreds to ~2,400 stars), so the frozen sky is sparser than the pixel layer and is
weighted toward the entry neighbourhood. Turning around may reveal a thin sky. If play
testing finds it too empty, widen the capture ring to 2 at the moment of freezing (the
cost is paid once, at entry) without changing anything else in this spec.

### 9.5 Camera and clipping

- Keep near 0.3, far 6000, FOV 60; everything in a system is within ±500 render units and
  the backdrop sits at 4,000.
- Change the scene camera to a **solid black clear (`SolidColor`)**. The current scene
  clears to the default skybox, which is what `StarFieldRenderer` restores; the VFX is
  designed against black, so the system must never fall back to a skybox.
  `StarFieldRenderer.ApplyClearFlags(false)` becomes harmless once the scene camera is
  solid, but the system frame should assert solid black rather than assume it.
- No new lights, no shadow settings, no post-processing changes.

### 9.6 HUD

`LineCount` 12 → 14 (panel height 274 px at 720 lines, still inside the screen).

Replace the current `Approach` row with:

```
Entry      READY  Star(...)  24.3 u  facing 8°   // or ENTERING 1.4s / IN SYSTEM
System     Star(...) M  4 planets   d 120,000 u  // only inside a system
```

and change the speed row to show both numbers:

```
Speed      100  (10,000 u/s)   base 100   boost off
```

The existing `Frame` row already shows `1 frame unit = 0.001 galaxy units`, which makes
the scale change legible. Keep it.

---

## 10. Proposed structure

Core (`MySky2.Core`, no `UnityEngine`):

| Type | Responsibility |
|---|---|
| `Systems/SolarSystemLayout` | `Create(galaxySeed, StarData)`; star spectral, planet count, orbit radii, angles, body radii; pure data. Also exposes the exit test and the star-distance clamp as pure functions |
| `Systems/SolarSystemFrame` | Builds the `FrameGraph`: galaxy → star-anchored StarSystem (1000:1) → Planet at planet[0] (1000:1), so `F3` keeps working |
| `Approach/EntryGate` | Pure predicate: frame, distance, facing angle |
| `Approach/GlideProfile` | `DistanceAt(elapsed)` over 2.5 s, smoothstep, endpoints 25,000 → 20,000 |

Game (`MySky2.Game`):

| Type | Responsibility |
|---|---|
| `Rig/SystemEntryController` | Owns the state machine, glide, frame swap, input lock, exit; called from `GalaxyDebugDriver.LateUpdate` |
| `System/SystemBodyView` | Builds and positions the star and planet meshes, and renders the galaxy-space proxy with the same mesh and material |
| `System/VectorMeshFactory` | Geosphere (facets) and wireframe globe (lines) generation |
| `Shaders/VectorUnlit.shader` | One unlit vertex-colour shader (`Cull Off`, alpha blend), used by the facet and wire materials |

Modified:

- `GalaxyDebugDriver` — per-entry frame graph instead of the cached start-point
  `TestSystem`; delegates entry/exit; keeps the well for Galaxy only.
- `StarFieldRenderer` — retained mode in StarSystem with `CaptureBackdrop`, keeps the
  frozen buffer bound, and omits the proxy's `StarId` from the near buffer while it is
  visible.
- `DebugHud` — 14 rows, Entry/System rows, dual speed number.
- `FlycamInput` — a control-lock flag used by the glide.
- `Assets/Scenes/GalaxyTest.unity` — solid black camera clear; one `SolarSystemRoot`
  object holding the body view and the proxy; no per-star objects.

`F2`/`F3` remain debug frame keys; `F2` inside a system is a no-op, and the old
start-point `TestSystem` is kept only for the planet-frame test path, clearly marked as
debug.

---

## 11. Constants

All in one place in the implementation; these are the spec's numbers.

| Constant | Value | Unit |
|---|---|---|
| `StarSystemUnitsPerGalaxyUnit` | 1,000 | ratio |
| `EntryDistanceGalaxy` | 25 | galaxy u |
| `EntryDistanceSystem` | 25,000 | system u |
| `StandoffSystem` | 20,000 | system u |
| `EntryConeDegrees` | 30 | degrees |
| `GlideDuration` | 2.5 | s |
| `GlideAverageSpeed` | 2,000 | system u/s |
| `StarVisualRadius` | 3,500 | system u |
| `StarTargetScreenFraction` | 0.30 | of viewport height |
| `StarLongitudeSegments` | 16 | — |
| `StarLatitudeBands` | 10 | — |
| `PlanetCountMin` / `Max` | 3 / 5 | — |
| `OrbitRadiusFirst` | 100,000 | system u |
| `OrbitRadiusStep` | 100,000 | system u |
| `OrbitRadiusMax` | 450,000 | system u |
| `PlanetRadiusMin` / `Max` | 1,200 / 4,000 | system u |
| `BodyNearRadii` | 8 | body radii |
| `BodyFarVisualScale` | 0.4 | of true radius |
| `MoonCountMin` / `Max` | 0 / 2 | — |
| `MoonOrbitMinRadii` / `MaxRadii` | 4 / 10 | planet radii |
| `MoonRadiusMinFraction` / `MaxFraction` | 0.04 / 0.14 | of planet radius |
| `MoonNearRadii` | 16 | moon radii |
| `MoonFarVisualScale` | 0.2 | of true radius |
| `PlanetMeridians` / `Parallels` | 12 / 6 | — |
| `ExitRadiusXZ` | 500,000 | system u |
| `ExitRadiusY` | 50,000 | system u |
| `MinStarDistance` | 3,850 | system u |
| `SystemSpeedFactor` | 0.1 | feel multiplier |
| `ProxyVisibleGalaxy` | 600 | galaxy u |
| `BackdropRadius` | 4,000 | render u |
| `HudLineCount` | 14 | rows |

---

## 12. Tests

### 12.1 EditMode (new fixtures, no GPU)

1. `Layout_IsDeterministicForStar` — same seed + `StarId` twice → identical planet count,
   radii, angles, body radii, colours.
2. `Layout_DiffersBetweenStars` — two different `StarId`s → at least one differing field.
3. `Layout_RangesAreValid` — over many seeds: 3–5 planets, radii strictly increasing, last
   ≤ 450,000 and first ≥ 100,000, body radii 1,200–4,000.
4. `SystemFrame_ScalesBy1000` — `ChildUnitsPerParentUnit == 1000`; 25 galaxy u → 25,000
   system u; the `Planet` frame is registered.
5. `EntryAndExit_RoundTripWithinTolerance` — galaxy → system → galaxy at 25 and 500
   galaxy units, relative error ≤ 1e-9.
6. `FrameRotation_PreservesStarDirection` — the star is at the origin and the bearing is
   unchanged after conversion.
7. `EntryGate_RequiresEntryStage` — 25.0 u true, 25.1 u false.
8. `EntryGate_RequiresFacing` — 29.9° true, 30.1° false, including behind.
9. `Glide_EndpointsAndDuration` — t=0 → 25,000; t=2.5 → 20,000; monotonic.
10. `Glide_InsideStandoffMovesOutward` — entry at 18,000 ends at 20,000.
11. `SystemSpeed_IsOneTenthOfFrameFeel` — wheel 100 → 10,000 u/s.
12. `StarAngularSize_AtStandoffIsThirtyPercent` — formula in §5.4 with 60° FOV.
13. `ExitVolume_BoundaryAndEntrySafety` — 499,999 / 49,999 inside, 500,001 / 50,001
    outside; and the 25,000-unit entry point is inside for every approach direction,
    including straight along the plane normal.

### 12.2 Play mode (manual, on `GalaxyTest`)

1. Approach a star; the proxy appears at ≤600 u, suppresses the VFX point, and grows.
2. The well brakes the craft; the HUD `Entry` row shows distance, angle and `READY`.
3. Look away inside 25 u: no entry. Turn back: entry fires.
4. Entry glides for ~2.5 s, view locked on the star, no mouse response, then control
   returns.
5. The star fills about a third of the screen; its facets are visible; it is the correct
   spectral colour.
6. 3–5 wireframe planets are visible at 100k–450k units; crossing 100k at wheel 100
   takes ~10 s.
7. Background points stay fixed relative to the view while turning (translation-snapped,
   no parallax) and do not visibly sit on top of a planet.
8. The background is pure black: no skybox gradient anywhere in the system.
9. The HUD shows `IN SYSTEM`, the star id, planet count and distance in system units.
10. Fly out past 500,000 u in the plane, or 50,000 u vertically: instant swap, pixel sky
    returns, the star proxy is already there at the same size. The vertical exit takes
    about 5 s at wheel 100.
11. Flying straight at the star stops at 3,850 u; it cannot be entered.
12. Re-enter the same star: identical layout.
13. Console: 0 errors, 0 warnings; frame time is unchanged from before the feature when
    no system is active.

---

## 13. Risks and open issues

| # | Risk | Mitigation |
|---|---|---|
| 1 | The frozen backdrop is additive and does not depth-test, so points can draw over planets and the star | Check on the play list; if it distracts, enable depth test on the VFX output (the cloud sits at 4,000, behind everything) |
| 2 | The frozen backdrop is sparse and entry-weighted; turning around may look empty | Accept for this pass; widen the capture ring at freeze time if play testing demands it |
| 3 | The proxy cannot hide the VFX point by depth | Suppress that `StarId` in the near buffer while the proxy is visible (§9.3) |
| 4 | Entry firing inside the standoff would push the craft outward | Documented in §7.3; same glide, opposite direction |
| 5 | `FrameGraph` cannot replace a registered frame | Build a fresh graph per entry; keep the galaxy-only graph for the debug path |
| 6 | Sector re-basing changes render positions mid-system | Anchor render space on the visited star, so nothing re-bases inside a system; the galaxy streamer is idle there too |
| 7 | 1:1 `StarSystem` assumptions in the existing debug path (`TestSystem` at the start point) | Keep that system only for `F3`; the entry path always builds a star-anchored graph |
| 8 | The star's fixed radius ignores `StarData.Radius` | Accepted placeholders; revisit when star classes matter |
| 9 | Long in-plane exit (450,000 u to the outer orbit) at base speed is ~45 s | The vertical exit is ~5 s at the same speed; boost remains ×10 |
| 10 | The HUD's speed number and the actual units differ inside a system | Always show both, never the feel number alone |
| 11 | A future skybox or clear-flag change reintroduces a non-black system background | The scene camera is solid black and the system frame asserts it |

---

## 14. Implementation order

1. Core layout + deterministic seed + EditMode tests 1–3.
2. Star-anchored frame builder, including the Planet frame + conversion tests 4–6.
3. Entry gate, glide profile, system speed + tests 7–12.
4. Star proxy and star geosphere in galaxy space (visible approach).
5. Planets, system body positioning and the star-distance clamp.
6. Frame swap, input lock, state machine, HUD rows, solid black clear.
7. Backdrop capture, retained mode and VFX camera snap.
8. Exit volume, debug exit, revisit check + test 13.
9. Play-mode checklist; record measured numbers in `production-status.md`.

No stage is "done" until its tests pass and the console is clean, following the existing
project rule.

---

## 15. Acceptance criteria

- Approaching any star can put the player inside a deterministic system with a visible
  star and 3–5 planets, without a visible teleport and without leaving float precision.
- Entry is automatic at 25 u only when facing within 30°, takes 2.5 s, and returns
  control with the wheel speed preserved.
- The star is ~30% of screen height at the standoff and is the star's spectral colour.
- Planets are wireframe globes in muted colours, static, 10 s apart at base speed.
- The galaxy sky is replaced by a frozen, camera-following point cloud for the visit.
- Flying out past the exit volume (500,000 u in the plane, 50,000 u vertically) returns to
  galaxy space instantly at the same logical position, with the pixel sky restored.
- The background is solid black in both frames; the close-star VFX never renders against
  a skybox.
- Revisiting the same star yields the same system.
- All new EditMode tests pass; the Play-mode checklist is observed, not assumed.
