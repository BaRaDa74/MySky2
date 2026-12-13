# MySky2 — Planet Geography

**Status:** Implemented 2026-12-13. Play-mode look not yet verified.
**Scope:** one deterministic land/sea function in `MySky2.Core`, the coastline mesh built from it,
and the Earth-like planet material in the renderer. No terrain, no erosion, no landing scene.

---

## 1. The request

An Earth-like planet must show its own continents. The geography must be the same on every mesh
and at every resolution, must have no seam, and must be reusable when the player lands on a flat
local patch later. The look stays retro: flat colours, no texture, no realistic terrain.

## 2. Where it lives

| Layer | Folder | Namespace |
|---|---|---|
| The maths | `Assets/Scripts/MySky2.Core/Geography` | `MySky2.Core.Geography` |
| The surface type | `Assets/Scripts/MySky2.Core/Systems` | `MySky2.Core.Systems` |
| Renderer | `Assets/Scripts/MySky2.Game/SolarSystem` | `MySky2.Game.SolarSystem` |

Core has `noEngineReferences: true`. The geography module uses no `UnityEngine` type, no
`System.Random`, no `UnityEngine.Random`, no mesh and no resolution. Its only input is a unit
direction (`Vec3d`), so CPU mesh generation, a future compute shader and the landing view can all
call the same function.

## 3. The parameters

| Parameter | Default | Meaning |
|---|---|---|
| `Seed` | per planet | Identity seed; never typed in the inspector |
| `PrimaryCount` | 4 | Continents, 1–8 |
| `IslandCount` | 8 | Secondary islands, 0–32 |
| `Coverage` | 0.40 | Share of the sphere that is land |
| `Size` | 0.60 | Scales every landmass radius |
| `Elongation` | 0.45 | 0 is round, 0.9 is a long ridge |
| `Rotation` | 0.25 | Turns added to the seeded pattern angle |
| `Irregularity` | 0.50 | Scales all coastline noise |
| `LargeFrequency` / `LargeAmplitude` | 1.4 / 0.90 | Whole-coastline distortion |
| `MediumFrequency` / `MediumAmplitude` | 4.0 / 0.35 | Bays and headlands |
| `DetailFrequency` / `DetailAmplitude` | 11.0 / 0.12 | Fine detail |
| `WarpStrength` | 0.50 | How far the noise bends the sample direction |
| `PlanetMeshLevel` | 4 | Icosphere level on entry |
| `PlanetCloseMeshLevel` | 5 | Icosphere level built on approach |
| `PlanetCloseMeshRadii` | 6 | Planet radii at which the close level is built |

The first group is serialized on `GalaxyDebugDriver` as `PlanetGeographyOptions`. Its field
initializers copy the Core defaults, so an untouched scene uses the values above. The mesh level
constants live in `SolarSystemConstants`.

## 4. Seed derivation

`SolarPlanet.GeographySeed` is `SolarSystemLayout.GeographySeedFor(systemSeed, planetIndex)`:
a mix of the system seed, a fixed geography channel and the planet index. The surface type is
drawn from a **separate** channel and is not an input. Changing the surface rule, its weights or
the palette therefore cannot move an existing coastline. A test asserts the equality with the
formula for 200 galaxy seeds.

## 5. The field

`PlanetGeography.Field(direction)`:

1. **Warp.** Offset the direction by three seeded noise values and put it back on the sphere.
2. **Influence.** For every landmass, take the angular distance to its centre, stretch it into
   that landmass's own ellipse (per-landmass radius, elongation and axis), and score
   `smoothstep(0, 1, 1 - distance / radius)`. The continent score is the maximum over all
   landmasses, so overlaps merge instead of adding up.
3. **Noise.** Add three bands of `GradientNoise3`: large, medium and detail. Each has its own
   frequency and amplitude. The noise fades far out at sea, so the open ocean stays water.
4. **Classify.** Land when `Field > SeaLevel`.

`PlanetGeography.IsLand(direction)` is the only classifier, and `PlanetLocalSurface` calls it. No
caller repeats the rule.

**No UV, no latitude/longitude.** `GradientNoise3` is seeded 3D gradient noise on the direction
itself, so the sphere has no seam at the date line and no stretch at the poles. The pole test
walks 72 steps around the pole at 0.002 rad and checks every step is small.

**Land coverage.** `Create` solves the sea level once: it takes 4,096 equal-area directions (a
seeded Fibonacci lattice, tilted off the poles), sorts the field values, and reads the quantile
that leaves the requested share above it. Two independent equal-area sets agree within 0.02 in
the test.

**Landmass layout.** The primary centres come from a seeded equal-area spiral, turned and tilted
by the seed and jittered along each local tangent, so the pattern is not a clean ring. Each centre
draws its own radius, elongation and axis direction. Secondary islands are drawn in two ways:
about 75% sit 0.75–1.85 parent radii from a chosen continent, and about 25% are small independent
groups that merely avoid the continents.

## 6. Coastline mesh

`Icosphere.Create(level)` gives a unit sphere with no pole and no UV. `PlanetSurfaceMeshBuilder`
evaluates `Field` at every vertex of that level and marches each triangle:

- all land → land triangle; all sea → sea triangle;
- mixed → split at the two crossing edges, with each crossing point placed by interpolating the
  field value. A crossing point is keyed by the undirected edge and always computed from the
  lower vertex index to the higher, so both triangles that share the edge get the same point.

Land and sea therefore share every coastline vertex. The boundary ring follows the original
winding, so every output triangle still faces outward. Degenerate triangles are dropped.
`PlanetSurfaceMesh` returns unit vertices, land indices, sea indices and coastline segment pairs;
`PlanetMeshFactory` copies them into a Unity mesh with land as submesh 0 and sea as submesh 1.

Every level re-samples the field at its own vertices. No level interpolates another level's
results, so a finer mesh shows a better coastline rather than a smoothed copy.

## 7. Landing projection

`PlanetProjection` is the azimuthal equidistant projection: distance in the local plane equals
angular distance, and direction equals compass direction. North and east come from a tangent basis
that stays valid at the poles. `ToLocal` and `FromLocal` round-trip to 1e-12 in the tests.

`PlanetLocalSurface(geography, landingDirection, radiusRadians)` projects each local point back
onto the sphere and calls the same `Field` and `IsLand`. There is no separate local generator, so
the flat view cannot disagree with the globe. It holds no Unity object; a landing scene can read
it later at any resolution.

## 8. Tests

`Assets/Tests/EditMode/Geography/PlanetGeographyTests.cs` (11): determinism, seed variation,
primary count and unit directions, shape variation, island clustering and independent groups,
coverage on two equal-area sets, field continuity, no pole seam, resolution independence,
projection round trip, local grid equals the sphere.

`Assets/Tests/EditMode/Geography/PlanetSurfaceMeshTests.cs` (7): icosphere levels, outward winding,
no degenerate triangles, sphere area, shared coastline vertices, coastline convergence with
resolution, reproducibility.

`Assets/Tests/EditMode/Systems/SolarSystemEntryTests.cs` adds tests 23 and 24: every system has an
Earth-like planet, the geography seed equals the identity formula, and seeds differ by star and by
planet.

## 9. Out of scope

Mountains, erosion, elevation, terrain materials, biomes, clouds, landing terrain and scene
changes. The sea is one flat colour; the land is one flat colour; both keep the star-lighting
step from `MySky2/BodySolid`.
