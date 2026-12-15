using MySky2.Core.Approach;
using MySky2.Core.Coordinates;
using MySky2.Core.Frames;
using MySky2.Core.Galaxy;
using MySky2.Core.Geography;
using MySky2.Core.Systems;
using MySky2.Game.SolarSystem;
using UnityEngine;

namespace MySky2.Game.Rig
{
    /// <summary>
    /// Where the visit is in its life cycle (spec §7). The gate's "armed" moment is not a state here:
    /// entry fires in the same frame the gate is satisfied, so an Armed state would never be observed.
    /// </summary>
    public enum SystemEntryState
    {
        /// <summary>Interstellar flight. The well applies and the star proxy may be visible.</summary>
        Galaxy = 0,

        /// <summary>
        /// Scripted entry: position interpolated and view locked on the star. The controls are not
        /// locked for now (see <see cref="Begin"/>).
        /// </summary>
        Gliding = 1,

        /// <summary>Control returned; the exit volume is checked every frame.</summary>
        InSystem = 2,

        /// <summary>
        /// The flat surface space around one body (spec: landing-spec.md §1). Entered and left by
        /// place alone, never by a key or a debug command.
        /// </summary>
        Surface = 3,

        /// <summary>
        /// The planet space above one body (spec: landing-spec.md §6). The player flies the tile
        /// camera in the flat tiled space; the main camera orbits the body, bound by the surface
        /// normal. Entered and left by place at 1.25 body radii.
        /// </summary>
        Planet = 4,
    }

    /// <summary>
    /// Owns one visit to a star's solar system (spec §7): the automatic entry, the 2.5 s glide, the
    /// star-anchored frame swap, the star-distance clamp and the exit back to galaxy space.
    ///
    /// <para>
    /// It is a plain class, not a <see cref="MonoBehaviour"/>: it has no inspector state, it is ticked
    /// by <see cref="GalaxyDebugDriver"/> so its ordering against movement and the camera is explicit,
    /// and it owns nothing that survives a visit except the body view.
    /// </para>
    ///
    /// <para>
    /// The driver keeps the galaxy-only graph for the debug frame keys; a visit swaps in a fresh
    /// star-anchored graph and swaps it back out on exit, because a <see cref="FrameGraph"/> cannot
    /// replace a registered frame (§13 risk 5).
    /// </para>
    /// </summary>
    public sealed class SystemEntryController
    {
        /// <summary>Seconds for the craft to turn onto the star; the glide is 2.5 s.</summary>
        private const float LookLockSeconds = 0.35f;

        /// <summary>
        /// System units the debug exit relocates to before leaving. 26,000 is 26 galaxy units, just
        /// outside the 25-unit entry radius, so pressing F1 does not immediately re-enter.
        /// </summary>
        private const double DebugExitDistance = 26000.0;

        private readonly GalaxyDebugDriver driver;
        private readonly FrameGraph galaxyFrames;

        private FrameGraph systemFrames;
        private SolarSystemLayout layout;
        private SystemBodyView view;
        private SpectralClass viewSpectral;
        private bool viewSpectralSet;

        private GlideProfile glide;
        private Vec3d glideRadial;
        private Quatd glideOrientation;
        private Quaternion facing;
        private double glideElapsed;

        private Vec3d starAbsolute;
        private StarId starId;
        private bool hasStar;

        private StarApproach proxyApproach;
        private bool proxyVisible;
        private Vector3 proxyPosition;

        // Landing state (spec: landing-spec.md §6). The body is remembered in system units, so the
        // surface door, the plane clamp and the take-off test all measure the same thing.
        private SurfaceLayer surfaceLayer;
        private PlanetLocalSurface surfaceLocal;
        private ulong surfaceGeometrySeed;
        private Vec3d surfaceBodyCentre;
        private double surfaceBodyRadius;
        private Vec3d surfaceRenderAnchor;
        private bool verticalLock;
        private bool descendRequested;

        // Planet space (spec: landing-spec.md §6). The body, its physical radius and the landing
        // frame the tile camera moves over.
        private Vec3d planetCentre;
        private Vec3d planetNormal;
        private Vec3d planetEast;
        private Vec3d planetNorth;
        private double planetBodyRadius;
        private double planetRadiusKm;

        public SystemEntryController(GalaxyDebugDriver driver)
        {
            this.driver = driver;
            galaxyFrames = driver.Frames;
        }

        public SystemEntryState State { get; private set; }

        /// <summary>The visited system's layout; null until the first entry.</summary>
        public SolarSystemLayout Layout { get { return layout; } }

        /// <summary>The visited system's frame graph; null until the first entry.</summary>
        public FrameGraph SystemFrames { get { return systemFrames; } }

        /// <summary>The visited star; only meaningful once <see cref="Layout"/> is not null.</summary>
        public StarId Star { get { return starId; } }

        /// <summary>True while the glide owns the craft's position, i.e. input must not move it.</summary>
        public bool OwnsMotion { get { return State == SystemEntryState.Gliding; } }

        /// <summary>True inside a system. The debug exit and the retained starfield key off this.</summary>
        public bool InSystem { get { return State == SystemEntryState.InSystem; } }

