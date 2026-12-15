using MySky2.Core.Coordinates;

namespace MySky2.Core.Systems
{
    /// <summary>
    /// Where the planet-bound main camera sits (spec: landing-spec.md §6): its offset from the body
    /// centre, and the tangent frame at its orbit point. The frame keeps the same heading over the
    /// ground as the landing frame, so the tile camera's yaw and pitch apply unchanged.
    /// </summary>
    public readonly struct PlanetOrbitPlace
    {
        /// <summary>Offset from the body centre, in system units, along <see cref="Normal"/>.</summary>
        public readonly Vec3d Position;

        /// <summary>Unit surface normal at the orbit point.</summary>
        public readonly Vec3d Normal;

        /// <summary>Unit tangent, the parallel transport of the landing east.</summary>
        public readonly Vec3d East;

        /// <summary>Unit tangent, the parallel transport of the landing north.</summary>
        public readonly Vec3d North;

        public PlanetOrbitPlace(Vec3d position, Vec3d normal, Vec3d east, Vec3d north)
        {
            Position = position;
            Normal = normal;
            East = east;
            North = north;
        }
    }
}
