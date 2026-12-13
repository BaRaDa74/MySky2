using MySky2.Core.Coordinates;

namespace MySky2.Core.Geography
{
    /// <summary>
    /// The split sphere geometry for one planet (spec: planet-geography-spec.md §6). Land and sea
    /// are separate triangle sets, but they share every coastline vertex, so the two surfaces meet
    /// exactly at the coast and never crack.
    ///
    /// <para>
    /// Positions are unit directions. The renderer multiplies them by the planet's drawn radius.
    /// </para>
    /// </summary>
    public sealed class PlanetSurfaceMesh
    {
        public PlanetSurfaceMesh(
            Vec3d[] vertices,
            int[] landTriangles,
            int[] seaTriangles,
            int[] coastlineSegments,
            double seaLevel)
        {
            Vertices = vertices;
            LandTriangles = landTriangles;
            SeaTriangles = seaTriangles;
            CoastlineSegments = coastlineSegments;
            SeaLevel = seaLevel;
        }

        /// <summary>Unit directions. Land and sea index the same array.</summary>
        public Vec3d[] Vertices { get; }

        /// <summary>Land triangles, three indices each, wound anticlockwise seen from outside.</summary>
        public int[] LandTriangles { get; }

        /// <summary>Sea triangles, wound the same way.</summary>
        public int[] SeaTriangles { get; }

        /// <summary>Pairs of vertex indices; each pair is one coastline edge, in radians of arc.</summary>
        public int[] CoastlineSegments { get; }

        /// <summary>The threshold the mesh was cut at; a vertex exactly on the coast has this field value.</summary>
        public double SeaLevel { get; }
    }
}