        /// <summary>True while the player is in a body's flat surface space.</summary>
        public bool InSurface { get { return State == SystemEntryState.Surface; } }

        /// <summary>True while the player is in a body's planet space, between system flight and the surface.</summary>
        public bool InPlanet { get { return State == SystemEntryState.Planet; } }

        /// <summary>
        /// Absolute galaxy position of the landed body's centre, which is the surface space's render
        /// origin. Only meaningful while <see cref="InSurface"/> is true.
        /// </summary>
        public Vec3d SurfaceRenderAnchor { get { return surfaceRenderAnchor; } }

        /// <summary>
        /// Speed fraction of the nearest planet or moon (spec §8.1), in <c>[0, 1]</c>; 1 outside
        /// <see cref="InSystem"/>, where no body is drawn or no speed is applied. It multiplies the
        /// system's speed scale, so it can only make the craft slower.
        /// </summary>
        public double BodySpeedFraction
        {
            get
            {
                if (State != SystemEntryState.InSystem || view == null)
                {
                    return 1.0;
                }

                return view.SpeedFraction;
            }
        }

        /// <summary>
        /// True from the frame entry fires until the visit ends: both the glide and the free flight in
        /// the system. The driver anchors render space on the star and idles the galaxy streamer for
        /// exactly this span.
        /// </summary>
        public bool InSystemSpace { get { return State != SystemEntryState.Galaxy; } }

        /// <summary>
        /// Absolute galaxy position render space is anchored to while <see cref="InSystemSpace"/> is
        /// true: the visited star. It only has a meaning after the first entry.
        /// </summary>
        public Vec3d RenderAnchor { get { return starAbsolute; } }

        /// <summary>0 at the start of the glide, 1 when it completes.</summary>
        public double GlideProgress
        {
            get { return State == SystemEntryState.Gliding ? glide.ProgressAt(glideElapsed) : 1.0; }
        }

        /// <summary>
        /// Fires entry. Called by the driver in the frame the gate is satisfied, so the frame swap and
        /// the backdrop capture happen at the same moment the decision did.
        /// </summary>
        public void Begin(in StarApproach approach)
        {
            if (State != SystemEntryState.Galaxy || !approach.HasStar)
            {
                return;
            }

            StarData star;
            if (!driver.TryGetStar(approach.Star, out star))
            {
                // The streamed neighbourhood no longer holds the star. Do not enter: a system built
                // from an invented position would not match the one the player arrives at.
                return;
            }

            systemFrames = SolarSystemFrame.Create(driver.GalaxySeed, star, out layout);
            starAbsolute = star.Position.ToAbsoluteUnits();
            starId = star.Id;
            hasStar = true;
            verticalLock = false;
            descendRequested = false;

            Vec3d galaxyPosition = driver.Position.ToAbsoluteUnits();
            Vec3d systemPosition = systemFrames.Convert(
                FrameKind.Galaxy,
                FrameKind.StarSystem,
                galaxyPosition);

            glide = GlideProfile.FromDistance(systemPosition.Length);
            glideRadial = systemPosition.Normalized;
            if (glideRadial.SqrLength == 0.0)
            {
                glideRadial = new Vec3d(0.0, 0.0, 1.0);
            }

            glideOrientation = systemFrames.ConvertOrientation(
                FrameKind.Galaxy,
                FrameKind.StarSystem,
                driver.CameraOrientationInGalaxy());
            glideElapsed = 0.0;

            // The camera's render position in the space the near list was built in, captured before the
            // frame swap moves the render origin onto the star. The frozen sky must be the one the
            // player last saw, so the offset has to be taken against the old origin.
            Vector3 entryCameraPosition = driver.CameraTransform != null
                ? driver.CameraTransform.position
                : Vector3.zero;

            // The glide deliberately leaves the controls unlocked: the star is already placed before
            // the entry, so the player can see what is happening, and OwnsMotion still keeps input
            // from moving the craft. Locking them can come back with the rest of the entry work.
            driver.SetFrames(systemFrames);
            driver.SetPlayerState(new PlayerState(
                FrameKind.StarSystem,
                glideRadial * glide.EntryDistance,
                glideOrientation));
            driver.SetCameraUpAxis(Vector3.up);

            // The state has to change before the planets are placed: render space is anchored on the
            // star only while InSystemSpace is true, and CreateBodies bakes the camera-relative
            // positions in once. Placing them a frame early put every planet off by the whole
            // (star - sector centre) offset, up to 500 units on each axis including Y — visible as a
            // system whose planets sit in a different plane from its star and never come any closer,
            // because reaching them left the exit volume first.
            State = SystemEntryState.Gliding;

            EnsureView(layout.Spectral).CreateBodies(
                layout,
                position => PlanetRenderPosition(position),
                driver.PlanetGeography);

            if (driver.CameraTransform != null)
            {
                facing = driver.CameraTransform.rotation;
            }

            // Freeze the close-star buffer before anything moves: the entry frame's `near` list is the
            // galaxy sky as the player last saw it (spec §9.4).
            if (driver.StarField != null)
            {
                driver.StarField.CaptureBackdrop(entryCameraPosition);
            }
        }

