using MySky2.Core.Coordinates;
using MySky2.Core.Frames;
using MySky2.Core.Galaxy;
using MySky2.Core.Geography;

namespace MySky2.Core.Systems
{
    /// <summary>
    /// Builds the frame graph for one visited system (spec §5.1): galaxy → star-anchored
    /// <see cref="FrameKind.StarSystem"/> at 1,000:1 → <see cref="FrameKind.Planet"/> on planet[0].
    ///
    /// <para>
    /// A fresh graph per entry, never a mutated one: <see cref="FrameGraph"/> refuses to replace a
    /// registered frame, and the galaxy-only debug graph must survive so the rig can come back to it
    /// (§13 risk 5). Keeping the Planet frame registered is what lets the existing <c>F3</c> debug key
    /// keep working inside a system (§13 risk 7).
    /// </para>
    /// </summary>
    public static class SolarSystemFrame
    {
        /// <summary>Builds the layout and then the graph anchored on <paramref name="star"/>'s real position.</summary>
        public static FrameGraph Create(ulong galaxySeed, in StarData star, out SolarSystemLayout layout)
        {
            layout = SolarSystemLayout.Create(galaxySeed, star);
            return Build(layout, star.Position.ToAbsoluteUnits());
        }

        /// <summary>
        /// The graph for an already-built layout. The system origin is the star's absolute galaxy
        /// position, so a conversion of the craft's galaxy position puts it on the same bearing it
        /// arrived on and scales the distance by 1,000 (spec §5.3) — no teleport.
        /// </summary>
        public static FrameGraph Build(SolarSystemLayout layout, in Vec3d starAbsolute)
        {
            if (layout == null)
            {
                throw new System.ArgumentNullException(nameof(layout));
            }

            var graph = new FrameGraph();
            graph.Register(CoordinateFrame.Galaxy);
            graph.Register(new CoordinateFrame(
                FrameKind.StarSystem,
                FrameKind.Galaxy,
                starAbsolute,
                Quatd.FromYaw(layout.Yaw),
                SolarSystemConstants.StarSystemUnitsPerGalaxyUnit));

            // Only meaningful when the layout has planets; the count is always 3–5, but a caller that
            // builds a layout by hand must not get a NullReferenceException instead of a message.
            if (layout.Planets.Count == 0)
            {
                throw new System.ArgumentException("A system layout must have at least one planet.", nameof(layout));
            }

            graph.Register(new CoordinateFrame(
                FrameKind.Planet,
                FrameKind.StarSystem,
                layout.Planets[0].Position,
                Quatd.Identity,
                SolarSystemConstants.StarSystemUnitsPerGalaxyUnit));

            return graph;
        }

        /// <summary>
        /// The graph for a landing (spec: landing-spec.md §2): the system graph plus a
        /// <see cref="FrameKind.Surface"/> child of the star-anchored frame, with its origin on the
        /// ground at <paramref name="surfaceOrigin"/> and its +Y along the surface normal.
        /// </summary>
        public static FrameGraph BuildWithSurface(
            SolarSystemLayout layout,
            in Vec3d starAbsolute,
            in Vec3d surfaceOrigin,
            in Quatd surfaceRotation)
        {
            FrameGraph graph = Build(layout, starAbsolute);

            graph.Register(new CoordinateFrame(
                FrameKind.Surface,
                FrameKind.StarSystem,
                surfaceOrigin,
                surfaceRotation,
                SolarSystemConstants.SurfaceUnitsPerSystemUnit));

            return graph;
        }

        /// <summary>
        /// The rotation that stands the surface space on a body: world +Y is up, so the landing plane
        /// lies flat, and only the yaw of the landing point is kept — local +X is east and local +Z is
        /// south. It is a function of the normal alone, so the same landing point always gives the
        /// same frame.
        ///
        /// <para>
        /// The plane does not tilt with the normal on purpose. The craft sits at the eye height above
        /// world +Y, the camera yaws about world +Y, and the tile camera can follow it without any
        /// roll. The normal still decides where the plane starts and how far the craft is from the
        /// body, so the plane and the globe stay linked by coordinates only.
        /// </para>
        /// </summary>
        public static Quatd SurfaceRotation(in Vec3d normal)
        {
            Vec3d up = normal.Normalized;
            if (up.SqrLength == 0.0)
            {
                up = new Vec3d(0.0, 1.0, 0.0);
            }

            PlanetProjection.Basis(up, out Vec3d east, out _);

            // Only the compass bearing of the landing point survives: east flattened onto the plane.
            double length = System.Math.Sqrt(east.X * east.X + east.Z * east.Z);
            if (length < 1e-9)
            {
                return Quatd.Identity;
            }

            // Left-handed yaw: +X goes to (cos, 0, sin).
            return Quatd.FromYaw(System.Math.Atan2(east.Z / length, east.X / length));
        }
    }
}
