# Landing on a body — spec (revision 4)

Two camera layers, joined only by coordinates. The planet keeps the coarse mesh it has now. The
scene's `Tile Camera` draws a 3x3 window of flat feature tiles over it, with no depth test between
the layers. The tile camera moves over the tiles; the tiles never move.

## 1. The spaces are a chain

`Galaxy <-> StarSystem <-> Planet`. The `Surface` state stays as it is for the later `L` move.

- **Enter Planet** inside `PlanetSpaceEnterRadii` (1.05) body radii. The same distance leaves it,
  so the top of the height band is the atmosphere edge. The band is narrow (1.02–1.05 radii), so
  the main camera stays close to the body through the whole band.
- **Height band.** In planet space the tile camera height runs from 100 (1.02 radii) to 2000 (1.05
  radii). The bottom holds the height; the top returns the craft to system flight at once, a hair
  outside the door so it cannot re-enter in the same frame. The tile camera flies far above the
  tile plane, so the view is wide and flat.
- Doors measure the craft's distance from the body's centre. The leave test reads the main
  camera's own distance.
- No key and no HUD move a space. The Galaxy exit check does not run in planet space, so the player
  cannot leave the system from there. `F1`, `F2`, `F3` do nothing in planet space.
- A small body gets a surface exit floor: the exit distance is never less than the body radius plus
  1.5 eye heights, so a moon smaller than the eye height can still be left.

## 2. The surface space

- `FrameKind.Surface = 3`, a child of `StarSystem`. Origin on the ground at the landing point.
  World +Y is up, so the plane lies flat; +X is east and +Z is south, from the yaw of the landing
  point. The normal places the plane and sets the distance to the body, but it does not tilt it.
- `SurfaceUnitsPerSystemUnit` is 1, so a 3,000-unit planet is 3,000 surface units across.
- The render origin becomes the landed body's centre, and `ToRenderSpace` multiplies the offset by
  `SurfaceUnitsPerGalaxyUnit` (1,000). The camera keeps its exact place; only the units change.
- The body does not spin yet, so the frame is fixed for the visit.

## 3. The planet is never rebuilt

- System space keeps the level 5 close mesh at 6 radii. There is no level 6 sphere and no second
  geography build.
- The body's mesh stays drawn, and its flat colour is the ground under the eye.
- Only the render origin and scale move; `SystemBodyView` re-derives every position and radius from
  the layout on each `PlaceBodies`, so no mesh is rebuilt for a landing or a take-off.

## 4. The surface camera

- The camera is the scene's `Tile Camera`, owned by `TileCameraController`. It is the player in
  the flat tile space and never leaves the area over `tile4` of the fixed `Tile space` rig.
- Camera Y = world up. Its rotation comes from the shared `FlycamInput`: yaw about world +Y
  (mouse X) and pitch about its right axis (mouse Y), with no roll. Pitch is clamped to
  ±`MaxPitchDegrees` (89°). Both spaces share one look input, so the craft always moves where the
  camera points.
- The scene camera keeps its own clear flags; the `Surface` layer is added to its mask. Its depth
  is set above the main camera. Its far clip covers the tallest tile-space height plus the 3x3 tile
  window (4000 in the scene).
- The main camera's mask loses the `Surface` layer while the layer exists, and gets it back on
  dispose, so the tiles are drawn once.
- Because the layers share no depth, the planet cannot cut the tiles and the tiles cannot cut the
  planet. They agree only by coordinates.

## 5. The tile layer

- The rig is the scene object `Tile space`, which never moves. Its origin is the centre of
  `tile4`, the centre tile of a 3x3 grid. Its nine children, `tile0` to `tile8`, sit at local
  centres of ±`SurfacePatchSize` (500) units around `tile4`; the code puts them there and creates
  missing ones. Each tile has one child `Features` object on the `Surface` layer that holds the
  tile's feature mesh.
- The tile camera stays over `tile4`: its logical plane place (east, height, south from the
  landing point) wraps into the tile square, [-250, +250). When it crosses a tile4 edge, its
  local position snaps to the opposite edge, one tile width away. The tiles themselves never move.
- Patches are centred: patch `Q` is centred on `Q × SurfacePatchSize` and covers ±250 units. The
  logical place picks the centre patch; a tile at grid offset `(dx, dz)` shows planet patch
  `Q + (dx, dz)`. When `Q` changes, the nine feature meshes rebuild. The content of a cell never
  changes: shape position in the tile mesh is its plane position minus the patch centre.
- The cell grid is absolute on the plane: `SurfaceCellSize` is 50, so a patch is 10x10 cells.
- One shape per land cell. `PlanetLocalSurface.IsLandAt` decides; sea cells stay empty. A body with
  no geography (a barren planet, every moon) is all land.
- A cell's identity is a hash of the quantised sphere direction its centre stands for, mixed with
  the cell index. So the id names a place on the body, and a shape keeps its place on the body
  while the content shifts from tile to tile.
- Shape: a four-sided cone, 5–40 units tall, 10–30 units wide, turned by its own angle, with both
  windings emitted so culling cannot hide it.
- Light: the same hard two-colour split as `BodySolid`, from the `_StarPosition` global.
- No ground geometry, no shadow.

## 6. The craft and the planet-bound camera

- **Tile camera is the player.** In planet space the player flies the scene's `Tile Camera` in the
  flat tiled space with the same controls as everywhere: WASD, mouse yaw and pitch, wheel. Space and
  Ctrl are not used. Height changes only when the player pitches and flies forward or back.
