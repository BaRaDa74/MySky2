using MySky2.Core.Coordinates;

namespace MySky2.Core.Systems
{
    /// <summary>
    /// One moon of a planet, in system units (spec §6.4). Pure data: the layout is computed once per
    /// visit and nothing here changes with time, like <see cref="SolarPlanet"/>.
    ///
    /// <para>
    /// <see cref="Offset"/> is measured from its planet's centre, not from the star, and it is the
    /// true offset. The renderer draws the offset at the planet's own scale factor so the moon stays
    /// outside the grown planet; the star never sees a child transform.
    /// </para>
    /// </summary>
    public readonly struct SolarMoon
    {
        /// <summary>0-based position in <see cref="SolarPlanet.Moons"/> within its planet.</summary>
        public readonly int Index;

        /// <summary>System units from the planet's centre, in the system's XZ plane.</summary>
        public readonly double OrbitRadius;

        /// <summary>Radians around the orbit, measured from +X towards +Z.</summary>
        public readonly double PhaseAngle;

        /// <summary>System units from the planet's centre. Always `(r cos phi, 0, r sin phi)`.</summary>
        public readonly Vec3d Offset;

        /// <summary>System units. 0.12–0.30 of the planet's radius; the wireframe globe is scaled by this.</summary>
        public readonly double Radius;

        public SolarMoon(
            int index,
            double orbitRadius,
            double phaseAngle,
            in Vec3d offset,
            double radius)
        {
            Index = index;
            OrbitRadius = orbitRadius;
            PhaseAngle = phaseAngle;
            Offset = offset;
            Radius = radius;
        }
    }
}
