using System;
using MySky2.Core.Coordinates;

namespace MySky2.Core.Galaxy
{
    /// <summary>
    /// A star's sector-local offset on a 1/16-unit lattice (decision 22, §7.5). Stars never move, so
    /// their position is integer state derived from their identity — the hash -> position path
    /// contains no floating point at all, which makes "same seed, same galaxy" structural.
    /// </summary>
    public readonly struct StarLocal : IEquatable<StarLocal>
    {
        public const int UnitsPerUnit = 16;

        /// <summary>
        /// 1,600 (100 units). The explicit cast is required: CellSize is a double constant, and an
        /// explicit cast of an in-range constant is legal in a constant expression where an implicit
        /// one is not (CS0134). Casting keeps the value derived from CellSize instead of repeating it.
        /// </summary>
        public const int CellUnits = (int)(CoordinateConstants.CellSize * UnitsPerUnit);

        /// <summary>16,000 (1,000 units).</summary>
        public const int SectorUnits = CoordinateConstants.SectorSize * UnitsPerUnit;

        /// <summary>160 units (10 world units) — the safety inset inside a cell.</summary>
        public const int InsetUnits = 160;

        /// <summary>1,280 units (80 world units) of usable span inside each cell.</summary>
        public const int SpanUnits = CellUnits - 2 * InsetUnits;

        private const double UnitsToWorld = 1.0 / UnitsPerUnit; // 0.0625, exact

        /// <summary>Invariant: each axis is below <see cref="SectorUnits"/>.</summary>
        public readonly ushort X;
        public readonly ushort Y;
        public readonly ushort Z;

        public StarLocal(ushort x, ushort y, ushort z)
        {
            RequireAxis(x, "x");
            RequireAxis(y, "y");
            RequireAxis(z, "z");

            X = x;
            Y = y;
            Z = z;
        }

        private static void RequireAxis(ushort value, string name)
        {
            if (value >= SectorUnits)
            {
                throw new ArgumentOutOfRangeException(
                    name,
                    value,
                    "Star-local axis must be below SectorUnits (16,000), so it can never leave the sector.");
            }
        }

        /// <summary>
        /// Sector-local offset in world units. Every n/16 is a terminating binary fraction, so this
        /// conversion is lossless in both directions.
        /// </summary>
        public Vec3d ToLocalDouble()
        {
            return new Vec3d(X * UnitsToWorld, Y * UnitsToWorld, Z * UnitsToWorld);
        }

        /// <summary>
        /// The whole star position formula, in integers: cell origin + inset + a uniform offset
        /// across the remaining span, drawn from the top 32 bits of each position channel.
        /// </summary>
        public static StarLocal ForCell(in CellCoord cell, ulong hx, ulong hy, ulong hz)
        {
            return new StarLocal(Axis(cell.X, hx), Axis(cell.Y, hy), Axis(cell.Z, hz));
        }

        /// <summary>
        /// Uniform on [0, span) from the top 32 bits: no division, no rounding, cannot overflow
        /// ((h >> 32) &lt; 2^32, times 1,280 &lt; 2^43).
        /// </summary>
        private static int MulHigh32(ulong h, int span)
        {
            unchecked
            {
                return (int)(((h >> 32) * (ulong)span) >> 32);
            }
        }

        private static ushort Axis(int cellAxis, ulong h)
        {
            return (ushort)(cellAxis * CellUnits + InsetUnits + MulHigh32(h, SpanUnits));
        }

        public static bool operator ==(in StarLocal a, in StarLocal b)
        {
            return a.X == b.X && a.Y == b.Y && a.Z == b.Z;
        }

        public static bool operator !=(in StarLocal a, in StarLocal b)
        {
            return !(a == b);
        }

        public bool Equals(StarLocal other)
        {
            return X == other.X && Y == other.Y && Z == other.Z;
        }

        public override bool Equals(object other)
        {
            return other is StarLocal && Equals((StarLocal)other);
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
    }
}
