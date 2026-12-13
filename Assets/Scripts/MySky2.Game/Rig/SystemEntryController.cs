using MySky2.Core.Approach;
using MySky2.Core.Coordinates;
using MySky2.Core.Frames;
using MySky2.Core.Galaxy;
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
            driver.ApplyCameraTransform();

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
            driver.ApplyCameraTransform();
        }

        /// <summary>
        /// Holds the craft outside the star. One clamp, no collision system: it stops the most obvious
        /// immersion break and nothing else (spec §7.4).
        /// </summary>
        private void ClampAndCheckExit()
        {
            FrameGraph frames = driver.Frames;
            FrameKind active = driver.ActiveFrame;

            Vec3d systemLocal = frames.Convert(active, FrameKind.StarSystem, driver.ActiveFrameLocalPosition);
            Vec3d clamped = SolarSystemLayout.ClampToMinStarDistance(systemLocal);

            if (!(clamped == systemLocal))
            {
                driver.SetPlayerState(new PlayerState(
                    active,
                    frames.Convert(FrameKind.StarSystem, active, clamped),
                    driver.CameraOrientationInActiveFrame()));
                driver.ApplyCameraTransform();
            }

            if (SolarSystemLayout.IsOutsideExitVolume(clamped))
            {
                Exit();
            }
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
                (float)(SolarSystemConstants.StarVisualRadius * SolarSystemConstants.GalaxyUnitsPerSystemUnit));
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
