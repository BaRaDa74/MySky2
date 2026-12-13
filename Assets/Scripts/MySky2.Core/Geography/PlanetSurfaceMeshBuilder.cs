using System;
using System.Collections.Generic;
using MySky2.Core.Coordinates;

namespace MySky2.Core.Geography
{
    /// <summary>
    /// Cuts an icosphere into land and sea triangles at the geography's sea level (spec:
    /// planet-geography-spec.md §6). This is marching triangles: a triangle that crosses the coast
    /// is split along the crossing line, and the new points are placed by interpolating the field
    /// value between the two ends of the edge.
    ///
    /// <para>
    /// A crossing point is computed once per undirected edge, from the lower vertex index to the
    /// higher, so both triangles that share that edge get exactly the same position. Land and sea
    /// therefore share every coastline vertex and cannot crack. The function is evaluated at the
    /// new level's own vertices, never by interpolating a coarser mesh.
    /// </para>
    /// </summary>
    public static class PlanetSurfaceMeshBuilder
    {
        /// <summary>Builds the land and sea geometry for <paramref name="geography"/> at <paramref name="level"/>.</summary>
        public static PlanetSurfaceMesh Build(PlanetGeography geography, int level)
        {
            if (geography == null)
            {
                return new PlanetSurfaceMesh(
                    System.Array.Empty<Vec3d>(),
                    System.Array.Empty<int>(),
                    System.Array.Empty<int>(),
                    System.Array.Empty<int>(),
                    0.0);
            }

            Icosphere sphere = Icosphere.Create(level);
            Vec3d[] sphereVertices = sphere.Vertices;
            int[] sphereTriangles = sphere.Triangles;
            double seaLevel = geography.SeaLevel;

            var vertices = new List<Vec3d>(sphereVertices.Length + sphereVertices.Length / 4);
            vertices.AddRange(sphereVertices);

            var values = new double[sphereVertices.Length];
            for (int i = 0; i < sphereVertices.Length; i++)
            {
                values[i] = geography.Field(sphereVertices[i]);
            }

            var land = new List<int>(sphereTriangles.Length);
            var sea = new List<int>(sphereTriangles.Length);
            var coast = new List<int>();
            var crossings = new Dictionary<long, int>(sphereTriangles.Length / 4);

            for (int i = 0; i < sphereTriangles.Length; i += 3)
            {
                int a = sphereTriangles[i];
                int b = sphereTriangles[i + 1];
                int c = sphereTriangles[i + 2];

                bool landA = values[a] > seaLevel;
                bool landB = values[b] > seaLevel;
                bool landC = values[c] > seaLevel;

                if (landA && landB && landC)
                {
                    AddTriangle(land, a, b, c, vertices);
                    continue;
                }

                if (!landA && !landB && !landC)
                {
                    AddTriangle(sea, a, b, c, vertices);
                    continue;
                }

                var ring = new int[6];
                var isCrossing = new bool[6];
                int count = 0;

                ring[count] = a;
                count++;

                if (landA != landB)
                {
                    ring[count] = Crossing(a, b, values, seaLevel, vertices, crossings);
                    isCrossing[count] = true;
                    count++;
                }

                ring[count] = b;
                count++;

                if (landB != landC)
                {
                    ring[count] = Crossing(b, c, values, seaLevel, vertices, crossings);
                    isCrossing[count] = true;
                    count++;
                }

                ring[count] = c;
                count++;

                if (landC != landA)
                {
                    ring[count] = Crossing(c, a, values, seaLevel, vertices, crossings);
                    isCrossing[count] = true;
                    count++;
                }

                // Exactly two of the three edges cross, because the triangle has both signs.
                int firstCrossing = -1;
                int secondCrossing = -1;
                for (int k = 0; k < count; k++)
                {
                    if (!isCrossing[k])
                    {
                        continue;
                    }

                    if (firstCrossing < 0)
                    {
                        firstCrossing = k;
                    }
                    else
                    {
                        secondCrossing = k;
                    }
                }

                if (firstCrossing < 0 || secondCrossing < 0)
                {
                    continue;
                }

                EmitRegion(ring, isCrossing, count, firstCrossing, secondCrossing, values, seaLevel, land, sea, vertices);
                EmitRegion(ring, isCrossing, count, secondCrossing, firstCrossing, values, seaLevel, land, sea, vertices);

                AddSegment(coast, ring[firstCrossing], ring[secondCrossing]);
            }

            return new PlanetSurfaceMesh(
                vertices.ToArray(),
                land.ToArray(),
                sea.ToArray(),
                coast.ToArray(),
                seaLevel);
        }