        /// <summary>
        /// Advances the glide. Called before input is applied, so the glide's position is never
        /// overwritten by a speed the player happens to be holding.
        /// </summary>
        public void Move(double deltaTime)
        {
            if (State != SystemEntryState.Gliding)
            {
                return;
            }

            glideElapsed += deltaTime;
            Vec3d local = glide.PositionAt(glideRadial, glideElapsed);

            driver.SetPlayerState(new PlayerState(FrameKind.StarSystem, local, glideOrientation));

            if (glide.IsComplete(glideElapsed))
            {
                glideElapsed = glide.Duration;
                State = SystemEntryState.InSystem;

                // Hand the eased facing back to the flycam: LockLook wrote the camera's rotation
                // directly, so without this the camera would snap back to the flycam's own rotation
                // the moment the glide stops turning it.
                driver.SetCameraFacing(facing);
            }
        }

        /// <summary>
        /// Runs after the driver has positioned the camera: the glide's look-lock, the star-distance
        /// clamp, the exit check and body placement all need this frame's camera.
        /// </summary>
        public void AfterCamera(double deltaTime)
        {
            switch (State)
            {
                case SystemEntryState.Gliding:
                    LockLook(deltaTime);
                    PlaceStar();
                    PlaceBodies();
                    break;

                case SystemEntryState.InSystem:
                    ClampAndCheckExit();
                    PlaceStar();
                    PlaceBodies();
                    break;

                case SystemEntryState.Planet:
                    UpdatePlanet();
                    PlaceStar();
                    PlaceBodies();
                    break;

                case SystemEntryState.Surface:
                    UpdateSurface();
                    PlaceStar();
                    PlaceBodies();
                    break;

                default:
                    PlaceProxy();
                    break;
            }
        }

        /// <summary>
        /// The debug exit (F1 inside a system): relocate radially to 26,000 system units so the craft
        /// lands outside the 25-unit entry radius, then leave through the real exit path (spec §7.4).
        /// </summary>
        public void DebugExit()
        {
            if (State != SystemEntryState.InSystem)
            {
                return;
            }

            Vec3d systemLocal = driver.Frames.Convert(
                driver.ActiveFrame,
                FrameKind.StarSystem,
                driver.ActiveFrameLocalPosition);

            Vec3d radial = systemLocal.Normalized;
            if (radial.SqrLength == 0.0)
            {
                radial = new Vec3d(0.0, 0.0, 1.0);
            }

            Vec3d pushed = driver.Frames.Convert(
                FrameKind.StarSystem,
                driver.ActiveFrame,
                radial * DebugExitDistance);

            driver.SetPlayerState(new PlayerState(
                driver.ActiveFrame,
                pushed,
                driver.CameraOrientationInActiveFrame()));

            Exit();
        }

        /// <summary>
        /// Leaves the system (spec §7.5). Position and facing are preserved through the conversion, so
        /// the only visible change is the pixel sky returning and the bodies disappearing.
        /// </summary>
        public void Exit()
        {
            if (State == SystemEntryState.Galaxy)
            {
                return;
            }

            Vec3d galaxyPosition = driver.Frames.Convert(
                driver.ActiveFrame,
                FrameKind.Galaxy,
                driver.ActiveFrameLocalPosition);
            Quatd orientation = driver.CameraOrientationInGalaxy();

            driver.SetFrames(galaxyFrames);
            driver.SetPlayerState(new PlayerState(FrameKind.Galaxy, galaxyPosition, orientation));
            State = SystemEntryState.Galaxy;

            driver.SetControlLocked(false);
            verticalLock = false;
            descendRequested = false;
            DisposeSurfaceLayer();

            if (driver.StarField != null)
            {
                driver.StarField.ReleaseBackdrop();
            }

            if (view != null)
            {
                view.SetStarVisible(false);
                view.SetProxyVisible(false);
                view.SetBodiesVisible(false);
            }

            proxyVisible = false;
            driver.SetCameraUpAxis(Vector3.up);
        }

        /// <summary>
        /// Holds the craft outside the star and outside every body, enters planet space at the door
        /// and checks the system exit. System flight keeps world up; the body bound orientation
        /// belongs to planet space only.
        /// </summary>
        private void ClampAndCheckExit()
        {
            FrameGraph frames = driver.Frames;
            FrameKind active = driver.ActiveFrame;

            Vec3d systemLocal = frames.Convert(active, FrameKind.StarSystem, driver.ActiveFrameLocalPosition);
            Vec3d clamped = SolarSystemLayout.ClampToMinStarDistance(systemLocal);

            Vec3d centre = Vec3d.Zero;
            Vec3d normal = Vec3d.Zero;
            double bodyRadius = 0.0;
            double radiusKm = 0.0;
            double distanceToBody = 0.0;

            if (layout != null && layout.TryGetNearestBody(clamped, out centre, out bodyRadius, out radiusKm))
            {
                clamped = SolarSystemLayout.ClampToBodyStandoff(clamped, centre, bodyRadius);
                normal = BodyGravity.SurfaceNormal(centre, clamped);
                distanceToBody = Vec3d.Distance(clamped, centre);
            }

            if (!(clamped == systemLocal))
            {
                driver.SetPlayerState(new PlayerState(
                    active,
                    frames.Convert(FrameKind.StarSystem, active, clamped),
                    driver.CameraOrientationInActiveFrame()));
                driver.ApplyCameraTransform();
            }

            if (bodyRadius > 0.0 && normal.SqrLength > 0.0 &&
                SolarSystemLayout.IsAtPlanetSpaceDoor(distanceToBody, bodyRadius))
            {
                EnterPlanet(clamped, centre, bodyRadius, radiusKm, normal, distanceToBody);
                return;
            }

            if (SolarSystemLayout.IsOutsideExitVolume(clamped))
            {
                Exit();
            }
        }

