using MySky2.Core.Coordinates;

namespace MySky2.Core.Systems
{
    /// <summary>
    /// The surface rules around a body (spec: landing-spec.md §6). Pure maths: the camera does the
    /// rendering, this holds the normal and the plane floor.
    /// </summary>
    public static class BodyGravity
    {
        /// <summary>The up axis at a point: straight away from the body's centre.</summary>
        public static Vec3d SurfaceNormal(in Vec3d bodyCentre, in Vec3d position)
        {
            return (position - bodyCentre).Normalized;
        }

        /// <summary>
        /// The flat-plane clamp of the surface space: the craft never goes below
        /// <see cref="SolarSystemConstants.SurfaceEyeHeight"/> above the ground. The plane is what
        /// the tiles are drawn on, so this is what stops a crash.
        /// </summary>
        public static double ClampToEyeHeight(double height)
        {
            return height < SolarSystemConstants.SurfaceEyeHeight
                ? SolarSystemConstants.SurfaceEyeHeight
                : height;
        }
    }
}
