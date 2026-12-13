using System;
using MySky2.Core.Coordinates;

namespace MySky2.Core.Geography
{
    /// <summary>
    /// Seeded 3D gradient noise (spec: planet-geography-spec.md §5). It samples a point in space,
    /// never a UV or a latitude/longitude pair, so a sphere has no seam and no polar stretch.
    ///
    /// <para>
    /// Classic Perlin gradients: the 12 edge vectors of a cube, picked by a 32-bit hash of the
    /// integer lattice corner and the seed. The output is continuous, zero at the lattice corners,
    /// and roughly in <c>[-1, 1]</c>. It allocates nothing and holds no state.
    /// </para>
    /// </summary>
    public static class GradientNoise3
    {
        private const double InverseSqrtTwo = 0.7071067811865476;

        // The 12 cube-edge gradients, unit length.
        private static readonly double[] GradientX =
        {
            1.0, -1.0, 1.0, -1.0, 1.0, -1.0, 1.0, -1.0, 0.0, 0.0, 0.0, 0.0,
        };

        private static readonly double[] GradientY =
        {
            1.0, 1.0, -1.0, -1.0, 0.0, 0.0, 0.0, 0.0, 1.0, -1.0, 1.0, -1.0,
        };

        private static readonly double[] GradientZ =
        {
            0.0, 0.0, 0.0, 0.0, 1.0, 1.0, -1.0, -1.0, 1.0, 1.0, -1.0, -1.0,
        };

        /// <summary>
        /// Continuous noise at <paramref name="point"/> for <paramref name="seed"/>, in roughly
        /// <c>[-1, 1]</c>. The same arguments always give the same number.
        /// </summary>
        public static double Noise(in Vec3d point, uint seed)
        {
            double xf = Math.Floor(point.X);
            double yf = Math.Floor(point.Y);
            double zf = Math.Floor(point.Z);

            int x = (int)xf;
            int y = (int)yf;
            int z = (int)zf;

            double dx = point.X - xf;
            double dy = point.Y - yf;
            double dz = point.Z - zf;

            double u = Fade(dx);
            double v = Fade(dy);
            double w = Fade(dz);

            double n000 = Corner(x, y, z, dx, dy, dz, seed);
            double n100 = Corner(x + 1, y, z, dx - 1.0, dy, dz, seed);
            double n010 = Corner(x, y + 1, z, dx, dy - 1.0, dz, seed);
            double n110 = Corner(x + 1, y + 1, z, dx - 1.0, dy - 1.0, dz, seed);
            double n001 = Corner(x, y, z + 1, dx, dy, dz - 1.0, seed);
            double n101 = Corner(x + 1, y, z + 1, dx - 1.0, dy, dz - 1.0, seed);
            double n011 = Corner(x, y + 1, z + 1, dx, dy - 1.0, dz - 1.0, seed);
            double n111 = Corner(x + 1, y + 1, z + 1, dx - 1.0, dy - 1.0, dz - 1.0, seed);

            double nx00 = Lerp(n000, n100, u);
            double nx10 = Lerp(n010, n110, u);
            double nx01 = Lerp(n001, n101, u);
            double nx11 = Lerp(n011, n111, u);

            double nxy0 = Lerp(nx00, nx10, v);
            double nxy1 = Lerp(nx01, nx11, v);

            return Lerp(nxy0, nxy1, w);
        }

        private static double Corner(int x, int y, int z, double dx, double dy, double dz, uint seed)
        {
            int gradient = (int)(Hash(x, y, z, seed) % 12u);
            return (GradientX[gradient] * dx + GradientY[gradient] * dy + GradientZ[gradient] * dz) *
                   InverseSqrtTwo;
        }

        /// <summary>32-bit lattice hash. The multipliers are the classic odd constants.</summary>
        private static uint Hash(int x, int y, int z, uint seed)
        {
            unchecked
            {
                uint h = seed ^ ((uint)x * 0x8DA6B343u);
                h ^= (uint)y * 0xD8163841u;
                h ^= (uint)z * 0xCB1AB31Fu;
                h ^= h >> 15;
                h *= 0x2C1B3C6Du;
                h ^= h >> 12;
                h *= 0x297A2D39u;
                h ^= h >> 15;
                return h;
            }
        }

        private static double Fade(double t)
        {
            return t * t * t * (t * (t * 6.0 - 15.0) + 10.0);
        }

        private static double Lerp(double a, double b, double t)
        {
            return a + (b - a) * t;
        }
    }
}
