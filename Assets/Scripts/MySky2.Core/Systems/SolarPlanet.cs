using System.Collections.Generic;
using System.Collections.ObjectModel;
using MySky2.Core.Coordinates;

namespace MySky2.Core.Systems
{
    /// <summary>
    /// One planet of a star system, in system units (spec §6.3). Pure data: the layout is computed
    /// once per visit and nothing here changes with time.
    /// </summary>
    public readonly struct SolarPlanet
    {
        private static readonly ReadOnlyCollection<SolarMoon> NoMoons =
            new ReadOnlyCollection<SolarMoon>(System.Array.Empty<SolarMoon>());

        /// <summary>0-based position in <see cref="SolarSystemLayout.Planets"/>; also selects the colour.</summary>
        public readonly int Index;

        /// <summary>System units from the star, in the system's XZ plane.</summary>
        public readonly double OrbitRadius;

        /// <summary>Radians around the orbit, measured from +X towards +Z.</summary>
        public readonly double PhaseAngle;

        /// <summary>System units. Always `(r cos phi, 0, r sin phi)`: the system is planar.</summary>
        public readonly Vec3d Position;

        /// <summary>System units. 1,200–4,000; the drawn body is scaled by this.</summary>
        public readonly double Radius;

        /// <summary>
        /// The seed of this planet's land and sea. It comes from the system seed, a fixed geography
        /// channel and the planet index, so it is fixed by the star and the planet's identity. It
        /// does not depend on <see cref="Surface"/>, on the colour or on the array order, so changing
        /// the surface rule never moves a coastline.
        /// </summary>
        public readonly ulong GeographySeed;

        /// <summary>The surface the renderer draws; see <see cref="PlanetSurface"/>.</summary>
        public readonly PlanetSurface Surface;

        private readonly ReadOnlyCollection<SolarMoon> moons;

        public SolarPlanet(
            int index,
            double orbitRadius,
            double phaseAngle,
            in Vec3d position,
            double radius,
            ulong geographySeed,
            PlanetSurface surface,
            SolarMoon[] moons)
        {
            Index = index;
            OrbitRadius = orbitRadius;
            PhaseAngle = phaseAngle;
            Position = position;
            Radius = radius;
            GeographySeed = geographySeed;
            Surface = surface;
            this.moons = moons == null || moons.Length == 0
                ? NoMoons
                : new ReadOnlyCollection<SolarMoon>(moons);
        }

        /// <summary>0–2 moons, ordered by index; empty when the planet has none.</summary>
        public IReadOnlyList<SolarMoon> Moons
        {
            get { return moons ?? NoMoons; }
        }
    }
}