- **Tile camera rig.** The scene `Tile Camera` carries `TileCameraController`. It owns the player
  pose in tile space (logical plane offset, height, world-up facing), reads the shared `FlycamInput`
  on the main camera (no second input poll), clamps the height band, and places its own transform
  inside the fixed `Tile space` rig. The logical offset wraps into the tile4 square for the
  transform, and stays unwrapped for the orbit camera, the tile content and the doors. Its
  inspector mirrors the Core height band, enter radius, tile size, pitch limit and speed factor;
  the Core constants stay authoritative.
- **Height.** The tile camera height above the tile plane runs from `PlanetSpaceHeightMin` (100) to
  `PlanetSpaceHeightMax` (2000). Height 100 maps to 1.02 body radii and height 2000 maps to 1.05
  body radii, linear between. The main camera distance from the body centre is the system radius
  times that multiple.
- **Orbit.** A tile is one `SurfacePatchSize` patch = `SurfaceTileSizeKm` (5 km), so 1 surface unit
  is 10 m (`SurfaceUnitsPerKm` 100). A tile camera offset of D units from the landing point turns
  the main camera by `(D / 100) / radiusKm` radians along the great circle in the offset direction.
  Every planet is `PlanetRadiusKm` (6,000) km; a moon is smaller by its radius fraction. One tile
  on a 6,000 km planet is 0.000833 rad.
- **Up.** The main camera up is the surface normal at its orbit point at every height. The tangent
  frame is parallel-transported from the landing point, so the tile camera yaw and pitch apply
  unchanged and the heading over the ground stays the same as the camera orbits.
- **Render space.** Planet space uses the surface render space: the origin is the body's centre
  and 1 surface unit is 1 render unit. The tile layer draws on the fixed `Tile space` rig, under
  the tile camera only. The tile camera's up is always Unity world up and its forward is its own
  local forward, so it never rolls. The main camera orbits the body from the logical offset and
  takes its heading from that same orientation; it never looks at the tile rig position. The
  ground is 24–80 units from the camera at the bottom of the band, so the scene near clip is
  enough.
- **Leave.** At height 2000 the main camera is at 1.05 radii. The craft returns to system flight
  when the player climbs past 2000 (entry starts at 2000 and does not leave), a hair outside the
  door, keeping place and facing. System flight keeps world up.
- **`L`.** On the surface it locks or releases the height. In planet space it will move the player
  to the tile surface (later).
- **Speed.** `SurfaceSpeedPerWheelUnit` is 1, so wheel 100 is 100 units/s: one patch every 5 s.
- No pull. The body pull and the up blend are removed; nothing moves the craft but the player.
- No HUD change.

## 7. Constants

All in `SolarSystemConstants`. Nothing is typed in the renderer.

`SurfaceEnterRadii` 1.02, `SurfaceExitRadii` 1.05, `PlanetSpaceEnterRadii` 1.05,
`SurfaceUnitsPerSystemUnit` 1, `SurfaceUnitsPerGalaxyUnit` 1000, `SurfacePatchSize` 500,
`SurfaceTileSizeKm` 5, `SurfaceUnitsPerKm` 100, `PlanetRadiusKm` 6000,
`PlanetSpaceHeightMin` 100, `PlanetSpaceHeightMax` 2000,
`SurfaceWindowPatches` 3, `SurfaceCellSize` 50, `SurfaceFeatureMinHeight` 5,
`SurfaceFeatureMaxHeight` 40, `SurfaceFeatureMinWidth` 10, `SurfaceFeatureMaxWidth` 30,
`SurfaceEyeHeight` 100, `SurfaceCameraFarClip` 2000, `SurfaceSpeedPerWheelUnit` 1,
`BodyMinStandoffRadii` 1.02, `BodyMinStandoffSystemUnits` 400.

## 8. Code

| File | Role |
| --- | --- |
| `Core/Systems/BodyGravity.cs` | surface normal, plane clamp |
| `Core/Systems/PlanetOrbit.cs` | height band, orbit angle, orbit place and tangent frame |
| `Core/Systems/PlanetOrbitPlace.cs` | the orbit position and tangent frame |
| `Core/Systems/SurfaceFeatureGrid.cs` | cell id from a sphere direction, one feature per land cell |
| `Core/Systems/SolarSystemFrame.cs` | `BuildWithSurface`, `SurfaceRotation` |
| `Core/Systems/SolarSystemLayout.cs` | `TryGetNearestBody`, `ClampToBodyStandoff`, the planet-space door, the surface exit |
| `Game/SolarSystem/TileCameraController.cs` | tile camera as player: logical pose, tile4 wrap, inspector mirrors |
| `Game/SolarSystem/SurfaceLayer.cs` | fixed tile grid under `Tile space`, tile feature meshes |
| `Game/SolarSystem/SurfaceFeature.shader` | flat two-colour split by `_StarPosition` |
| `Game/Rig/SystemEntryController.cs` | `Planet` and `Surface` states, doors, orbit camera placement |
| `Game/Rig/GalaxyDebugDriver.cs` | render origin and scale, `L` key, surface speed, debug keys off |
| `Game/Rig/FlycamInput.cs` | the up axis: world up, or a body's normal (kept for later) |

## 9. Known limits

- The tiles are a fake overlay on the planet's flat colour. The horizon is where the window ends.
- The plane is flat and the planet is curved, so the two cannot meet at long range. Nothing tests
  depth across them, so this can only look wrong, not cut.
- The planet's coarse faces under the eye read as big flat blocks, and the surface coast does not
  exactly match the globe's. Left for a later pass.
- A shape top can poke through a coarse planet face, because there is no depth test between layers.
- The orbit uses the flat landing frame (local grid). It does not curve the tile plane with the
  planet.
- The tile camera stays over tile4 and snaps to the opposite edge at a tile crossing. The tile
  content changes by a whole patch at each crossing; there is no blend. The orbit camera moves
  smoothly from the logical offset, so the two views agree only by coordinates.
