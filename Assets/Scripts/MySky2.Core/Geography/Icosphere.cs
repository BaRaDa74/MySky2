using System;
using System.Collections.Generic;
using MySky2.Core.Coordinates;

namespace MySky2.Core.Geography
{
    /// <summary>
    /// A unit sphere as an icosahedron, subdivided to a level (spec: planet-geography-spec.md §6).
    /// There is no UV seam and no pole, so every face is the same size and no vertex needs special
    /// treatment. Level 0 is 20 faces; each level multiplies the faces by four.
    /// </summary>
    public sealed class Icosphere
    {
        public const int MinLevel = 0;

        /// <summary>Level 6 is 40,962 vertices; above that a Unity index buffer and the build cost grow fast.</summary>
        public const int MaxLevel = 6;

        private static readonly Vec3d[] BaseVertices = BuildBaseVertices();

        private static readonly int[] BaseTriangles =
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
            1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
            4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };

        private Icosphere(Vec3d[] vertices, int[] triangles, int level)
        {
            Vertices = vertices;
            Triangles = triangles;
            Level = level;
        }

        /// <summary>Unit directions; the sphere radius is 1.</summary>
        public Vec3d[] Vertices { get; }

        /// <summary>Three indices per triangle, wound anticlockwise seen from outside.</summary>
        public int[] Triangles { get; }

        /// <summary>The subdivision level used, clamped to <see cref="MinLevel"/>–<see cref="MaxLevel"/>.</summary>
        public int Level { get; }

        /// <summary>Builds the sphere at <paramref name="level"/>, clamped to the allowed range.</summary>
        public static Icosphere Create(int level)
        {
            int clamped = level < MinLevel ? MinLevel : (level > MaxLevel ? MaxLevel : level);

            var vertices = new List<Vec3d>(BaseVertices);
            var triangles = new List<int>(BaseTriangles);

            for (int step = 0; step < clamped; step++)
            {
                Subdivide(vertices, triangles);
            }

            return new Icosphere(vertices.ToArray(), triangles.ToArray(), clamped);
        }

        private static void Subdivide(List<Vec3d> vertices, List<int> triangles)
        {
            var midpoints = new Dictionary<long, int>(triangles.Count);
            var next = new List<int>(triangles.Count * 4);

            for (int i = 0; i < triangles.Count; i += 3)
            {
                int a = triangles[i];
                int b = triangles[i + 1];
                int c = triangles[i + 2];

                int ab = Midpoint(vertices, midpoints, a, b);
                int bc = Midpoint(vertices, midpoints, b, c);
                int ca = Midpoint(vertices, midpoints, c, a);

                next.Add(a);
                next.Add(ab);
                next.Add(ca);

                next.Add(b);
                next.Add(bc);
                next.Add(ab);

                next.Add(c);
                next.Add(ca);
                next.Add(bc);

                next.Add(ab);
                next.Add(bc);
                next.Add(ca);
            }

            triangles.Clear();
            triangles.AddRange(next);
        }

        private static int Midpoint(List<Vec3d> vertices, Dictionary<long, int> cache, int first, int second)
        {
            int low = first < second ? first : second;
            int high = first < second ? second : first;
            long key = ((long)low << 32) ^ (uint)high;

            int index;
            if (cache.TryGetValue(key, out index))
            {
                return index;
            }

            Vec3d middle = ((vertices[low] + vertices[high]) * 0.5).Normalized;
            index = vertices.Count;
            vertices.Add(middle);
            cache.Add(key, index);
            return index;
        }

        private static Vec3d[] BuildBaseVertices()
        {
            double t = (1.0 + Math.Sqrt(5.0)) * 0.5;

            var raw = new[]
            {
                new Vec3d(-1.0, t, 0.0),
                new Vec3d(1.0, t, 0.0),
                new Vec3d(-1.0, -t, 0.0),
                new Vec3d(1.0, -t, 0.0),
                new Vec3d(0.0, -1.0, t),
                new Vec3d(0.0, 1.0, t),
                new Vec3d(0.0, -1.0, -t),
                new Vec3d(0.0, 1.0, -t),
                new Vec3d(t, 0.0, -1.0),
                new Vec3d(t, 0.0, 1.0),
                new Vec3d(-t, 0.0, -1.0),
                new Vec3d(-t, 0.0, 1.0),
            };

            var vertices = new Vec3d[raw.Length];
            for (int i = 0; i < raw.Length; i++)
            {
                vertices[i] = raw[i].Normalized;
            }

            return vertices;
        }
    }
}
