using System;
using MySky2.Core.Coordinates;

namespace MySky2.Core.Systems
{
    /// <summary>
    /// The link between the flat tile camera and the planet-bound main camera
    /// (spec: landing-spec.md §6). Pure maths: no camera, no scene.
    ///
    /// <para>
    /// The tile camera moves over a flat grid of 5 km tiles. Its plane offset from the landing point
    /// becomes an arc on the body: the angle is the offset in kilometres over the body's radius in
    /// kilometres. One tile on a 6,000 km planet is 0.000833 rad. Its height above the tile plane
    /// becomes the distance from the body centre: height 100 is 1.02 radii, height 2000 is 1.05
    /// radii, linear between.
    /// </para>
    /// </summary>
    public static class PlanetOrbit
    {
        /// <summary>
        /// Distance from the body centre in body radii for a tile camera height. The height is
        /// clamped to the planet-space band first.
        /// </summary>
        public static double DistanceRadii(double height)
        {
            double t = BandFraction(height);
            return SolarSystemConstants.SurfaceEnterRadii +
                   t * (SolarSystemConstants.PlanetSpaceEnterRadii - SolarSystemConstants.SurfaceEnterRadii);
        }

        /// <summary>The inverse of <see cref="DistanceRadii"/>, clamped to the band.</summary>
        public static double Height(double distanceRadii)
        {
            double low = SolarSystemConstants.SurfaceEnterRadii;
            double high = SolarSystemConstants.PlanetSpaceEnterRadii;
            double span = high - low;
            double t = span > 0.0 ? (distanceRadii - low) / span : 0.0;

            return SolarSystemConstants.PlanetSpaceHeightMin +
                   Clamp01(t) * (SolarSystemConstants.PlanetSpaceHeightMax - SolarSystemConstants.PlanetSpaceHeightMin);
        }

        /// <summary>The height clamped to the planet-space band.</summary>
        public static double ClampHeight(double height)
        {
            if (!(height > SolarSystemConstants.PlanetSpaceHeightMin))
            {
                return SolarSystemConstants.PlanetSpaceHeightMin;
            }

            return height > SolarSystemConstants.PlanetSpaceHeightMax
                ? SolarSystemConstants.PlanetSpaceHeightMax
                : height;
        }

        /// <summary>
        /// Radians of orbit for a tile plane offset, in surface units. The offset is turned into
        /// kilometres and divided by the body's radius in kilometres.
        /// </summary>
        public static double AngleRadians(double offsetUnits, double radiusKm)
        {
            if (!(radiusKm > 0.0) || offsetUnits == 0.0)
            {
                return 0.0;
            }

            return (offsetUnits / SolarSystemConstants.SurfaceUnitsPerKm) / radiusKm;
        }

        /// <summary>
        /// The main camera place for a tile camera at plane point (<paramref name="planeX"/> east,
        /// <paramref name="planeY"/> north) and <paramref name="height"/> above the tile plane. The
        /// position is an offset from the body centre; add the centre to get the system point.
        /// </summary>
        public static PlanetOrbitPlace Place(
            in Vec3d landingNormal,
            in Vec3d landingEast,
            in Vec3d landingNorth,
            double planeX,
            double planeY,
            double height,
            double bodyRadiusUnits,
            double bodyRadiusKm)
        {
            Vec3d up = landingNormal.Normalized;
            if (up.SqrLength == 0.0)
            {
                up = new Vec3d(0.0, 1.0, 0.0);
            }

            Vec3d east = landingEast;
            Vec3d north = landingNorth;
            Vec3d normal = up;

            double distance = Math.Sqrt(planeX * planeX + planeY * planeY);
            double angle = AngleRadians(distance, bodyRadiusKm);

            if (distance > 1e-12 && angle > 0.0)
            {
                // The great circle in the offset direction: rotate the normal and the tangent frame
                // about axis = normal x direction. Rotating the whole frame is parallel transport,
                // so the heading stays the same over the ground as the camera orbits.
                Vec3d direction = (east * planeX + north * planeY).Normalized;
                Vec3d axis = Cross(up, direction);
                normal = (up * Math.Cos(angle) + direction * Math.Sin(angle)).Normalized;
                east = Rotate(east, axis, angle);
                north = Rotate(north, axis, angle);
            }

            double radii = DistanceRadii(ClampHeight(height));
            Vec3d position = normal * (bodyRadiusUnits * radii);

            return new PlanetOrbitPlace(position, normal, east, north);
        }

        private static double BandFraction(double height)
        {
            double span = SolarSystemConstants.PlanetSpaceHeightMax - SolarSystemConstants.PlanetSpaceHeightMin;
            double t = span > 0.0 ? (height - SolarSystemConstants.PlanetSpaceHeightMin) / span : 0.0;
            return Clamp01(t);
        }

        private static double Clamp01(double value)
        {
            if (!(value > 0.0))
            {
                return 0.0;
            }

            return value > 1.0 ? 1.0 : value;
        }

        private static Vec3d Rotate(in Vec3d value, in Vec3d axis, double angle)
        {
            double cos = Math.Cos(angle);
            double sin = Math.Sin(angle);
            return (value * cos + Cross(axis, value) * sin + axis * (Dot(axis, value) * (1.0 - cos))).Normalized;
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
    }
}
