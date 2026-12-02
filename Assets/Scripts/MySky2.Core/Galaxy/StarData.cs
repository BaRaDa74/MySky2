using System;
using MySky2.Core.Coordinates;

namespace MySky2.Core.Galaxy
{
    /// <summary>
    /// An immutable star (§7.5). The sector is stored once, inside <see cref="Id"/>; the position is
    /// derived, so two copies of the sector cannot disagree.
    /// </summary>
    public readonly struct StarData : IEquatable<StarData>
    {
        /// <summary>Sector + cell: the single source of truth.</summary>
        public readonly StarId Id;

        /// <summary>Sector-local position on the 1/16-unit lattice.</summary>
        public readonly StarLocal Offset;

        /// <summary>[0,1], drives generation order in Stage 3.</summary>
        public readonly double Importance;

        /// <summary>Placeholder scale in [0.5, 20], deterministic.</summary>
        public readonly double Radius;

        public readonly SpectralClass Spectral;

        public StarData(in StarId id, in StarLocal offset, double importance, double radius, SpectralClass spectral)
        {
            Id = id;
            Offset = offset;
            Importance = importance;
            Radius = radius;
            Spectral = spectral;
        }

        /// <summary>Computed, never stored.</summary>
        public GalaxyPosition Position
        {
            get { return new GalaxyPosition(Id.Cell.Sector, Offset.ToLocalDouble()); }
        }

        public static bool operator ==(in StarData a, in StarData b)
        {
            return a.Id == b.Id
                && a.Offset == b.Offset
                && a.Importance == b.Importance
                && a.Radius == b.Radius
                && a.Spectral == b.Spectral;
        }

        public static bool operator !=(in StarData a, in StarData b)
        {
            return !(a == b);
        }

        public bool Equals(StarData other)
        {
            return this == other;
        }

        public override bool Equals(object other)
        {
            return other is StarData && Equals((StarData)other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                ulong h = HashMix.Mix64((ulong)(uint)Id.GetHashCode());
                h = HashMix.Mix64(h ^ (ulong)(uint)Offset.GetHashCode());
                h = HashMix.Mix64(h ^ (ulong)BitConverter.DoubleToInt64Bits(Importance));
                h = HashMix.Mix64(h ^ (ulong)BitConverter.DoubleToInt64Bits(Radius));
                h = HashMix.Mix64(h ^ (ulong)Spectral);
                return (int)(h ^ (h >> 32));
            }
        }

        public override string ToString()
        {
            return Id.ToString();
        }
    }
}
