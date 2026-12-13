using MySky2.Core.Coordinates;

namespace MySky2.Core.Geography
{
    /// <summary>
    /// The geography around a landing point, in a flat local plane (spec: planet-geography-spec.md
    /// §7). It only projects a local point back onto the sphere and calls
    /// <see cref="PlanetGeography.Field"/>, so the landing view and the globe cannot disagree.
    ///
    /// <para>
    /// This is maths only: it holds no Unity object, no mesh and no terrain. A later landing scene
    /// reads <see cref="IsLandAt"/> and <see cref="DirectionAt"/> at the resolution it needs.
    /// </para>
    /// </summary>
    public sealed class PlanetLocalSurface
    {
        private static readonly Vec3d FallbackDirection = new Vec3d(0.0, 0.0, 1.0);

        private readonly PlanetGeography geography;

        public PlanetLocalSurface(
            PlanetGeography geography,
            in Vec3d landingDirection,
            double radiusRadians)
        {
            this.geography = geography;
            LandingDirection = landingDirection.Normalized;
            RadiusRadians = radiusRadians > 0.0 ? radiusRadians : 0.0;
        }

        /// <summary>Unit direction of the landing point.</summary>
        public Vec3d LandingDirection { get; }

        /// <summary>Radians. Radius of the local area that stays inside the projection's useful range.</summary>
        public double RadiusRadians { get; }

        /// <summary>True when this local surface has a geography to sample.</summary>
        public bool IsValid
        {
            get { return geography != null && LandingDirection.SqrLength > 0.0; }
        }

        /// <summary>The sphere direction under local plane point (<paramref name="x"/>, <paramref name="y"/>), in radians.</summary>
        public Vec3d DirectionAt(double x, double y)
        {
            Vec3d centre = LandingDirection.SqrLength > 0.0 ? LandingDirection : FallbackDirection;
            PlanetProjection.FromLocal(centre, x, y, out Vec3d direction);
            return direction;
        }

        /// <summary>True when the local point is land. The same function draws the globe.</summary>
        public bool IsLandAt(double x, double y)
        {
            if (!IsValid)
            {
                return false;
            }

            return geography.IsLand(DirectionAt(x, y));
        }

        /// <summary>The continent field at the local point, for shading or for a later terrain step.</summary>
        public double FieldAt(double x, double y)
        {
            if (!IsValid)
            {
                return 0.0;
            }

            return geography.Field(DirectionAt(x, y));
        }
    }
}