        /// <summary>
        /// The land key (spec: landing-spec.md §6). On the surface it locks or releases the craft's
        /// height. In planet space it is reserved for the move to the tile surface (later).
        /// </summary>
        public void HandleLandKey()
        {
            if (State == SystemEntryState.Surface)
            {
                verticalLock = !verticalLock;
            }
        }

        /// <summary>
        /// Changes to planet space at 1.25 body radii (spec: landing-spec.md §6). The player moves
        /// into the flat tiled space of the body; the tile camera becomes the player object, and the
        /// main camera is placed from it each frame.
        /// </summary>
        private void EnterPlanet(
            in Vec3d systemPosition,
            in Vec3d bodyCentre,
            double bodyRadius,
            double radiusKm,
            in Vec3d normal,
            double distanceFromCentre)
        {
            if (layout == null)
            {
                return;
            }

            planetCentre = bodyCentre;
            planetNormal = normal;
            planetBodyRadius = bodyRadius;
            planetRadiusKm = radiusKm;
            PlanetProjection.Basis(normal, out planetEast, out planetNorth);

            Vec3d landingPoint = bodyCentre + normal * bodyRadius;
            Quatd surfaceRotation = SolarSystemFrame.SurfaceRotation(normal);
            FrameGraph graph = SolarSystemFrame.BuildWithSurface(layout, starAbsolute, landingPoint, surfaceRotation);

            Quatd orientation = driver.Frames.ConvertOrientation(
                driver.ActiveFrame,
                FrameKind.StarSystem,
                driver.CameraOrientationInActiveFrame());
            Vec3d surfacePosition = graph.Convert(FrameKind.StarSystem, FrameKind.Surface, systemPosition);

            double height = PlanetOrbit.ClampHeight(PlanetOrbit.Height(distanceFromCentre / bodyRadius));
            var local = new Vec3d(surfacePosition.X, height, surfacePosition.Z);

            surfaceBodyCentre = bodyCentre;
            surfaceBodyRadius = bodyRadius;
            surfaceRenderAnchor = driver.Frames.Convert(FrameKind.StarSystem, FrameKind.Galaxy, bodyCentre);
            surfaceGeometrySeed = SeedForBody(bodyCentre);
            surfaceLocal = LocalSurfaceFor(bodyCentre, normal, bodyRadius);

            driver.SetFrames(graph);
            driver.SetPlayerState(new PlayerState(
                FrameKind.Surface,
                local,
                graph.ConvertOrientation(FrameKind.StarSystem, FrameKind.Surface, orientation)));

            State = SystemEntryState.Planet;
            verticalLock = false;
            descendRequested = false;

            if (view != null)
            {
                view.SetUnitsPerSystemUnit(SolarSystemConstants.SurfaceUnitsPerSystemUnit);
            }

            // The flat tiled space is world-up; the main camera takes the body's normal as up.
            driver.SetCameraUpAxis(Vector3.up);

            EnsureSurfaceLayer().Show(
                driver.ToRenderSpace(driver.Frames.Convert(FrameKind.StarSystem, FrameKind.Galaxy, landingPoint)),
                SurfaceRotationInWorld(graph),
                surfaceLocal,
                bodyRadius,
                surfaceGeometrySeed);

            UpdatePlanet();
        }

        /// <summary>
        /// The planet space's per-frame work: clamp the tile camera height, place the tile camera as
        /// the player, place the main camera from it, and leave at the top of the band.
        /// </summary>
        private void UpdatePlanet()
        {
            Transform camera = driver.CameraTransform;
            if (camera == null || layout == null)
            {
                return;
            }

            Vec3d local = driver.ActiveFrameLocalPosition;
            double requestedHeight = local.Y;
            double height = PlanetOrbit.ClampHeight(requestedHeight);
            if (!(height == local.Y))
            {
                local = new Vec3d(local.X, height, local.Z);
                driver.SetPlayerState(new PlayerState(
                    FrameKind.Surface,
                    local,
                    driver.CameraOrientationInActiveFrame()));
                driver.ApplyCameraTransform();
            }

            Vector3 tilePosition;
            Quaternion tileRotation;
            if (TryGetTileCameraPose(local, out tilePosition, out tileRotation) && surfaceLayer != null)
            {
                surfaceLayer.Update(
                    tilePosition,
                    tileRotation,
                    new Vector3(
                        (float)local.X,
                        (float)local.Y,
                        (float)local.Z));
            }

            PlacePlanetCamera();

            // Entry puts the tile camera at the top height (500). Only a climb past 500 leaves, so
            // entry does not end the state in the same frame.
            if (requestedHeight > SolarSystemConstants.PlanetSpaceHeightMax)
            {
                LeavePlanet();
            }
        }

