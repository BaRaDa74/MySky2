using MySky2.Core.Systems;
using MySky2.Game.Rig;
using UnityEngine;

namespace MySky2.Game.SolarSystem
{
    /// <summary>
    /// The tile camera as the player object in the flat tiled space (spec: landing-spec.md §6).
    /// It owns the logical place (the unwrapped plane offset from the landing point and the height)
    /// and facing in tile space, reads the shared <see cref="FlycamInput"/> on the main camera, and
    /// puts its own transform inside the centre tile of the fixed <c>Tile Space</c> rig.
    /// World up is Unity world up and forward is its own local forward, so it never rolls.
    ///
    /// <para>
    /// The rig never moves. The camera stays over tile4: its local place is the logical offset
    /// wrapped into the tile square, so when it crosses a tile4 edge it snaps to the opposite edge.
    /// The tiles and the orbit camera read the logical offset, so the camera move looks continuous.
    /// </para>
    ///
    /// <para>
    /// It holds no frames, doors or orbit: <see cref="SystemEntryController"/> keeps those, asks
    /// this component for the logical place and facing, and places the main camera from them.
    /// </para>
    /// </summary>
    public sealed class TileCameraController : MonoBehaviour
    {
        private const string TileSpaceName = "Tile space";

        [Header("Tile space rig")]
        [Tooltip(
            "The fixed Tile space object. Its origin is the centre of tile4, the tile the camera " +
            "stays over. When empty, the parent object is used.")]
        [SerializeField] private Transform tileSpace;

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

        // The player's unwrapped place on the planet plane: +X is east, +Y is the height, +Z is
        // south. It starts at the landing point and drives the orbit camera and the tile content.
        private Vector3 logicalPosition;
        private Quaternion rotation = Quaternion.identity;
        private double requestedHeight;

        /// <summary>True while the tile camera is the player object in tile space.</summary>
        public bool Active { get { return active; } }

        /// <summary>
        /// The logical player place from the landing point: +X is east, +Y is the height, +Z is
        /// south. It is never wrapped, so the orbit camera moves smoothly across tile edges.
        /// </summary>
        public Vector3 LocalPosition { get { return logicalPosition; } }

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
        /// The fixed tile rig. It is the serialized object, else this object's parent, else the
        /// scene object named <c>Tile space</c>; one is created when the scene has none.
        /// </summary>
        public Transform TileSpace
        {
            get
            {
                if (tileSpace == null)
                {
                    tileSpace = transform.parent;
                }

                if (tileSpace == null)
                {
                    GameObject found = GameObject.Find(TileSpaceName);
                    if (found != null)
                    {
                        tileSpace = found.transform;
                    }
                }

                if (tileSpace == null)
                {
                    tileSpace = new GameObject(TileSpaceName).transform;
                }

                return tileSpace;
            }
        }

        /// <summary>
        /// Starts tile-space control at a landing. <paramref name="localPosition"/> is the logical
        /// player place in the surface frame, and <paramref name="rotation"/> is the world facing.
        /// The tile rig itself never moves: it only takes identity rotation and unit scale.
        /// </summary>
        public void Begin(Vector3 localPosition, Quaternion rotation)
        {
            this.logicalPosition = localPosition;
            this.rotation = rotation;
            requestedHeight = localPosition.y;
            active = true;

            Transform space = TileSpace;
            space.rotation = Quaternion.identity;
            space.localScale = Vector3.one;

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
        /// Advances the logical player place from the shared flycam input, clamps the height to the
        /// Core band, and places the transform inside tile4. The driver does not move the player in
        /// planet space.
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
                    // The tile plane is world-aligned and world-up, so the flycam's world move is
                    // the logical move too.
                    logicalPosition += move * (flycam.SpeedUnitsPerSecond * deltaTime);
                }

                rotation = flycam.Rotation;
            }

            requestedHeight = logicalPosition.y;
            float height = (float)PlanetOrbit.ClampHeight(requestedHeight);
            if (height != logicalPosition.y)
            {
                logicalPosition.y = height;
            }

            Place();
        }

        /// <summary>
        /// Places the tile camera at a pose the entry already clamped (the surface state keeps the
        /// main camera as the player and hands its pose here).
        /// </summary>
        public void Follow(Vector3 localPosition, Quaternion rotation)
        {
            this.logicalPosition = localPosition;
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
            // The camera stays over tile4: the logical offset wraps into the centred tile square, so
            // a crossing of the tile edge puts the camera on the opposite edge, one tile away.
            Vector3 local = new Vector3(
                (float)SurfaceFeatureGrid.WrapToTile(logicalPosition.x),
                logicalPosition.y,
                (float)SurfaceFeatureGrid.WrapToTile(logicalPosition.z));

            Transform space = TileSpace;
            transform.SetPositionAndRotation(space.TransformPoint(local), rotation);
        }
    }
}
