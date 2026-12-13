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
    }
}