        /// <summary>
        /// The tile camera pose from the player place in the flat tiled space: the landing point plus
        /// the surface frame times the local position (plane offset and height). The rotation is the
        /// player orientation, which has Unity world up and its own local forward, so it never rolls.
        /// </summary>
        private bool TryGetTileCameraPose(in Vec3d local, out Vector3 position, out Quaternion rotation)
        {
            if (driver.CameraTransform == null || layout == null)
            {
                position = Vector3.zero;
                rotation = Quaternion.identity;
                return false;
            }

            Vec3d landingAbsolute = driver.Frames.Convert(
                FrameKind.StarSystem,
                FrameKind.Galaxy,
                planetCentre + planetNormal * planetBodyRadius);
            Vector3 landingRender = driver.ToRenderSpace(landingAbsolute);

            Quatd surfaceGalaxy = driver.Frames.RotationToGalaxy(FrameKind.Surface);
            Quaternion surfaceWorld = new Quaternion(
                (float)surfaceGalaxy.X,
                (float)surfaceGalaxy.Y,
                (float)surfaceGalaxy.Z,
                (float)surfaceGalaxy.W);

            position = landingRender + surfaceWorld * new Vector3(
                (float)local.X,
                (float)local.Y,
                (float)local.Z);

            Quatd lookGalaxy = driver.CameraOrientationInGalaxy();
            rotation = new Quaternion(
                (float)lookGalaxy.X,
                (float)lookGalaxy.Y,
                (float)lookGalaxy.Z,
                (float)lookGalaxy.W);
            return true;
        }

        /// <summary>
        /// Places the main camera from the tile camera place and height (spec: landing-spec.md §6).
        /// The position orbits the body along the great circle of the plane offset; the rotation is
        /// the tile camera yaw and pitch in the tangent frame at the orbit point, so the up is the
        /// surface normal there at every height.
        /// </summary>
        private void PlacePlanetCamera()
        {
            Transform camera = driver.CameraTransform;
            if (camera == null)
            {
                return;
            }

            Vec3d local = driver.ActiveFrameLocalPosition;
            PlanetOrbitPlace place = PlanetOrbit.Place(
                planetNormal,
                planetEast,
                planetNorth,
                local.X,
                -local.Z,
                local.Y,
                planetBodyRadius,
                planetRadiusKm);

            Quatd systemToGalaxy = driver.Frames.RotationToGalaxy(FrameKind.StarSystem);
            Vec3d centreAbsolute = driver.Frames.Convert(FrameKind.StarSystem, FrameKind.Galaxy, planetCentre);
            Vector3 centreRender = driver.ToRenderSpace(centreAbsolute);

            Vec3d offsetGalaxy = systemToGalaxy.Rotate(place.Position);
            double renderScale = driver.RenderUnitsPerSystemUnit;
            Vector3 position = centreRender + new Vector3(
                (float)(offsetGalaxy.X * renderScale),
                (float)(offsetGalaxy.Y * renderScale),
                (float)(offsetGalaxy.Z * renderScale));

            Vector3 normal = ToWorldDirection(systemToGalaxy.Rotate(place.Normal));
            Vector3 east = ToWorldDirection(systemToGalaxy.Rotate(place.East));
            Vector3 north = ToWorldDirection(systemToGalaxy.Rotate(place.North));

            // Local +X is east, +Y is the normal and +Z is south, the same axes as the surface frame.
            Quaternion orbitFrame = Quaternion.LookRotation(-north, normal);

            Quatd surfaceGalaxy = driver.Frames.RotationToGalaxy(FrameKind.Surface);
            Quaternion surfaceWorld = new Quaternion(
                (float)surfaceGalaxy.X,
                (float)surfaceGalaxy.Y,
                (float)surfaceGalaxy.Z,
                (float)surfaceGalaxy.W);

            Quatd lookGalaxy = driver.CameraOrientationInGalaxy();
            Quaternion tileWorld = new Quaternion(
                (float)lookGalaxy.X,
                (float)lookGalaxy.Y,
                (float)lookGalaxy.Z,
                (float)lookGalaxy.W);

            Quaternion tileLocal = Quaternion.Inverse(surfaceWorld) * tileWorld;
            camera.SetPositionAndRotation(position, orbitFrame * tileLocal);
        }

