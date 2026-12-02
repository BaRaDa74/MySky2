using MySky2.Core.Coordinates;

namespace MySky2.Core.Galaxy
{
    /// <summary>
    /// Channelised hashing — the only source of star "randomness" (§7.3). There is no RNG type and
    /// no state: every property is a pure function of (seed, sector, cell, channel).
    /// </summary>
    public static class Hashing
    {
        private const ulong Golden = 0x9E3779B97F4A7C15UL;

        /// <summary>
        /// Absorb one value. Multiplication by an odd constant is a bijection mod 2^64, so for a
        /// fixed h no two distinct v can land on the same state.
        /// </summary>
        private static ulong Mix(ulong h, ulong v)
        {
            unchecked
            {
                return (h ^ v) * 0x100000001B3UL;
            }
        }

        /// <summary>
        /// The SplitMix64 finaliser (shared with <see cref="HashMix"/>, so this layer introduces no
        /// second distribution). It is also a bijection, so it can never introduce a collision.
        ///
        /// The channel is absorbed last with h fixed, so h ^ channel is injective in channel, the
        /// multiply is a bijection and the finaliser is a bijection: distinct channels therefore
        /// cannot collide for the same cell. The same argument holds for the seed.
        /// </summary>
        public static ulong Hash(ulong galaxySeed, in SectorCoord sector, in CellCoord cell, ulong channel)
        {
            unchecked
            {
                ulong h = HashMix.Mix64(galaxySeed + Golden);
                h = Mix(h, (ulong)(uint)sector.X); // (uint) first, so -1 and +1 cannot collide
                h = Mix(h, (ulong)(uint)sector.Y);
                h = Mix(h, (ulong)(uint)sector.Z);
                h = Mix(h, (ulong)cell.X);
                h = Mix(h, (ulong)cell.Y);
                h = Mix(h, (ulong)cell.Z);
                h = Mix(h, channel);
                return HashMix.Mix64(h);
            }
        }
    }
}
