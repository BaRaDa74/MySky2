using MySky2.Core.Systems;
using MySky2.Game.Rig;
using UnityEngine;

namespace MySky2.Game.SolarSystem
{
    /// <summary>
    /// The tile camera as the player object in the flat tiled space (spec: landing-spec.md §6).
    /// It owns the place (plane offset and height) and facing in tile space, reads the shared
    /// <see cref="FlycamInput"/> on the main camera, and puts its own transform at the landing
    /// point plus the surface frame times the local place. World up is Unity world up and forward
    /// is its own local forward, so it never rolls.
    ///
    /// <para>
    /// It holds no frames, doors or orbit: <see cref="SystemEntryController"/> keeps those, asks
    /// this component for the local place and facing, and places the main camera from them.
    /// </para>
    /// </summary>
    public sealed class TileCameraController : MonoBehaviour
    {
        [Header("Shared input")]
        [Tooltip(
            "The FlycamInput on the main camera. The tile space reuses it: no second input poll " +
            "and no second cursor lock or wheel.")]
        [SerializeField] private FlycamInput flycam;

        [Header("Tile space (mirrors SolarSystemConstants; the Core constants stay authoritative)")]
        [Tooltip("Surface units. Bottom of the planet-space height band.")]
        [SerializeField] private float heightMin = (float)SolarSystemConstants.PlanetSpaceHeightMin;

        [Tooltip("Surface units. Top of the planet-space height band.")]
        [SerializeField] private float heightMax = (float)SolarSystemConstants.PlanetSpaceHeightMax;

        [Tooltip("Body radii. Distance at which planet space is entered and left.")]
        [SerializeField] private float enterRadii = (float)SolarSystemConstants.PlanetSpaceEnterRadii;

        [Tooltip("Kilometres. Side of one tile (one surface patch).")]
        [SerializeField] private float tileSizeKm = (float)SolarSystemConstants.SurfaceTileSizeKm;

        [Tooltip("Degrees. Pitch limit of the tile camera.")]
        [SerializeField] private float pitchLimitDegrees = FlycamInput.MaxPitchDegrees;

        [Tooltip("Surface units per second per wheel unit.")]
        [SerializeField] private float speedFactor = (float)SolarSystemConstants.SurfaceSpeedPerWheelUnit;

        private Camera viewCamera;
        private bool active;
        private Vector3 landingRender;
        private Quaternion surfaceFrame = Quaternion.identity;
        private Vector3 localPosition;
        private Quaternion rotation = Quaternion.identity;
        private double requestedHeight;

        /// <summary>True while the tile camera is the player object in tile space.</summary>
        public bool Active { get { return active; } }

        /// <summary>The player place in the surface frame: +X is east, +Y is the height, +Z is south.</summary>
        public Vector3 LocalPosition { get { return localPosition; } }

        /// <summary>The tile camera facing in world axes: Unity world up and its own local forward.</summary>
        public Quaternion Rotation { get { return rotation; } }

        /// <summary>Height above the tile plane before the band clamp. The leave test reads this.</summary>
        public double RequestedHeight { get { return requestedHeight; } }

        /// <summary>Mirror of the Core height band bound, shown in the inspector.</summary>
        public float HeightMin { get { return heightMin; } }

        /// <summary>Mirror of the Core height band bound, shown in the inspector.</summary>
        public float HeightMax { get { return heightMax; } }

        /// <summary>Mirror of the Core planet-space enter radius, shown in the inspector.</summary>
        public float EnterRadii { get { return enterRadii; } }

        /// <summary>Mirror of the Core tile size, shown in the inspector.</summary>
        public float TileSizeKm { get { return tileSizeKm; } }

        /// <summary>Mirror of the flycam pitch limit, shown in the inspector.</summary>
        public float PitchLimitDegrees { get { return pitchLimitDegrees; } }

        /// <summary>Mirror of the Core surface speed factor, shown in the inspector.</summary>
        public float SpeedFactor { get { return speedFactor; } }

        /// <summary>The scene camera on this object, used by the tile layer to draw its patches.</summary>
        public Camera ViewCamera
        {
            get
            {
                if (viewCamera == null)
                {
                    viewCamera = GetComponent<Camera>();
                }

                return viewCamera;
            }
        }

        /// <summary>
        /// Starts tile-space control at a landing. <paramref name="landingRender"/> is the landing
        /// point in render space, <paramref name="surfaceFrame"/> is the surface frame in world axes,
        /// and <paramref name="localPosition"/> is the player place in that frame.
        /// </summary>
        public void Begin(
            Vector3 landingRender,
            Quaternion surfaceFrame,
            Vector3 localPosition,
            Quaternion rotation)
        {
            this.landingRender = landingRender;
            this.surfaceFrame = surfaceFrame;
            this.localPosition = localPosition;
            this.rotation = rotation;
            requestedHeight = localPosition.y;
            active = true;

            if (flycam == null)
            {
                flycam = FindFirstObjectByType<FlycamInput>();
            }

            if (flycam != null)
            {
                // Space and Ctrl add no vertical motion in tile space: height changes only by
                // pitching and flying forward or back.
                flycam.VerticalKeysEnabled = false;
            }

            Place();
        }

        /// <summary>
        /// Advances the tile-space player from the shared flycam input, clamps the height to the
        /// Core band, and places the transform. The driver does not move the player in planet space.
        /// </summary>
        public void Tick(float deltaTime)
        {
            if (!active)
            {
                return;
            }

            if (flycam == null)
            {
                flycam = FindFirstObjectByType<FlycamInput>();
            }

            if (flycam != null)
            {
                Vector3 move = flycam.MoveDirection;
                if (move.sqrMagnitude > 0f && flycam.SpeedUnitsPerSecond > 0f)
                {
                    // The flycam gives the move in world space; the flat tile space uses the
                    // surface frame (world up, yaw only), so re-express the move there.
                    Vector3 localDirection = Quaternion.Inverse(surfaceFrame) * move;
                    localPosition += localDirection * (flycam.SpeedUnitsPerSecond * deltaTime);
                }

                rotation = flycam.Rotation;
            }

            requestedHeight = localPosition.y;
            float height = (float)PlanetOrbit.ClampHeight(requestedHeight);
            if (height != localPosition.y)
            {
                localPosition.y = height;
            }

            Place();
        }

        /// <summary>
        /// Places the tile camera at a pose the entry already clamped (the surface state keeps the
        /// main camera as the player and hands its pose here).
        /// </summary>
        public void Follow(Vector3 localPosition, Quaternion rotation)
        {
            this.localPosition = localPosition;
            this.rotation = rotation;
            requestedHeight = localPosition.y;
            active = true;
            Place();
        }

        /// <summary>Ends tile-space control and gives Space and Ctrl back to the flycam.</summary>
        public void End()
        {
            active = false;

            if (flycam != null)
            {
                flycam.VerticalKeysEnabled = true;
            }
        }

        private void Place()
        {
            transform.SetPositionAndRotation(landingRender + surfaceFrame * localPosition, rotation);
        }
    }
}
