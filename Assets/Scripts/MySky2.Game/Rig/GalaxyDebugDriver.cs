using System.Globalization;
using MySky2.Core.Approach;
using MySky2.Core.Coordinates;
using MySky2.Core.Frames;
using MySky2.Core.Galaxy;
using MySky2.Core.Streaming;
using MySky2.Core.Systems;
using MySky2.Game.SolarSystem;
using MySky2.Game.Starfield;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MySky2.Game.Rig
{
    /// <summary>
    /// Owns the player's state and keeps the camera in a small local float space. The camera never
    /// holds an absolute galaxy position: it sits at Local - 500, i.e. within ±500 units of the render
    /// origin, which is the camera-relative design URP needs (§1, §11.4).
    ///
    /// <para>
    /// Since Stage 5 the authoritative state is a <see cref="PlayerState"/> in the active frame. The
    /// galaxy position the streamer and gizmos consume is derived through the <see cref="FrameGraph"/>,
    /// so switching frames (§10.2) re-expresses the player without moving it: the camera stays put and
    /// only the numbers in the HUD change units. F1/F2/F3 select Galaxy/StarSystem/Planet.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class GalaxyDebugDriver : MonoBehaviour
    {
        [SerializeField] private string galaxySeedHex = "5EED5EED5EED5EED";
        [SerializeField] private Vector3Int startSector = Vector3Int.zero;
        [SerializeField] private Vector3 startLocal = new Vector3(500f, 500f, 500f);

        [Header("Star approach")]
        [Tooltip(
            "Distance at which the craft starts braking, in galaxy units. The stars in the " +
            "placeholder galaxy average ~200 units apart, so a well much wider than that would brake " +
            "everywhere. Values are clamped into the Core's required order, so a mistyped radius " +
            "cannot disable the well.")]
        [SerializeField, Min(1f)] private float approachSlowdownDistance = 250f;

        [Tooltip("Distance at which the craft is held at its minimum speed, in galaxy units.")]
        [SerializeField, Min(0.5f)] private float approachCaptureDistance = 60f;

        [Tooltip(
            "Distance at which entry becomes ready, in galaxy units. Recorded only: generation is " +
            "not implemented yet.")]
        [SerializeField, Min(0.1f)] private float approachEntryDistance = 25f;

        [Tooltip(
            "Speed inside the capture radius, as a fraction of the base speed. 0.15 keeps the wheel " +
            "authoritative near a star: a 2% floor made every wheel notch invisible and left the " +
            "craft pinned at the star.")]
        [SerializeField, Range(0.001f, 1f)] private float approachMinimumSpeedFraction = 0.15f;

        [Header("Planet geography")]
        [Tooltip(
            "Prototype land and sea controls for the Earth-like planets. Code defaults match the " +
            "Core defaults, so an untouched scene still gets a sensible planet. The planet seed is " +
            "not here: it comes from the star and the planet index.")]
        [SerializeField] private PlanetGeographyOptions planetGeography = new PlanetGeographyOptions();

        private const double StarDensityProbability = 0.02;

        /// <summary>
        /// Sectors the star cache may scan for the first time per update. A fresh neighbourhood is
        /// ~823 sectors, so a warp fills in over roughly half a second instead of stalling one frame.
        /// </summary>
        public const int StarSectorsPerRefresh = 32;

        private Camera rigCamera;
        private FlycamInput flycam;
        private TileCameraController tileCamera;
        private SectorStreamer streamer;
        private TestSystem testSystem;
        private FrameTransitionService transitions;
        private FrameGraph frames;
        private SystemEntryController entry;
        private StarFieldRenderer starField;

        private PlayerState playerState;
        private ApproachTuning tuning;
        private StarApproach approach;
        private bool entryArmed;

        // Lookup cache: the star's absolute position only changes when the nearest star changes, so a
        // per-frame scan of the visible population is avoided without assuming anything about order.
        private StarId nearestStarId;
        private Vec3d nearestStarAbsolute;
        private bool nearestStarFound;

        public GalaxyPosition Position
        {
            get
            {
                Vec3d absolute = Frames.Convert(playerState.Frame, FrameKind.Galaxy, playerState.LocalPosition);
                return GalaxyPosition.FromAbsolute(absolute);
            }
        }

        /// <summary>
        /// Stage 4's streamed neighbourhood and the Stage 3 population cache behind the gizmo markers
        /// and the HUD. Created lazily so the Scene view can draw markers in edit mode too.
        /// </summary>
        public SectorStreamer Streamer
        {
            get
            {
                if (streamer == null)
                {
                    streamer = new SectorStreamer(
                        GalaxySeed,
                        new ConstantStarDensity(StarDensityProbability),
                        CoordinateConstants.SectorRadius);
                }

                return streamer;
            }
        }

        /// <summary>
        /// The prototype's star system and the three registered frames (§10.1). Anchored on the rig's
        /// start point, which is a pure function of the serialized start fields — so the planet layout
        /// and every conversion are identical on every Play session.
        /// </summary>
        public TestSystem TestSystem
        {
            get
            {
                if (testSystem == null)
                {
                    testSystem = MySky2.Core.Frames.TestSystem.Create(GalaxySeed, StartAbsoluteUnits);
                }

                return testSystem;
            }
        }

        /// <summary>The frame the player and the HUD are currently expressed in.</summary>
        public FrameKind ActiveFrame { get { return playerState.Frame; } }

        /// <summary>The player's position in <see cref="ActiveFrame"/>'s units.</summary>
        public Vec3d ActiveFrameLocalPosition { get { return playerState.LocalPosition; } }

        /// <summary>
        /// How many galaxy units one unit of the active frame spans: 1 for Galaxy and StarSystem,
        /// 0.001 for Planet. The HUD shows this so a scale change is never mistaken for a jump.
        /// </summary>
        public double GalaxyUnitsPerActiveFrameUnit
        {
            get
            {
                double units = 1.0;
                FrameKind kind = playerState.Frame;

                while (true)
                {
                    CoordinateFrame frame = Frames.Get(kind);
                    if (!frame.Parent.HasValue)
                    {
                        return units;
                    }

                    units /= frame.ChildUnitsPerParentUnit;
                    kind = frame.Parent.Value;
                }
            }
        }

        /// <summary>
        /// The nearest star and the speed cap derived from it (stage 6). Recomputed every LateUpdate
        /// from the streamed population, so the distance it reports is the one the HUD shows.
        /// </summary>
        public StarApproach Approach { get { return approach; } }

        /// <summary>The radii shaping the well, as serialized in the inspector.</summary>
        public ApproachTuning Tuning { get { return tuning; } }

        /// <summary>The planet geography controls, as serialized in the inspector.</summary>
        public PlanetGeographyOptions PlanetGeography
        {
            get { return planetGeography; }
        }

        /// <summary>Sectors that entered at the most recent sector crossing.</summary>
        public int LastEntered { get; private set; }

        /// <summary>Sectors that left at the most recent sector crossing.</summary>
        public int LastLeft { get; private set; }

        public float SpeedUnitsPerSecond { get; private set; }

        /// <summary>Base speed before boost, i.e. the number the mouse wheel sets.</summary>
        public float BaseSpeed
        {
            get { return flycam != null ? flycam.BaseSpeed : 0f; }
        }

        public bool BoostHeld
        {
            get { return flycam != null && flycam.BoostHeld; }
        }

        /// <summary>
        /// The move direction this frame's keys ask for, in world space; zero when no key is held. A
        /// planet or a moon uses it to brake only a craft that flies toward it (spec §8).
        /// </summary>
        public Vector3 MoveDirection
        {
            get { return flycam != null ? flycam.MoveDirection : Vector3.zero; }
        }

        public Transform CameraTransform
        {
            get { return rigCamera != null ? rigCamera.transform : null; }
        }

        /// <summary>Parsed galaxy seed; the field is hex text so it stays readable in the inspector.</summary>
        public ulong GalaxySeed
        {
            get
            {
                ulong parsed;
                if (ulong.TryParse(galaxySeedHex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out parsed))
                {
                    return parsed;
                }

                return CoordinateConstants.DefaultGalaxySeed;
            }
        }

        /// <summary>
        /// Absolute position of the render origin: the player's sector centre in galaxy space, or the
        /// visited star while a system is active.
        ///
        /// <para>
        /// Galaxy space tiles by sector, so the camera's world position is Local - 500 on every axis and
        /// jumps by a whole sector at a crossing, with everything placed through <see cref="ToRenderSpace"/>
        /// re-basing with it. A system does not need that: anchoring the origin on the star keeps the
        /// camera within ±500 galaxy units of it (the exit volume), so nothing re-bases while the player
        /// flies around inside and the static system bodies are placed once and stay correct.
        /// </para>
        /// </summary>
        public Vec3d RenderOriginInAbsoluteUnits
        {
            get
            {
                // The surface and planet spaces are anchored on the landed body's centre, at the
                // surface scale.
                if (entry != null && (entry.InSurface || entry.InPlanet))
                {
                    return entry.SurfaceRenderAnchor;
                }

                if (entry != null && entry.InSystemSpace)
                {
                    return entry.RenderAnchor;
                }

                SectorCoord sector = Position.Sector;
                double size = CoordinateConstants.SectorSize;
                double half = size * 0.5;
                return new Vec3d(
                    (double)sector.X * size + half,
                    (double)sector.Y * size + half,
                    (double)sector.Z * size + half);
            }
        }

        /// <summary>
        /// The live frame graph: the galaxy-only debug graph, or the visited system's star-anchored
        /// graph while the player is inside one.
        /// </summary>
        public FrameGraph Frames { get { return frames; } }

        /// <summary>The system visit, or null before <see cref="Awake"/> has run.</summary>
        public SystemEntryController Entry { get { return entry; } }

        /// <summary>The frozen-sky renderer, cached so the visit can freeze and release it.</summary>
        public StarFieldRenderer StarField { get { return starField; } }

        /// <summary>The scene's tile-space player object, or null when the scene has none.</summary>
        public TileCameraController TileCamera { get { return tileCamera; } }

        /// <summary>
        /// Angle between the camera's forward axis and the direction to the nearest star, in degrees, or
        /// infinity when no star is streamed. The entry gate reads this, and the HUD shows it so the
        /// gate is explainable (spec §7.2).
        /// </summary>
        public double FacingAngleDegrees { get; private set; }

        private FrameTransitionService Transitions
        {
            get
            {
                if (transitions == null)
                {
                    transitions = new FrameTransitionService(Frames);
                }

                return transitions;
            }
        }

        private Vec3d StartAbsoluteUnits
        {
            get
            {
                return new GalaxyPosition(
                    new SectorCoord(startSector.x, startSector.y, startSector.z),
                    new Vec3d(startLocal.x, startLocal.y, startLocal.z)).ToAbsoluteUnits();
            }
        }

        private void Awake()
        {
            rigCamera = Camera.main;
            flycam = FindFirstObjectByType<FlycamInput>();
            tileCamera = FindFirstObjectByType<TileCameraController>();
            starField = FindFirstObjectByType<StarFieldRenderer>();

            // The galaxy-only debug graph: Galaxy, a 1:1 StarSystem at the start point and the Planet
            // frame on its first planet. A visit swaps in a star-anchored graph and swaps this one
            // back on exit, because the graph cannot replace a registered frame (§13 risk 5).
            frames = TestSystem.Frames;

            playerState = new PlayerState(FrameKind.Galaxy, StartAbsoluteUnits, Quatd.Identity);
            tuning = BuildTuning();
            approach = StarApproach.None;
            FacingAngleDegrees = double.PositiveInfinity;
            entry = new SystemEntryController(this);
            ApplyCameraTransform();
        }

        // LateUpdate, not Update: FlycamInput samples the devices in Update, so by LateUpdate the frame's
        // movement and orientation are current — no one-frame input lag. The negative execution order
        // above is only there so this component's Awake runs before the rig's other Awake calls read it.
        private void LateUpdate()
        {
            float deltaTime = Time.deltaTime;

            HandleFrameKeys();

            if (flycam != null)
            {
                SpeedUnitsPerSecond = flycam.SpeedUnitsPerSecond;
            }

            // The glide owns the craft's position while it runs, so input is skipped rather than
            // applied and then overwritten.
            entry.Move(deltaTime);

            // In planet space the tile camera controller owns the tile-space motion and reports it
            // back through the entry, so the driver does not move the player a second time.
            if (!entry.OwnsMotion && !entry.InPlanet)
            {
                MoveWithInput(deltaTime);
            }

            ApplyCameraTransform();

            // Look-lock, the star clamp, the exit check and body placement all need the camera where
            // this frame put it.
            entry.AfterCamera(deltaTime);

            // Sector streaming is galaxy work: inside a system the sky is the frozen backdrop, the entry
            // gate is off and the derived galaxy position stays within the exit volume of the star, all
            // of which the last galaxy neighbourhood already covers. Leaving it idle is what keeps the
            // sector tiling out of a system.
            if (!entry.InSystemSpace)
            {
                // The diff is empty on every in-sector frame, so the HUD keeps the last crossing's counts.
                StreamDiff diff = Streamer.Update(Position, StarSectorsPerRefresh);
                if (diff.Changed)
                {
                    LastEntered = diff.Entered.Count;
                    LastLeft = diff.Left.Count;
                }
            }

            UpdateApproach();
        }

        /// <summary>
        /// Applies the wheel-set speed to the craft in active-frame units. The camera stays
        /// galaxy-aligned (it never re-parents), so its direction is re-expressed in the active frame
        /// so the speed means "units per second in the frame the HUD shows" — 100 u/s in Planet is
        /// 0.1 galaxy u/s.
        /// </summary>
        private void MoveWithInput(double deltaTime)
        {
            if (flycam == null)
            {
                return;
            }

            Vector3 direction = flycam.MoveDirection;
            if (direction.sqrMagnitude <= 0f || SpeedUnitsPerSecond <= 0f)
            {
                return;
            }

            double step = SpeedUnitsPerSecond * deltaTime;
            Quatd frameRotation = Frames.RotationToGalaxy(playerState.Frame);
            Vec3d frameDirection = frameRotation.Inverse.Rotate(
                new Vec3d(direction.x, direction.y, direction.z));

            playerState = new PlayerState(
                playerState.Frame,
                playerState.LocalPosition + frameDirection * step,
                CameraOrientationInActiveFrame());
        }

        /// <summary>
        /// Computes the well's speed cap for this frame and applies it to the craft.
        ///
        /// <para>
        /// The cap takes effect on the next frame: LateUpdate has already moved the camera with this
        /// frame's speed, so the slowdown lags the distance by one frame. That is invisible at these
        /// speeds and avoids a second position update in the same frame.
        /// </para>
        ///
        /// <para>
        /// Generation is not implemented. Inside the entry radius the driver only records that the
        /// transition is ready, so the trigger point can be tested before anything is built.
        /// </para>
        /// </summary>
        private void UpdateApproach()
        {
            if (flycam == null)
            {
                approach = StarApproach.None;
                FacingAngleDegrees = double.PositiveInfinity;
                return;
            }

            if (entry.OwnsMotion)
            {
                // The glide is position-interpolated: evaluating the well or touching the speed scale
                // mid-glide would fight it for the same frame's position (spec §8).
                approach = StarApproach.None;
                FacingAngleDegrees = double.PositiveInfinity;
                return;
            }

            if (playerState.Frame != FrameKind.Galaxy)
            {
                // Inside a system there is no well. The wheel number is the player's feel number and
                // is left alone; the frame scales what one wheel unit means (spec §8) — 100 feel
                // units/s is 10,000 system units/s, i.e. 100x the raw base speed.
                approach = StarApproach.None;
                FacingAngleDegrees = double.PositiveInfinity;
                // The planets and the moons slow the craft near their orbit bands with a fraction of
                // the same speed scale: one path, and it can only make the craft slower.
                if (playerState.Frame == FrameKind.StarSystem)
                {
                    flycam.SpeedScale = (float)(SolarSystemConstants.SystemSpeedPerWheelUnit * entry.BodySpeedFraction);
                }
                else if (playerState.Frame == FrameKind.Surface)
                {
                    // One wheel unit is one surface unit per second: wheel 100 is 100 units/s.
                    flycam.SpeedScale = (float)SolarSystemConstants.SurfaceSpeedPerWheelUnit;
                }
                else
                {
                    flycam.SpeedScale = 1f;
                }
                entryArmed = false;
                return;
            }

            StarApproach next = StarApproachEvaluator.Evaluate(
                Position.ToAbsoluteUnits(),
                Streamer.Stars.Visible,
                tuning);

            flycam.SpeedScale = next.SpeedFraction;

            double facing = double.PositiveInfinity;
            if (next.HasStar)
            {
                Vec3d toStar = DirectionToStar(next.Star);
                facing = EntryGate.FacingAngleDegrees(CameraForward(), toStar);
            }

            approach = next;
            FacingAngleDegrees = facing;

            bool armed = EntryGate.IsSatisfied(playerState.Frame, next, facing);
            if (armed && !entryArmed)
            {
                Debug.Log(
                    "[GalaxyDebugDriver] Entering " + next.Star + " at " +
                    next.Distance.ToString("F1", CultureInfo.InvariantCulture) + " u.");
                entry.Begin(next);
            }

            entryArmed = armed;
        }

        /// <summary>The camera's forward axis in galaxy axes.</summary>
        private Vec3d CameraForward()
        {
            if (flycam == null)
            {
                return new Vec3d(0.0, 0.0, 1.0);
            }

            Vector3 forward = flycam.Rotation * Vector3.forward;
            return new Vec3d(forward.x, forward.y, forward.z);
        }

        /// <summary>
        /// Direction from the craft to a star, in galaxy axes. The star's absolute position is cached
        /// by id: it is stable, while the direction is not, so only the id needs a scan.
        /// </summary>
        private Vec3d DirectionToStar(in StarId star)
        {
            if (!nearestStarFound || !(nearestStarId == star))
            {
                if (!TryGetStarAbsolute(star, out nearestStarAbsolute))
                {
                    nearestStarFound = false;
                    return Vec3d.Zero;
                }

                nearestStarId = star;
                nearestStarFound = true;
            }

            return nearestStarAbsolute - Position.ToAbsoluteUnits();
        }

        /// <summary>
        /// The streamed star with this id, if it is still in the neighbourhood. Entry and the star proxy
        /// both need the star's real position and colour, which the single-<c>float4</c> render buffer
        /// deliberately does not carry.
        /// </summary>
        public bool TryGetStar(in StarId id, out StarData star)
        {
            System.Collections.Generic.IReadOnlyList<StarData> visible = Streamer.Stars.Visible;
            for (int i = 0; i < visible.Count; i++)
            {
                if (visible[i].Id == id)
                {
                    star = visible[i];
                    return true;
                }
            }

            star = default(StarData);
            return false;
        }

        private bool TryGetStarAbsolute(in StarId id, out Vec3d absolute)
        {
            StarData star;
            if (TryGetStar(id, out star))
            {
                absolute = star.Position.ToAbsoluteUnits();
                return true;
            }

            absolute = Vec3d.Zero;
            return false;
        }

        /// <summary>
        /// Builds the Core tuning from the serialized fields, clamping them into the order the Core
        /// requires so a mistyped inspector value cannot throw in Awake and leave the rig dead.
        /// </summary>
        private ApproachTuning BuildTuning()
        {
            double slowdown = System.Math.Max(1.0, approachSlowdownDistance);
            double capture = System.Math.Clamp(approachCaptureDistance, 0.5, slowdown);
            double entry = System.Math.Clamp(approachEntryDistance, 0.1, capture);

            return new ApproachTuning(slowdown, capture, entry, approachMinimumSpeedFraction);
        }

        /// <summary>
        /// F1/F2/F3 jump straight to a frame. The transition preserves the logical position, so nothing
        /// moves on screen — only the units in the HUD change (§10.2).
        /// </summary>
        private void HandleFrameKeys()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            // The land key. It works in the system space near a body and on the surface itself.
            if (keyboard.lKey.wasPressedThisFrame)
            {
                entry.HandleLandKey();
            }

            // No debug jump from the surface or planet space: the spaces are a chain, and the only
            // way out is the way in, by place (spec: landing-spec.md §1).
            if (entry.InSurface || entry.InPlanet)
            {
                return;
            }

            if (keyboard.f1Key.wasPressedThisFrame)
            {
                // F1 inside a system is the debug exit, and it must go through the real exit path so
                // the pixel sky and the VFX transform are restored (spec §7.4).
                if (entry.InSystem)
                {
                    entry.DebugExit();
                }
                else
                {
                    SwitchFrame(FrameKind.Galaxy);
                }
            }

            // F2 inside a system is a no-op: the debug galaxy-style StarSystem graph is not what the
            // visit is expressed in, so there is nothing meaningful to switch to.
            if (keyboard.f2Key.wasPressedThisFrame && !entry.InSystem) { SwitchFrame(FrameKind.StarSystem); }
            if (keyboard.f3Key.wasPressedThisFrame) { SwitchFrame(FrameKind.Planet); }
        }

        /// <summary>
        /// Re-expresses the player in <paramref name="target"/> through
        /// <see cref="FrameTransitionService"/>: position and orientation are converted together, and a
        /// refused transition leaves the current frame untouched. Returns false if the frame is unknown.
        /// </summary>
        public bool SwitchFrame(FrameKind target)
        {
                        PlayerState current = new PlayerState(
                playerState.Frame,
                playerState.LocalPosition,
                CameraOrientationInActiveFrame());

            PlayerState next;
            if (!Transitions.TryTransition(current, target, out next))
            {
                return false;
            }

            playerState = next;
            ApplyCameraTransform();
            return true;
        }

        /// <summary>Warps to a sector, keeping the current local offset.</summary>
        public void WarpTo(SectorCoord sector)
        {
            WarpTo(sector, Position.Local);
        }

        public void WarpTo(SectorCoord sector, in Vec3d local)
        {
            SetGalaxyAbsolute(new GalaxyPosition(sector, local).ToAbsoluteUnits());
        }

        /// <summary>
        /// Relative warp. Returns false instead of throwing when the target sector index would leave the
        /// int domain: SectorCoord.Offset is checked on purpose, and an uncaught OverflowException in
        /// Update would break the rig rather than report a failed debug jump.
        /// </summary>
        public bool TryJumpSectors(int dx, int dy, int dz)
        {
            SectorCoord target;
            try
            {
                target = Position.Sector.Offset(dx, dy, dz);
            }
            catch (System.OverflowException)
            {
                return false;
            }

            WarpTo(target);
            return true;
        }

        public void ResetToOrigin()
        {
            double half = CoordinateConstants.SectorSize * 0.5;
            SetGalaxyAbsolute(new Vec3d(half, half, half));
        }

        /// <summary>
        /// Render units per system unit in the active space: 0.001 (galaxy units) in the galaxy and
        /// the system, 1 on the surface. Every render position and radius uses it.
        /// </summary>
        public double RenderUnitsPerSystemUnit
        {
            get
            {
                return entry != null && (entry.InSurface || entry.InPlanet)
                    ? SolarSystemConstants.SurfaceUnitsPerSystemUnit
                    : SolarSystemConstants.GalaxyUnitsPerSystemUnit;
            }
        }

        /// <summary>
        /// Maps an absolute galaxy position into camera-local float space. The surface space
        /// multiplies the offset by 1,000, so a 3,000-unit planet is 3,000 render units there.
        /// </summary>
        public Vector3 ToRenderSpace(in Vec3d absoluteUnits)
        {
            Vec3d origin = RenderOriginInAbsoluteUnits;
            double scale = entry != null && (entry.InSurface || entry.InPlanet)
                ? SolarSystemConstants.SurfaceUnitsPerGalaxyUnit
                : 1.0;

            return new Vector3(
                (float)((absoluteUnits.X - origin.X) * scale),
                (float)((absoluteUnits.Y - origin.Y) * scale),
                (float)((absoluteUnits.Z - origin.Z) * scale));
        }

        /// <summary>
        /// Moves the player to a galaxy point while staying in the active frame: warping must not change
        /// the frame the HUD shows, so the new point is converted into it.
        /// </summary>
        private void SetGalaxyAbsolute(in Vec3d absoluteUnits)
        {
            Vec3d localInFrame = Frames.Convert(FrameKind.Galaxy, playerState.Frame, absoluteUnits);
            playerState = new PlayerState(playerState.Frame, localInFrame, CameraOrientationInActiveFrame());
            ApplyCameraTransform();
        }

        /// <summary>The camera's facing in galaxy axes: the frame every orientation conversion starts from.</summary>
        public Quatd CameraOrientationInGalaxy()
        {
            if (flycam == null)
            {
                return Quatd.Identity;
            }

            Quaternion rotation = flycam.Rotation;
            return new Quatd(rotation.x, rotation.y, rotation.z, rotation.w);
        }

        /// <summary>The camera's facing, re-expressed in the active frame's axes.</summary>
        public Quatd CameraOrientationInActiveFrame()
        {
            return Frames.ConvertOrientation(FrameKind.Galaxy, playerState.Frame, CameraOrientationInGalaxy());
        }

        /// <summary>
        /// Places the camera for the current player state. Public because a visit needs it mid-frame:
        /// the glide moves the craft after the driver has already positioned the camera, and the
        /// clamp can move it again.
        /// </summary>
        public void ApplyCameraTransform()
        {
            if (rigCamera == null)
            {
                return;
            }

            rigCamera.transform.position = ToRenderSpace(Position.ToAbsoluteUnits());
            if (flycam != null)
            {
                rigCamera.transform.rotation = flycam.Rotation;
            }
        }

        /// <summary>
        /// Installs a different frame graph. The transition service caches the graph it was built with,
        /// so it is discarded rather than left pointing at the old tree.
        /// </summary>
        internal void SetFrames(FrameGraph graph)
        {
            frames = graph;
            transitions = null;
        }

        /// <summary>Replaces the player state outright. The visit converts it; it never invents one.</summary>
        internal void SetPlayerState(PlayerState state)
        {
            playerState = state;
        }

        /// <summary>Locks the flycam during the glide: no translation, no mouse look, no speed change.</summary>
        internal void SetControlLocked(bool locked)
        {
            if (flycam != null)
            {
                flycam.ControlLocked = locked;
            }
        }

        /// <summary>
        /// Sets the up axis of the craft's camera and re-places it. The planet space passes the
        /// surface normal under the craft, so the camera's up is the ground's up and it orbits the
        /// body; the galaxy, the glide and the flat surface space pass world up.
        /// </summary>
        internal void SetCameraUpAxis(Vector3 worldUp)
        {
            if (flycam != null)
            {
                flycam.SetUpAxis(worldUp);
            }

            ApplyCameraTransform();
        }

        /// <summary>Writes a facing back into the flycam, so control returns looking where the glide ended.</summary>
        internal void SetCameraFacing(Quaternion rotation)
        {
            if (flycam != null)
            {
                flycam.SetRotation(rotation);
            }
        }
    }
}
