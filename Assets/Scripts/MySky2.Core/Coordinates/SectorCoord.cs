using System;
using System.Globalization;

namespace MySky2.Core.Coordinates
{
    /// <summary>
    /// An int sector index (decision 6). Position is only ever sector + local offset; a large number
    /// exists only transiently, as a double, on demand.
    /// </summary>
    public readonly struct SectorCoord : IEquatable<SectorCoord>
    {
        public readonly int X;
        public readonly int Y;
        public readonly int Z;

        public SectorCoord(int x, int y, int z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        /// <summary>Sector containing the given absolute position, via the single shared split.</summary>
        public static SectorCoord FromAbsolute(in Vec3d absoluteUnits)
        {
            int sx, sy, sz;
            SectorMath.SplitAbsolute(absoluteUnits.X, out sx, out _);
            SectorMath.SplitAbsolute(absoluteUnits.Y, out sy, out _);
            SectorMath.SplitAbsolute(absoluteUnits.Z, out sz, out _);
            return new SectorCoord(sx, sy, sz);
        }

        /// <summary>
        /// Absolute units of the sector's minimum corner. Casts to double before multiplying, so the
        /// product is exact for every sector index int can hold.
        /// </summary>
        public Vec3d OriginInAbsoluteUnits
        {
            get
            {
                double size = CoordinateConstants.SectorSize;
                return new Vec3d((double)X * size, (double)Y * size, (double)Z * size);
            }
        }

        /// <summary>
        /// Sector offset by an integer amount. Checked: a silently wrapped sector index would corrupt
        /// every downstream cache, so this fails loudly where a clamped distance does not (§6.2).
        /// </summary>
        public SectorCoord Offset(int dx, int dy, int dz)
        {
            return new SectorCoord(checked(X + dx), checked(Y + dy), checked(Z + dz));
        }

        /// <summary>
        /// Chebyshev distance, computed in long before Abs (Math.Abs(int.MinValue) throws) and
        /// saturated at int.MaxValue so a ring query is total over the whole int domain.
        /// </summary>
        public int ChebyshevDistanceTo(in SectorCoord other)
        {
            long dx = Math.Abs((long)other.X - X);
            long dy = Math.Abs((long)other.Y - Y);
            long dz = Math.Abs((long)other.Z - Z);
            long max = Math.Max(dx, Math.Max(dy, dz));
            return max > int.MaxValue ? int.MaxValue : (int)max;
        }

        public static bool operator ==(in SectorCoord a, in SectorCoord b)
        {
            return a.X == b.X && a.Y == b.Y && a.Z == b.Z;
        }

        public static bool operator !=(in SectorCoord a, in SectorCoord b)
        {
            return !(a == b);
        }

        public bool Equals(SectorCoord other)
        {
            return X == other.X && Y == other.Y && Z == other.Z;
        }

        public override bool Equals(object other)
        {
            return other is SectorCoord && Equals((SectorCoord)other);
        }

        /// <summary>
        /// Deterministic integer mix (never System.HashCode, whose per-process seed makes hashes
        /// unreproducible between runs). Nothing may depend on hash ordering for identity.
        /// </summary>
        public override int GetHashCode()
        {
            unchecked
            {
                ulong h = HashMix.Mix64((ulong)(uint)X * 0x9E3779B1UL)
                        ^ HashMix.Mix64((ulong)(uint)Y * 0x85EBCA77UL)
                        ^ HashMix.Mix64((ulong)(uint)Z * 0xC2B2AE3DUL);
                return (int)(h ^ (h >> 32));
            }
        }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "S({0}, {1}, {2})", X, Y, Z);
        }
    }
}