        /// <summary>
        /// Emits the part of a mixed triangle between two crossings. The ring follows the original
        /// winding, so the emitted polygon does too: the region is land when its original vertex is.
        /// </summary>
        private static void EmitRegion(
            int[] ring,
            bool[] isCrossing,
            int count,
            int start,
            int end,
            double[] values,
            double seaLevel,
            List<int> land,
            List<int> sea,
            List<Vec3d> vertices)
        {
            var polygon = new int[4];
            int length = 0;

            for (int step = 0; step <= count; step++)
            {
                int index = (start + step) % count;

                if (step < count)
                {
                    polygon[length] = ring[index];
                    length++;
                }

                if (index == end)
                {
                    break;
                }
            }

            if (length < 3)
            {
                return;
            }

            // The first non-crossing entry is an original triangle vertex; its side is the region's.
            bool isLand = false;
            for (int i = 0; i < length; i++)
            {
                int position = (start + i) % count;
                if (isCrossing[position])
                {
                    continue;
                }

                isLand = values[ring[position]] > seaLevel;
                break;
            }

            List<int> target = isLand ? land : sea;

            AddTriangle(target, polygon[0], polygon[1], polygon[2], vertices);
            if (length == 4)
            {
                AddTriangle(target, polygon[0], polygon[2], polygon[3], vertices);
            }
        }

        private static void AddTriangle(List<int> target, int a, int b, int c, List<Vec3d> vertices)
        {
            if (a == b || b == c || a == c)
            {
                return;
            }

            if (AreaSquared(vertices[a], vertices[b], vertices[c]) < 1e-24)
            {
                return;
            }

            target.Add(a);
            target.Add(b);
            target.Add(c);
        }

        private static void AddSegment(List<int> target, int first, int second)
        {
            if (first == second)
            {
                return;
            }

            target.Add(first);
            target.Add(second);
        }

        /// <summary>
        /// The coast point on the edge between two sphere vertices. The order is fixed by the vertex
        /// indices and the ratio comes from the stored field values, so the two triangles that share
        /// the edge produce the same point bit for bit.
        /// </summary>
        private static int Crossing(
            int first,
            int second,
            double[] values,
            double seaLevel,
            List<Vec3d> vertices,
            Dictionary<long, int> cache)
        {
            int low = first < second ? first : second;
            int high = first < second ? second : first;
            long key = ((long)low << 32) ^ (uint)high;

            int index;
            if (cache.TryGetValue(key, out index))
            {
                return index;
            }

            double lowValue = values[low];
            double highValue = values[high];
            double denominator = highValue - lowValue;

            double t = Math.Abs(denominator) > 1e-18
                ? (seaLevel - lowValue) / denominator
                : 0.5;

            if (t < 0.0)
            {
                t = 0.0;
            }
            else if (t > 1.0)
            {
                t = 1.0;
            }

            Vec3d lowPoint = vertices[low];
            Vec3d point = (lowPoint + (vertices[high] - lowPoint) * t).Normalized;

            index = vertices.Count;
            vertices.Add(point);
            cache.Add(key, index);
            return index;
        }

        private static double AreaSquared(in Vec3d a, in Vec3d b, in Vec3d c)
        {
            double abx = b.X - a.X;
            double aby = b.Y - a.Y;
            double abz = b.Z - a.Z;

            double acx = c.X - a.X;
            double acy = c.Y - a.Y;
            double acz = c.Z - a.Z;

            double cx = aby * acz - abz * acy;
            double cy = abz * acx - abx * acz;
            double cz = abx * acy - aby * acx;

            return cx * cx + cy * cy + cz * cz;
        }
    }
}
