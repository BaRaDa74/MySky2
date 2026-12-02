using System;
using System.Globalization;
using MySky2.Core.Coordinates;

namespace MySky2.Core.Galaxy
{
    /// <summary>
    /// A candidate star cell inside one sector, each axis in [0, CellsPerSectorAxis).
    /// The constructor validates, so an invalid cell can never reach the hash (§7.1).
    /// </summary>
    public readonly struct CellCoord : IEquatable<CellCoord>
    {
        public readonly byte X;
        public readonly byte Y;
        public readonly byte Z;

        /// <summary>
        /// Takes <see cref="int"/> rather than <see cref="byte"/> on purpose: an out-of-range cell
        /// such as -1 must throw, not fail to compile.
        /// </summary>
        public CellCoord(int x, int y, int z)
        {
            RequireAxis(x, "x");
            RequireAxis(y, "y");
            RequireAxis(z, "z");

            X = (byte)x;
            Y = (byte)y;
            Z = (byte)z;
        }

        private static void RequireAxis(int value, string name)
        {
            if (value < 0 || value >= CoordinateConstants.CellsPerSectorAxis)
            {
                throw new ArgumentOutOfRangeException(
                    name,
                    value,
                    "Cell axis must be within [0, CellsPerSectorAxis).");
            }
        }

        public static bool operator ==(in CellCoord a, in CellCoord b)
        {
            return a.X == b.X && a.Y == b.Y && a.Z == b.Z;
        }

        public static bool operator !=(in CellCoord a, in CellCoord b)
        {
            return !(a == b);
        }

        public bool Equals(CellCoord other)
        {
            return X == other.X && Y == other.Y && Z == other.Z;
        }

        public override bool Equals(object other)
        {
            return other is CellCoord && Equals((CellCoord)other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                ulong h = HashMix.Mix64(X);
                h = HashMix.Mix64(h ^ Y);
                h = HashMix.Mix64(h ^ Z);
                return (int)(h ^ (h >> 32));
            }
        }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "C({0}, {1}, {2})", X, Y, Z);
        }
    }
}