        /// <summary>
        /// Returns to system flight at the top of the height band: the main camera place becomes the
        /// craft place, a hair outside 1.25 radii so the craft cannot re-enter in the same frame.
        /// The facing is kept and the up returns to world up.
        /// </summary>
        private void LeavePlanet()
        {
            if (State != SystemEntryState.Planet || layout == null)
            {
                return;
            }

            Transform camera = driver.CameraTransform;
            Vec3d local = driver.ActiveFrameLocalPosition;
            PlanetOrbitPlace place = PlanetOrbit.Place(
                planetNormal,
                planetEast,
                planetNorth,
                local.X,
                -local.Z,
                local.Y,
                planetBodyRadius,
                planetRadiusKm);

            Vec3d systemPosition = planetCentre + place.Position;
            Vec3d fromCentre = systemPosition - planetCentre;
            double distance = fromCentre.Length;
            double exit = planetBodyRadius * SolarSystemConstants.PlanetSpaceEnterRadii * (1.0 + 1e-6);
            if (distance < exit)
            {
                Vec3d direction = distance > 0.0 ? fromCentre / distance : planetNormal;
                systemPosition = planetCentre + direction * exit;
            }

            Quaternion worldRotation = camera != null ? camera.rotation : Quaternion.identity;
            Quatd worldQuat = new Quatd(worldRotation.x, worldRotation.y, worldRotation.z, worldRotation.w);
            Quatd systemOrientation = driver.Frames.ConvertOrientation(
                FrameKind.Galaxy,
                FrameKind.StarSystem,
                worldQuat);

            driver.SetFrames(SolarSystemFrame.Build(layout, starAbsolute));
            driver.SetPlayerState(new PlayerState(FrameKind.StarSystem, systemPosition, systemOrientation));

            State = SystemEntryState.InSystem;
            verticalLock = false;
            descendRequested = false;

            if (view != null)
            {
                view.SetUnitsPerSystemUnit(SolarSystemConstants.GalaxyUnitsPerSystemUnit);
            }

            DisposeSurfaceLayer();

            driver.SetCameraUpAxis(Vector3.up);
            driver.SetCameraFacing(worldRotation);
            driver.ApplyCameraTransform();
        }

        private static Vector3 ToWorldDirection(in Vec3d direction)
        {
            return new Vector3((float)direction.X, (float)direction.Y, (float)direction.Z);
        }

        /// <summary>
        /// Changes to the flat surface space (spec: landing-spec.md §2). The craft keeps its exact
        /// place: only the frame, the render origin and the render scale change.
        /// </summary>
        private void EnterSurface(
            in Vec3d systemPosition,
            in Vec3d bodyCentre,
            double bodyRadius,
            in Vec3d normal)
        {
            if (layout == null)
            {
                return;
            }

            surfaceBodyCentre = bodyCentre;
            surfaceBodyRadius = bodyRadius;
            surfaceRenderAnchor = driver.Frames.Convert(FrameKind.StarSystem, FrameKind.Galaxy, bodyCentre);
            surfaceGeometrySeed = SeedForBody(bodyCentre);
            surfaceLocal = LocalSurfaceFor(bodyCentre, normal, bodyRadius);

            Vec3d landingPoint = bodyCentre + normal * bodyRadius;
            Quatd surfaceRotation = SolarSystemFrame.SurfaceRotation(normal);
            FrameGraph graph = SolarSystemFrame.BuildWithSurface(layout, starAbsolute, landingPoint, surfaceRotation);

            Quatd orientation = driver.Frames.ConvertOrientation(
                driver.ActiveFrame,
                FrameKind.StarSystem,
                driver.CameraOrientationInActiveFrame());
            Vec3d surfacePosition = graph.Convert(FrameKind.StarSystem, FrameKind.Surface, systemPosition);

            driver.SetFrames(graph);
            driver.SetPlayerState(new PlayerState(
                FrameKind.Surface,
                surfacePosition,
                graph.ConvertOrientation(FrameKind.StarSystem, FrameKind.Surface, orientation)));

            State = SystemEntryState.Surface;
            verticalLock = descendRequested;
            descendRequested = false;

            if (view != null)
            {
                view.SetUnitsPerSystemUnit(SolarSystemConstants.SurfaceUnitsPerSystemUnit);
            }

            EnsureSurfaceLayer().Show(
                driver.ToRenderSpace(driver.Frames.Convert(FrameKind.StarSystem, FrameKind.Galaxy, landingPoint)),
                SurfaceRotationInWorld(graph),
                surfaceLocal,
                bodyRadius,
                surfaceGeometrySeed);

            // The flat plane is world-aligned, so the craft camera drops back onto world up here.
            driver.SetCameraUpAxis(Vector3.up);
        }

        /// <summary>
        /// Returns to the system space at the same physical place (spec: landing-spec.md §1). The
        /// surface layer is dropped and the render scale goes back to galaxy units.
        /// </summary>
        private void LeaveSurface()
        {
            if (State != SystemEntryState.Surface || layout == null)
            {
                return;
            }

            FrameGraph frames = driver.Frames;
            Vec3d systemPosition = frames.Convert(
                FrameKind.Surface,
                FrameKind.StarSystem,
                driver.ActiveFrameLocalPosition);
            Quatd orientation = frames.ConvertOrientation(
                FrameKind.Surface,
                FrameKind.StarSystem,
                driver.CameraOrientationInActiveFrame());

            driver.SetFrames(SolarSystemFrame.Build(layout, starAbsolute));
            driver.SetPlayerState(new PlayerState(FrameKind.StarSystem, systemPosition, orientation));

            State = SystemEntryState.InSystem;
            verticalLock = false;
            descendRequested = false;

            if (view != null)
            {
                view.SetUnitsPerSystemUnit(SolarSystemConstants.GalaxyUnitsPerSystemUnit);
            }

            DisposeSurfaceLayer();
            driver.SetCameraUpAxis(Vector3.up);
        }

