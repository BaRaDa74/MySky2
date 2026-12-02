using MySky2.Core.Coordinates;

namespace MySky2.Core.Frames
{
    /// <summary>One prototype planet, in star-system units (§10.1). Purely deterministic data.</summary>
    public readonly struct TestPlanet
    {
        public readonly int Index;
        public readonly double OrbitRadiusInSystem;
        public readonly Vec3d PositionInSystem;
        public readonly double RadiusInSystem;

        public TestPlanet(
            int index,
            double orbitRadiusInSystem,
            in Vec3d positionInSystem,
            double radiusInSystem)
        {
            Index = index;
            OrbitRadiusInSystem = orbitRadiusInSystem;
            PositionInSystem = positionInSystem;
            RadiusInSystem = radiusInSystem;
        }
    }
}
