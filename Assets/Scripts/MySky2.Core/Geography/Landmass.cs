using MySky2.Core.Coordinates;

namespace MySky2.Core.Geography
{
    /// <summary>
    /// One continent or island centre (spec: planet-geography-spec.md §4). The centre is a unit
    /// direction; the shape is an ellipse on the sphere, so two centres with the same radius can
    /// still look different.
    /// </summary>
    public readonly struct Landmass
    {
        /// <summary>Unit direction of the centre.</summary>
        public readonly Vec3d Centre;

        /// <summary>Radians. Angular radius along the short axis.</summary>
        public readonly double AngularRadius;

        /// <summary>0 = round, up to 0.9 = strongly stretched. Set per landmass.</summary>
        public readonly double Elongation;

        /// <summary>Unit tangent direction of the long axis; perpendicular to <see cref="Centre"/>.</summary>
        public readonly Vec3d Axis;

        /// <summary>True for a secondary island, false for a primary landmass.</summary>
        public readonly bool IsIsland;

        public Landmass(
            in Vec3d centre,
            double angularRadius,
            double elongation,
            in Vec3d axis,
            bool isIsland)
        {
            Centre = centre;
            AngularRadius = angularRadius;
            Elongation = elongation;
            Axis = axis;
            IsIsland = isIsland;
        }
    }
}