        /// <summary>
        /// The surface space's per-frame work: the flat-plane clamp, the vertical lock, the tile pose
        /// and the take-off test. Gravity is off here — the plane holds the craft, and the next
        /// stage puts the player on it.
        /// </summary>
        private void UpdateSurface()
        {
            Transform camera = driver.CameraTransform;
            if (camera == null || layout == null)
            {
                return;
            }

            // The boost key is the release: the player pulls away without hunting for the land key.
            if (driver.BoostHeld)
            {
                verticalLock = false;
            }

            Vec3d localPosition = driver.ActiveFrameLocalPosition;
            double height = verticalLock
                ? SolarSystemConstants.SurfaceEyeHeight
                : BodyGravity.ClampToEyeHeight(localPosition.Y);

            if (!(height == localPosition.Y))
            {
                localPosition = new Vec3d(localPosition.X, height, localPosition.Z);
                driver.SetPlayerState(new PlayerState(
                    FrameKind.Surface,
                    localPosition,
                    driver.CameraOrientationInActiveFrame()));
                driver.ApplyCameraTransform();
            }

            if (surfaceLayer != null)
            {
                surfaceLayer.Update(
                    camera.position,
                    camera.rotation,
                    new Vector3(
                        (float)localPosition.X,
                        (float)localPosition.Y,
                        (float)localPosition.Z));
            }

            Vec3d systemPosition = driver.Frames.Convert(
                FrameKind.Surface,
                FrameKind.StarSystem,
                localPosition);

            if (SolarSystemLayout.IsOutsideSurfaceDoor(
                    Vec3d.Distance(systemPosition, surfaceBodyCentre),
                    surfaceBodyRadius))
            {
                LeaveSurface();
            }
        }

        /// <summary>The surface layer, built once per landing with the landed body's own land colour.</summary>
        private SurfaceLayer EnsureSurfaceLayer()
        {
            if (surfaceLayer != null)
            {
                return surfaceLayer;
            }

            Camera camera = driver.CameraTransform != null
                ? driver.CameraTransform.GetComponent<Camera>()
                : null;

            int planetIndex = PlanetIndexOf(surfaceBodyCentre);
            Color lit = planetIndex >= 0
                ? PlanetPalette.EarthLandLinear(planetIndex)
                : PlanetPalette.Linear(0);

            surfaceLayer = new SurfaceLayer(camera, lit);
            return surfaceLayer;
        }

        private void DisposeSurfaceLayer()
        {
            if (surfaceLayer != null)
            {
                surfaceLayer.Dispose();
                surfaceLayer = null;
            }
        }

        /// <summary>The surface frame's rotation in world axes, for the tile root.</summary>
        private static Quaternion SurfaceRotationInWorld(FrameGraph graph)
        {
            Quatd world = graph.RotationToGalaxy(FrameKind.Surface);
            return new Quaternion((float)world.X, (float)world.Y, (float)world.Z, (float)world.W);
        }

        /// <summary>The landing plane of a body: its geography, or none for a barren body or a moon.</summary>
        private PlanetLocalSurface LocalSurfaceFor(in Vec3d bodyCentre, in Vec3d normal, double bodyRadius)
        {
            PlanetGeography geography = null;
            int planetIndex = PlanetIndexOf(bodyCentre);
            if (planetIndex >= 0 && view != null)
            {
                geography = view.GeographyOf(planetIndex);
            }

            double radiusRadians = 3.0 * SolarSystemConstants.SurfacePatchSize / bodyRadius;
            return new PlanetLocalSurface(geography, normal, radiusRadians);
        }

