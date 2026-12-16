namespace MySky2.Core.Systems
{
    /// <summary>
    /// Every number the solar-system entry uses, in one place (spec §11). Nothing here is tunable at
    /// runtime in this pass: the rig's inspector already has enough knobs and these are the values the
    /// tests assert.
    ///
    /// <para>
    /// Units are stated in each name. Galaxy units are the ones the streamer and the HUD use; system
    /// units are 1/1000 of a galaxy unit (spec §5.1).
    /// </para>
    /// </summary>
    public static class SolarSystemConstants
    {
        /// <summary>Frame scale of the star-anchored system: 1 galaxy unit = 1,000 system units.</summary>
        public const double StarSystemUnitsPerGalaxyUnit = 1000.0;

        /// <summary>Galaxy units. The well arms entry here; the craft is 25,000 system units out.</summary>
        public const double EntryDistanceGalaxy = 25.0;

        /// <summary>System units. Exactly <see cref="EntryDistanceGalaxy"/> through the 1,000:1 frame.</summary>
        public const double EntryDistanceSystem = EntryDistanceGalaxy * StarSystemUnitsPerGalaxyUnit;

        /// <summary>System units. Where the glide parks the craft: 30% of screen height for the star.</summary>
        public const double StandoffSystem = 20000.0;

        /// <summary>Degrees half-angle of the facing cone that arms entry (D15).</summary>
        public const double EntryConeDegrees = 30.0;

        /// <summary>Seconds. Fixed, position-interpolated; the glide is not velocity-integrated.</summary>
        public const double GlideDuration = 2.5;

        /// <summary>System units per second averaged over the glide (5,000 units in 2.5 s).</summary>
        public const double GlideAverageSpeed = (EntryDistanceSystem - StandoffSystem) / GlideDuration;

        /// <summary>System units. Placeholder; deliberately independent of <c>StarData.Radius</c>.</summary>
        public const double StarVisualRadius = 3500.0;

        /// <summary>Target fraction of viewport height the star covers at the standoff.</summary>
        public const double StarTargetScreenFraction = 0.30;

        public const int PlanetCountMin = 3;
        public const int PlanetCountMax = 5;

        /// <summary>System units. The innermost orbit; one step is about 10 s at base system speed.</summary>
        public const double OrbitRadiusFirst = 100000.0;

        public const double OrbitRadiusStep = 100000.0;

        /// <summary>System units. The outermost orbit is compressed so it stays inside the exit radius.</summary>
        public const double OrbitRadiusMax = 450000.0;

        public const double PlanetRadiusMin = 1200.0;
        public const double PlanetRadiusMax = 4000.0;

        /// <summary>
        /// Radii of drawn size. Inside this many body radii the body is drawn at its true size; farther
        /// out it shrinks with the distance (spec §6.5).
        /// </summary>
        public const double BodyNearRadii = 8.0;

        /// <summary>
        /// Least drawn size of a distant body, as a fraction of its true radius: 0.4. Ten times smaller
        /// than the old 4x enlargement, so a body across the system stays a point, not a ball.
        /// </summary>
        public const double BodyFarVisualScale = 0.4;

        public const int MoonCountMin = 0;
        public const int MoonCountMax = 2;

        /// <summary>System units. A moon's orbit is this many planet radii out, at the least.</summary>
        public const double MoonOrbitMinRadii = 4.0;

        /// <summary>System units. A moon's orbit is this many planet radii out, at the most.</summary>
        public const double MoonOrbitMaxRadii = 10.0;

        /// <summary>Moon radius as a fraction of its planet's radius, at the least.</summary>
        public const double MoonRadiusMinFraction = 0.04;

        /// <summary>Moon radius as a fraction of its planet's radius, at the most.</summary>
        public const double MoonRadiusMaxFraction = 0.14;

        /// <summary>
        /// Radii of drawn size for a moon. Larger than the planet's 8, so a moon only stops looking
        /// small when the craft is close to the moon itself.
        /// </summary>
        public const double MoonNearRadii = 16.0;

        /// <summary>
        /// Least drawn size of a distant moon, as a fraction of its true radius: 0.2. Half the planet's
        /// 0.4, so far away a moon is drawn at half its true fraction of the planet and reads as a
        /// moon, not as a planet.
        /// </summary>
        public const double MoonFarVisualScale = 0.2;

        /// <summary>
        /// The brake starts this many near radii out. Closer than before, so the craft slows only
        /// when it is near the body. The same multiple for a planet and a moon keeps the brake
        /// close, where the body is already growing toward true size.
        /// </summary>
        public const double BodyBrakeMultiple = 1.2;

        /// <summary>
        /// Radii of the speed limit for a planet: it slows from 9.6 radii (8 x 1.2).
        /// </summary>
        public const double BodyBrakeRadii = BodyNearRadii * BodyBrakeMultiple;

        /// <summary>
        /// Radii of the speed limit for a moon: it slows from 19.2 moon radii (16 x 1.2). In system
        /// units that is closer than the planet's brake, because a moon is much smaller.
        /// </summary>
        public const double MoonBrakeRadii = MoonNearRadii * BodyBrakeMultiple;

        /// <summary>
        /// Bodies. The craft is held at this many planet radii: the orbit band, where the speed
        /// fraction is at its floor and a later step can take the craft to the surface (spec §8.1).
        /// </summary>
        public const double BodyOrbitRadii = 2.0;

        /// <summary>
        /// Radii. The moon's orbit band: 3 moon radii, so in system units a moon is held much closer
        /// than a planet is.
        /// </summary>
        public const double MoonOrbitRadii = 3.0;

        /// <summary>
        /// Fraction of the wheel's speed the craft keeps at the orbit band. It never drops to zero,
        /// so the craft still moves and can reach the surface in a later step.
        /// </summary>
        public const double BodyOrbitSpeedFraction = 0.1;

        /// <summary>
        /// Icosphere subdivision level of an Earth-like planet when the craft enters the system:
        /// 2,562 vertices and 5,120 faces. Every level re-samples the same geography function.
        /// </summary>
        public const int PlanetMeshLevel = 4;

        /// <summary>
        /// Icosphere level built when the craft comes close: 10,242 vertices and 20,480 faces. It is
        /// built once per planet, on approach, and is the level the coastline is actually seen at.
        /// </summary>
        public const int PlanetCloseMeshLevel = 5;

        /// <summary>
        /// Planet radii. The finer mesh is built when the craft is inside this distance, so the
        /// entry cost is paid once per planet and only where it can be seen.
        /// </summary>
        public const double PlanetCloseMeshRadii = 6.0;

        public const int PlanetMeridians = 12;
        public const int PlanetParallels = 6;

        /// <summary>System units. Exit ellipsoid semi-axis in the system plane (D17).</summary>
        public const double ExitRadiusXZ = 500000.0;

        /// <summary>System units. Exit ellipsoid semi-axis vertically: 10x shorter, so climbing out is quick.</summary>
        public const double ExitRadiusY = 50000.0;

        /// <summary>
        /// System units. The craft is held this far from the star: 1.1x the visual radius, so it never
        /// enters the mesh. There is no collision system; this is the one clamp (spec §7.4).
        /// </summary>
        public const double MinStarDistance = 3850.0;

        /// <summary>Feel multiplier: one tenth of the frame-consistent speed.</summary>
        public const double SystemSpeedFactor = 0.1;

        /// <summary>
        /// System units per second per wheel unit: 1,000 system units per galaxy unit times the feel
        /// multiplier, so wheel 100 is 10,000 u/s in a system (spec §8).
        /// </summary>
        public const double SystemSpeedPerWheelUnit = StarSystemUnitsPerGalaxyUnit * SystemSpeedFactor;

        /// <summary>Galaxy units. The star proxy is visible inside this distance (spec §9.3).</summary>
        public const double ProxyVisibleGalaxy = 600.0;

        /// <summary>Render units. Radius of the frozen close-star cloud (spec §9.4).</summary>
        public const double BackdropRadius = 4000.0;

        /// <summary>Galaxy units of one system unit, for display.</summary>
        public const double GalaxyUnitsPerSystemUnit = 1.0 / StarSystemUnitsPerGalaxyUnit;

        // --- Landing (spec: landing-spec.md) -------------------------------------------------

        /// <summary>
        /// Body radii. The bottom of the planet-space height band: the surface at eye height. It is
        /// the same as <see cref="BodyMinStandoffRadii"/>.
        /// </summary>
        public const double SurfaceEnterRadii = 1.02;

        /// <summary>
        /// Body radii. The craft leaves the surface space outside this distance.
        /// </summary>
        public const double SurfaceExitRadii = 1.05;

        /// <summary>
        /// Body radii. The craft enters and leaves planet space at this distance. It is the same as
        /// <see cref="SurfaceExitRadii"/>, so the top of the height band is the atmosphere edge.
        /// The band is narrow (1.02–1.05 radii), so the main camera stays close to the body.
        /// </summary>
        public const double PlanetSpaceEnterRadii = 1.05;

        /// <summary>Surface units per system unit. One surface unit is one system unit.</summary>
        public const double SurfaceUnitsPerSystemUnit = 1.0;

        /// <summary>
        /// Render units per galaxy unit in the surface space: 1,000, so a 3,000-unit planet is
        /// 3,000 render units and a feature 100 units tall is visible at eye height.
        /// </summary>
        public const double SurfaceUnitsPerGalaxyUnit = StarSystemUnitsPerGalaxyUnit * SurfaceUnitsPerSystemUnit;

        /// <summary>Surface units. Side of one tile patch in the 3x3 window.</summary>
        public const double SurfacePatchSize = 500.0;

        /// <summary>Kilometres. Side of one tile (one patch) on the body.</summary>
        public const double SurfaceTileSizeKm = 5.0;

        /// <summary>Surface units per kilometre: a 500-unit tile is 5 km, so 1 unit is 10 m.</summary>
        public const double SurfaceUnitsPerKm = SurfacePatchSize / SurfaceTileSizeKm;

        /// <summary>Kilometres. Physical radius of every planet. A moon is smaller by its radius fraction.</summary>
        public const double PlanetRadiusKm = 6000.0;

        /// <summary>Surface units. Bottom of the planet-space height band: on the tile plane at 1.02 radii.</summary>
        public const double PlanetSpaceHeightMin = 100.0;

        /// <summary>
        /// Surface units. Top of the planet-space height band: at 1.05 radii, where the craft leaves.
        /// The tile camera flies 100–2000 units above the tile plane, so it sits far from the tiles.
        /// </summary>
        public const double PlanetSpaceHeightMax = 2000.0;


        /// <summary>Patches per row of the window: 3, so the player is always over the centre patch.</summary>
        public const int SurfaceWindowPatches = 3;

        /// <summary>Surface units. Side of one feature cell; one shape per land cell.</summary>
        public const double SurfaceCellSize = 50.0;

        /// <summary>Surface units. Height of the shortest surface feature.</summary>
        public const double SurfaceFeatureMinHeight = 5.0;

        /// <summary>Surface units. Height of the tallest surface feature.</summary>
        public const double SurfaceFeatureMaxHeight = 40.0;

        /// <summary>Surface units. Width of the narrowest surface feature.</summary>
        public const double SurfaceFeatureMinWidth = 10.0;

        /// <summary>Surface units. Width of the widest surface feature.</summary>
        public const double SurfaceFeatureMaxWidth = 30.0;

        /// <summary>
        /// Surface units. Height the craft holds above the flat ground plane in the surface space.
        /// The plane is what the tiles are drawn on, so this is the height the eye sees.
        /// </summary>
        public const double SurfaceEyeHeight = 100.0;

        /// <summary>Surface units. Far clip of the surface camera: the 1,500-unit window plus margin.</summary>
        public const double SurfaceCameraFarClip = 2000.0;

        /// <summary>
        /// Surface units per second per wheel unit. One wheel unit is one surface unit per second,
        /// so wheel 100 is 100 units/s, i.e. about one patch every 5 seconds.
        /// </summary>
        public const double SurfaceSpeedPerWheelUnit = 1.0;

        /// <summary>Body radii. The least distance from a body centre the clamp allows.</summary>
        public const double BodyMinStandoffRadii = 1.02;

        /// <summary>
        /// System units. Floor of the standoff, so a small moon still keeps the near clip clear of
        /// its surface.
        /// </summary>
        public const double BodyMinStandoffSystemUnits = 400.0;
    }
}
