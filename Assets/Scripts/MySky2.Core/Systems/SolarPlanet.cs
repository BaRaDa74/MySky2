using MySky2.Core.Coordinates;

namespace MySky2.Core.Systems
{
    /// <summary>
    /// One planet of a star system, in system units (spec §6.3). Pure data: the layout is computed
    /// once per visit and nothing here changes with time.
    /// </summary>
    public readonly struct SolarPlanet
    {
        /// <summary>0-based position in <see cref="SolarSystemLayout.Planets"/>; also selects the colour.</summary>
        public readonly int Index;

        /// <summary>System units from the star, in the system's XZ plane.</summary>
        public readonly double OrbitRadius;

        /// <summary>Radians around the orbit, measured from +X towards +Z.</summary>
        public readonly double PhaseAngle;

        /// <summary>System units. Always `(r cos phi, 0, r sin phi)`: the system is planar.</summary>
        public readonly Vec3d Position;

        /// <summary>System units. 1,200–4,000; the wireframe globe is scaled by this.</summary>
        public readonly double Radius;

        public SolarPlanet(
            int index,
            double orbitRadius,
            double phaseAngle,
            in Vec3d position,
            double radius)
        {
            Index = index;
            OrbitRadius = orbitRadius;
            PhaseAngle = phaseAngle;
            Position = position;
            Radius = radius;
        }
    }
}