        /// <summary>Index of the planet whose centre is exactly this point, or -1 for a moon or a stray.</summary>
        private int PlanetIndexOf(in Vec3d bodyCentre)
        {
            if (layout == null)
            {
                return -1;
            }

            for (int i = 0; i < layout.Planets.Count; i++)
            {
                if (layout.Planets[i].Position == bodyCentre)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// The feature seed of a body: the planet's geography seed, tagged per moon so sister moons
        /// differ. It is a pure function of the body, so the features are the same on every visit.
        /// </summary>
        private ulong SeedForBody(in Vec3d bodyCentre)
        {
            if (layout == null)
            {
                return 0UL;
            }

            for (int i = 0; i < layout.Planets.Count; i++)
            {
                SolarPlanet planet = layout.Planets[i];
                if (planet.Position == bodyCentre)
                {
                    return planet.GeographySeed;
                }

                for (int m = 0; m < planet.Moons.Count; m++)
                {
                    if (planet.Position + planet.Moons[m].Offset == bodyCentre)
                    {
                        unchecked
                        {
                            return planet.GeographySeed ^ (0x4D4F4F4EUL * (ulong)(m + 1));
                        }
                    }
                }
            }

            return layout.SystemSeed;
        }

        /// <summary>
        /// A planet's position in render space: the layout's system units converted through the
        /// star-anchored frame to galaxy units, then to the camera-relative float space the view draws
        /// in. Orbit radii of 100,000–450,000 system units become 100–450 render units.
        ///
        /// <para>
        /// Render space is anchored on the star for the whole visit, so this point does not change as
        /// the player moves and the planets are placed once, on entry.
        ///
        /// <para>
        /// Only valid once <see cref="InSystemSpace"/> is true: before that the origin is still the
        /// galaxy sector centre and a position computed against it is off by the whole offset between
        /// the two anchors.
        /// </para>
        /// </summary>
        private Vector3 PlanetRenderPosition(in Vec3d systemPosition)
        {
            return driver.ToRenderSpace(
                driver.Frames.Convert(FrameKind.StarSystem, FrameKind.Galaxy, systemPosition));
        }

        /// <summary>
        /// Turns the camera onto the star and keeps it there. Exponential ease rather than a snap, so a
        /// player who enters at the edge of the 30° cone sees a turn instead of a jump.
        /// </summary>
        private void LockLook(double deltaTime)
        {
            Transform camera = driver.CameraTransform;
            if (camera == null)
            {
                return;
            }

            Vector3 toStar = driver.ToRenderSpace(starAbsolute) - camera.position;
            if (toStar.sqrMagnitude < 1e-3f)
            {
                return;
            }

            Vector3 direction = toStar.normalized;

            // Looking straight up or down makes Vector3.up a degenerate basis vector.
            Vector3 up = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > 0.999f
                ? Vector3.forward
                : Vector3.up;

            Quaternion look = Quaternion.LookRotation(direction, up);
            float weight = Mathf.Clamp01((float)deltaTime / LookLockSeconds);

            facing = Quaternion.Slerp(facing, look, weight);
            camera.rotation = facing;
        }

        /// <summary>
        /// Applies the distance scale to the planets and the moons (spec §6.5) and the speed fraction
        /// they set (spec §8.1). Their orbit positions are fixed for the visit; only each body's drawn scale
        /// changes with the camera, a moon's offset follows its planet's scale, and the craft's move
        /// direction decides whether a body brakes it or lets it leave.
        /// </summary>
        private void PlaceBodies()
        {
            if (view == null || driver.CameraTransform == null)
            {
                return;
            }

            view.PlaceBodies(driver.CameraTransform.position, driver.MoveDirection);
        }

        private void PlaceStar()
        {
            if (!hasStar)
            {
                return;
            }

            SystemBodyView body = EnsureView(layout.Spectral);
            body.SetProxyVisible(false);
            body.SetStarVisible(true);

            // The view takes a radius in render units, and render space is galaxy units even inside
            // a system: 3,500 system units is 3.5 render units. Passing the system radius raw made
            // the star 1,000x too large, so at the 20,000-unit standoff the camera was inside the
            // mesh and (back-face culling) saw no star at all.
            body.PlaceStar(
                driver.ToRenderSpace(starAbsolute),
                (float)(SolarSystemConstants.StarVisualRadius * driver.RenderUnitsPerSystemUnit));
        }

        /// <summary>
        /// The galaxy-space proxy (spec §9.3): the same body at 3.5 units, visible within 600 galaxy
        /// units of the nearest star. It exists so the VFX point does not pop into a 16° sphere at the
        /// entry radius; the point itself is suppressed by the renderer while the proxy is showing.
        /// </summary>
        private void PlaceProxy()
        {
            StarApproach approach = driver.Approach;

            if (!approach.HasStar || approach.Distance > SolarSystemConstants.ProxyVisibleGalaxy)
            {
                if (view != null)
                {
                    view.SetProxyVisible(false);
                }

                proxyApproach = StarApproach.None;
                proxyVisible = false;
                return;
            }

            bool starChanged = !proxyApproach.HasStar || !(proxyApproach.Star == approach.Star);
            if (starChanged)
            {
                StarData star;
                if (!driver.TryGetStar(approach.Star, out star))
                {
                    if (view != null)
                    {
                        view.SetProxyVisible(false);
                    }

                    proxyApproach = StarApproach.None;
                    proxyVisible = false;
                    return;
                }

                proxyPosition = driver.ToRenderSpace(star.Position.ToAbsoluteUnits());
                EnsureView(star.Spectral);
                proxyApproach = approach;
            }

            if (view == null)
            {
                return;
            }

            view.SetStarVisible(false);
            view.SetProxyVisible(true);
            view.PlaceProxy(
                proxyPosition,
                (float)(SolarSystemConstants.StarVisualRadius * SolarSystemConstants.GalaxyUnitsPerSystemUnit));


            proxyVisible = true;
        }

        /// <summary>
        /// The star to suppress in the near-star buffer while the proxy covers it. Zero when no proxy is
        /// showing.
        /// </summary>
        public bool ProxyVisible
        {
            get { return proxyVisible; }
        }

        /// <summary>Id of the star the proxy is standing in for, or default when none is showing.</summary>
        public StarId ProxyStar
        {
            get { return proxyApproach.HasStar ? proxyApproach.Star : default(StarId); }
        }

        /// <summary>Reuses the body view, rebuilding it only when the star's colour changes.</summary>
        private SystemBodyView EnsureView(SpectralClass spectral)
        {
            if (view != null && viewSpectralSet && viewSpectral == spectral)
            {
                return view;
            }

            if (view != null)
            {
                view.Dispose();
            }

            view = new SystemBodyView(spectral);
            viewSpectral = spectral;
            viewSpectralSet = true;
            return view;
        }
    }
}
