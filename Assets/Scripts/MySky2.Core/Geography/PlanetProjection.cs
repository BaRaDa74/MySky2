using System;
using MySky2.Core.Coordinates;

namespace MySky2.Core.Geography
{
    /// <summary>
    /// Azimuthal equidistant projection around one point on the sphere (spec:
    /// planet-geography-spec.md §7). The local plane is in radians: the distance from the centre
    /// equals the angular distance, and the direction equals the compass direction. That keeps a
    /// coastline's shape close to the sphere near the landing point, which a flat map does not.
    ///
    /// <para>
    /// Both directions are exact inverses. The same function that builds the sphere mesh therefore
    /// samples the landing plane, so the coastline is continuous across the two.
    /// </para>
    /// </summary>
    public static class PlanetProjection
    {
        /// <summary>
        /// Tangent basis at <paramref name="centre"/>: <paramref name="east"/> and
        /// <paramref name="north"/> are unit, perpendicular to the centre and to each other. A
        /// near-polar centre uses +X as the helper axis, so the basis is never degenerate.
        /// </summary>
        public static void Basis(in Vec3d centre, out Vec3d east, out Vec3d north)
        {
            Vec3d helper = Math.Abs(centre.Y) > 0.9 ? new Vec3d(1.0, 0.0, 0.0) : new Vec3d(0.0, 1.0, 0.0);

            east = Cross(helper, centre).Normalized;
            if (east.SqrLength == 0.0)
            {
                // The centre is parallel to both helpers; any tangent will do.
                east = Cross(new Vec3d(0.0, 0.0, 1.0), centre).Normalized;
            }

            north = Cross(centre, east).Normalized;
        }

        /// <summary>
        /// Sphere direction to the local plane, in radians. The centre maps to (0, 0); the sphere is
        /// assumed to be unit, so a non-unit input is shortened.
        /// </summary>
        public static void ToLocal(in Vec3d centre, in Vec3d direction, out double x, out double y)
        {
            Vec3d d = direction.Normalized;
            double dot = Clamp(Dot(centre, d), -1.0, 1.0);
            double angle = Math.Acos(dot);

            Vec3d tangent = d - centre * dot;
            if (tangent.SqrLength < 1e-24 || angle < 1e-12)
            {
                x = 0.0;
                y = 0.0;
                return;
            }

            tangent = tangent.Normalized;
            Basis(centre, out Vec3d east, out Vec3d north);

            x = angle * Dot(tangent, east);
            y = angle * Dot(tangent, north);
        }

        /// <summary>The inverse of <see cref="ToLocal"/>: a point in the local plane to a unit direction.</summary>
        public static void FromLocal(in Vec3d centre, double x, double y, out Vec3d direction)
        {
            double radius = Math.Sqrt(x * x + y * y);
            if (!(radius > 1e-12))
            {
                direction = centre;
                return;
            }

            Basis(centre, out Vec3d east, out Vec3d north);

            double sin = Math.Sin(radius);
            double cos = Math.Cos(radius);

            Vec3d offset = east * (x / radius) + north * (y / radius);
            direction = (centre * cos + offset * sin).Normalized;
        }

        private static Vec3d Cross(in Vec3d a, in Vec3d b)
        {
            return new Vec3d(
                a.Y * b.Z - a.Z * b.Y,
                a.Z * b.X - a.X * b.Z,
                a.X * b.Y - a.Y * b.X);
        }

        private static double Dot(in Vec3d a, in Vec3d b)
        {
            return a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        }

        private static double Clamp(double value, double min, double max)
        {
            if (value < min)
            {
                return min;
            }

            return value > max ? max : value;
        }
    }
}
