using System;
using System.Globalization;

namespace MySky2.Core.Coordinates
{
    /// <summary>
    /// Double-precision 3-D vector. MySky2.Core has noEngineReferences, so this is the only vector
    /// type galaxy coordinates may use; UnityEngine.Vector3 does not resolve here at all.
    /// </summary>
    public readonly struct Vec3d : IEquatable<Vec3d>
    {
        public readonly double X;
        public readonly double Y;
        public readonly double Z;

        public Vec3d(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static Vec3d Zero
        {
            get { return new Vec3d(0.0, 0.0, 0.0); }
        }

        /// <summary>Squared length. No sqrt: this is the form every cull and limit test uses.</summary>
        public double SqrLength
        {
            get { return X * X + Y * Y + Z * Z; }
        }

        public double Length
        {
            get { return Math.Sqrt(SqrLength); }
        }

        /// <summary>
        /// Unit vector, or <see cref="Zero"/> for a zero-length (or non-finite) input.
        /// Never NaN: a NaN direction would silently poison every downstream position.
        /// </summary>
        public Vec3d Normalized
        {
            get
            {
                double sqr = SqrLength;
                if (!(sqr > 0.0) || double.IsInfinity(sqr))
                {
                    return Zero;
                }

                double inv = 1.0 / Math.Sqrt(sqr);
                return new Vec3d(X * inv, Y * inv, Z * inv);
            }
        }

        public static double SqrDistance(in Vec3d a, in Vec3d b)
        {
            double dx = a.X - b.X;
            double dy = a.Y - b.Y;
            double dz = a.Z - b.Z;
            return dx * dx + dy * dy + dz * dz;
        }

        public static double Distance(in Vec3d a, in Vec3d b)
        {
            return Math.Sqrt(SqrDistance(a, b));
        }

        public static Vec3d operator +(in Vec3d a, in Vec3d b)
        {
            return new Vec3d(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        }

        public static Vec3d operator -(in Vec3d a, in Vec3d b)
        {
            return new Vec3d(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        }

        public static Vec3d operator -(in Vec3d a)
        {
            return new Vec3d(-a.X, -a.Y, -a.Z);
        }

        public static Vec3d operator *(in Vec3d a, double s)
        {
            return new Vec3d(a.X * s, a.Y * s, a.Z * s);
        }

        public static Vec3d operator /(in Vec3d a, double s)
        {
            // No zero guard: §13.1 accepts Infinity/NaN here rather than masking a caller bug.
            return new Vec3d(a.X / s, a.Y / s, a.Z / s);
        }

        // Value equality is exact (bitwise-value), never epsilon: tolerances belong to tests.
        public static bool operator ==(in Vec3d a, in Vec3d b)
        {
            return a.X == b.X && a.Y == b.Y && a.Z == b.Z;
        }

        public static bool operator !=(in Vec3d a, in Vec3d b)
        {
            return !(a == b);
        }

        public bool Equals(Vec3d other)
        {
            return X == other.X && Y == other.Y && Z == other.Z;
        }

        public override bool Equals(object other)
        {
            return other is Vec3d && Equals((Vec3d)other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                ulong h = HashMix.Mix64(BitsOf(X));
                h = HashMix.Mix64(h ^ BitsOf(Y));
                h = HashMix.Mix64(h ^ BitsOf(Z));
                return (int)(h ^ (h >> 32));
            }
        }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "({0:R}, {1:R}, {2:R})", X, Y, Z);
        }

        /// <summary>
        /// Raw bits, with -0.0 folded onto +0.0 so the hash agrees with <see cref="operator =="/>:
        /// -0.0 == 0.0 but their bit patterns differ, and a hash that disagreed with equality would
        /// silently break any dictionary keyed by this type.
        /// </summary>
        private static ulong BitsOf(double value)
        {
            long bits = BitConverter.DoubleToInt64Bits(value);
            if (bits == long.MinValue)
            {
                bits = 0L;
            }

            return unchecked((ulong)bits);
        }
    }
}
