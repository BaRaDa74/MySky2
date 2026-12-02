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
