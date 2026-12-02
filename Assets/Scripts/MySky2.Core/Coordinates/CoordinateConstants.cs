namespace MySky2.Core.Coordinates
{
    /// <summary>
    /// The scale constants every coordinate computation shares (§5). Values are compile-time
    /// constants so later stages can use them in attribute arguments, array bounds and case labels.
    /// </summary>
    public static class CoordinateConstants
    {
        /// <summary>Units per sector edge.</summary>
        public const int SectorSize = 1000;

        /// <summary>Candidate star cells per sector axis (10 x 10 x 10).</summary>
        public const int CellsPerSectorAxis = 10;

        /// <summary>SectorSize / CellsPerSectorAxis.</summary>
        public const double CellSize = 100.0;

        /// <summary>Spherical view distance, in units.</summary>
        public const double ViewDistance = 5000.0;

        /// <summary>
        /// Sector radius of the streamed neighbourhood: 11 x 11 x 11 = 1331 sectors.
        /// Cannot be derived in code (a const cannot call a method, and MySky2.Core has
        /// noEngineReferences, so Mathf is unavailable); test 37 enforces the derivation instead.
        /// </summary>
        public const int SectorRadius = 5;

        /// <summary>Star offset inset inside its cell, as a fraction of the cell edge.</summary>
        public const double CellInsetFraction = 0.10;

        /// <summary>Generate at 1.05x view distance to stop boundary churn.</summary>
        public const double PopulationMargin = 1.05;

        /// <summary>Default galaxy seed.</summary>
        public const ulong DefaultGalaxySeed = 0x5EED_5EED_5EED_5EEDUL;
    }
}
