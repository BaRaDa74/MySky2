using System;
using System.Globalization;
using MySky2.Core.Coordinates;

namespace MySky2.Core.Galaxy
{
    /// <summary>
    /// The address of one candidate star cell: a sector plus a cell inside it. This pair — not a
    /// position — is what every star property is hashed from (§7.3).
    /// </summary>
    public readonly struct CellId : IEquatable<CellId>
    {
        public readonly SectorCoord Sector;
        public readonly CellCoord Cell;

        public CellId(in SectorCoord sector, in CellCoord cell)
        {
            Sector = sector;
            Cell = cell;
        }

        public static bool operator ==(in CellId a, in CellId b)
        {
            return a.Sector == b.Sector && a.Cell == b.Cell;
        }

        public static bool operator !=(in CellId a, in CellId b)
        {
            return !(a == b);
        }

        public bool Equals(CellId other)
        {
            return Sector == other.Sector && Cell == other.Cell;
        }

        public override bool Equals(object other)
        {
            return other is CellId && Equals((CellId)other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                ulong h = HashMix.Mix64((ulong)(uint)Sector.GetHashCode());
                h = HashMix.Mix64(h ^ (ulong)(uint)Cell.GetHashCode());
                return (int)(h ^ (h >> 32));
            }
        }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0}/{1}", Sector, Cell);
        }
    }
}
