namespace MySky2.Core.Systems
{
    /// <summary>
    /// The kind of surface a planet draws. The type is chosen from its own hash channel, so a
    /// change to this rule never changes a planet's geography seed or its landmasses.
    /// </summary>
    public enum PlanetSurface
    {
        /// <summary>One flat two-tone solid, the colour of the planet index.</summary>
        Barren = 0,

        /// <summary>Procedural land and sea from <see cref="Geography.PlanetGeography"/>.</summary>
        EarthLike = 1,
    }
}
