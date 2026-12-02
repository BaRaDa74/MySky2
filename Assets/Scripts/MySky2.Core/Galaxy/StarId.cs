using System;
using System.Globalization;
using MySky2.Core.Coordinates;

namespace MySky2.Core.Galaxy
{
    /// <summary>
    /// Stable, value-equal star identity (§7.1). Two <see cref="StarId"/> values are the same star
    /// exactly when their addresses are equal; no per-process identity is involved, which is what
    /// makes a galaxy reproducible from its seed alone.
    /// </summary>
    public readonly struct StarId : IEquatable<StarId>
    {
        public readonly CellId Cell;

        public StarId(in CellId cell)
        {
            Cell = cell;
        }

        public static bool operator ==(in StarId a, in StarId b)
        {
            return a.Cell == b.Cell;
        }

        public static bool operator !=(in StarId a, in StarId b)
        {
            return !(a == b);
        }

        public bool Equals(StarId other)
        {
            return Cell == other.Cell;
        }

        public override bool Equals(object other)
        {
            return other is StarId && Equals((StarId)other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                ulong h = HashMix.Mix64((ulong)(uint)Cell.GetHashCode());
                return (int)(h ^ (h >> 32));
            }
        }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "Star({0})", Cell);
        }
    }
}
