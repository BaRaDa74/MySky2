using System;
using System.Globalization;

namespace MySky2.Core.Coordinates
{
    /// <summary>
    /// Double-precision rotation (§10.1), right-handed: a positive angle about an axis turns
    /// counter-clockwise when looking along the axis towards the origin.
    ///
    /// <para>
    /// Multiplication composes rotations: <c>(a * b).Rotate(v) == a.Rotate(b.Rotate(v))</c>. It is the
    /// raw Hamilton product and does <em>not</em> renormalise — §10's reversibility contract is about
    /// honest transforms, and silently normalising would hide drift instead of letting test 9 measure it.
    /// </para>
    /// </summary>
    public readonly struct Quatd : IEquatable<Quatd>
    {
        public readonly double X;
        public readonly double Y;
        public readonly double Z;
        public readonly double W;

        public Quatd(double x, double y, double z, double w)
        {
            X = x;
            Y = y;
            Z = z;
            W = w;
        }

        public static Quatd Identity
        {
            get { return new Quatd(0.0, 0.0, 0.0, 1.0); }
        }

        public double SqrLength
        {
            get { return X * X + Y * Y + Z * Z + W * W; }
        }

        public double Length
        {
            get { return Math.Sqrt(SqrLength); }
        }

        /// <summary>Unit-length copy; <see cref="Identity"/> for a zero or non-finite input.</summary>
        public Quatd Normalized
        {
            get
            {
                double sqr = SqrLength;
                if (!(sqr > 0.0) || double.IsInfinity(sqr))
                {
                    return Identity;
                }

                double inv = 1.0 / Math.Sqrt(sqr);
                return new Quatd(X * inv, Y * inv, Z * inv, W * inv);
            }
        }

        /// <summary>The inverse rotation (conjugate over squared length); <see cref="Identity"/> if degenerate.</summary>
        public Quatd Inverse
        {
            get
            {
                double sqr = SqrLength;
                if (!(sqr > 0.0) || double.IsInfinity(sqr))
                {
                    return Identity;
                }

                double inv = 1.0 / sqr;
                return new Quatd(-X * inv, -Y * inv, -Z * inv, W * inv);
            }
        }

        public Quatd Conjugate
        {
            get { return new Quatd(-X, -Y, -Z, W); }
        }

        /// <summary>Rotation of <paramref name="radians"/> about <paramref name="axis"/> (right-handed).</summary>
        public static Quatd FromAxisAngle(in Vec3d axis, double radians)
        {
            Vec3d unit = axis.Normalized;
            if (unit.SqrLength == 0.0)
            {
                throw new ArgumentException("Rotation axis must be a non-zero, finite vector.", nameof(axis));
            }

            double half = radians * 0.5;
            double s = Math.Sin(half);
            return new Quatd(unit.X * s, unit.Y * s, unit.Z * s, Math.Cos(half));
        }

        /// <summary>
        /// Left-handed yaw about +Y, the rig's convention: +90° maps +X (right) onto +Z (forward).
        /// A right-handed +90° about +Y would map +X to -Z, which is why the axis angle is negated.
        /// </summary>
        public static Quatd FromYaw(double radians)
        {
            return FromAxisAngle(new Vec3d(0.0, 1.0, 0.0), -radians);
        }

        /// <summary>Rotate a vector; assumes this quaternion is unit length (frames validate that).</summary>
        public Vec3d Rotate(in Vec3d v)
        {
            // v + 2w(u x v) + 2u x (u x v), the standard unit-quaternion rotation.
            double tx = 2.0 * (Y * v.Z - Z * v.Y);
            double ty = 2.0 * (Z * v.X - X * v.Z);
            double tz = 2.0 * (X * v.Y - Y * v.X);

            return new Vec3d(
                v.X + W * tx + (Y * tz - Z * ty),
                v.Y + W * ty + (Z * tx - X * tz),
                v.Z + W * tz + (X * ty - Y * tx));
        }

        public static Quatd operator *(in Quatd a, in Quatd b)
        {
            return new Quatd(
                a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
                a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
                a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W,
                a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);
        }

        public static bool operator ==(in Quatd a, in Quatd b)
        {
            return a.X == b.X && a.Y == b.Y && a.Z == b.Z && a.W == b.W;
        }

        public static bool operator !=(in Quatd a, in Quatd b)
        {
            return !(a == b);
        }

        public bool Equals(Quatd other)
        {
            return X == other.X && Y == other.Y && Z == other.Z && W == other.W;
        }

        public override bool Equals(object other)
        {
            return other is Quatd && Equals((Quatd)other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                ulong h = HashMix.Mix64(BitsOf(X));
                h = HashMix.Mix64(h ^ BitsOf(Y));
                h = HashMix.Mix64(h ^ BitsOf(Z));
                h = HashMix.Mix64(h ^ BitsOf(W));
                return (int)(h ^ (h >> 32));
            }
        }

        public override string ToString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "({0:R}, {1:R}, {2:R}, {3:R})",
                X,
                Y,
                Z,
                W);
        }

        /// <summary>Raw bits with -0.0 folded onto +0.0, so the hash agrees with <see cref="operator =="/>.</summary>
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
