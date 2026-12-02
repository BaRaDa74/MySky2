using MySky2.Core.Coordinates;
using MySky2.Core.Frames;
using MySky2.Core.Galaxy;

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
    }
}
