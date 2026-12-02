using System;
using MySky2.Core.Coordinates;

namespace MySky2.Core.Galaxy
{
    /// <summary>
    /// Pure generation: existence and every star property are functions of the address and the seed
    /// alone, so nothing is stored and nothing is consumed in sequence (§7.4, §7.5).
    /// </summary>
    public static class StarFactory
    {
        private const int SpectralClassCount = 5;

        /// <summary>
        /// Does this cell hold a star? Density extremes short-circuit, so a density of exactly 1
        /// means always rather than "always except one cell in 2^53".
        /// </summary>
        public static bool Exists(in CellId id, ulong seed, IStarDensity density)
        {
            if (density == null)
            {
                throw new ArgumentNullException(nameof(density));
            }

            double probability = density.ProbabilityAt(id.Sector, seed);

            // NaN is the one case a comparison cannot catch: `x < NaN` is always false, so it would
            // silently produce an empty galaxy instead of an obviously wrong one.
            if (double.IsNaN(probability))
            {
                throw new ArgumentException(
                    "Star density returned NaN; that would silently empty the galaxy.",
                    nameof(density));
            }

            if (probability <= 0.0)
            {
                return false;
            }

            if (probability >= 1.0)
            {
                return true;
            }

            ulong h = Hashing.Hash(seed, id.Sector, id.Cell, HashChannel.Existence);
            return HashToUnit.FromHash(h) < probability;
        }

        /// <summary>Assumes <see cref="Exists"/>; every property comes from its own channel.</summary>
        public static StarData Create(in CellId id, ulong seed)
        {
            ulong hx = Hashing.Hash(seed, id.Sector, id.Cell, HashChannel.PositionX);
            ulong hy = Hashing.Hash(seed, id.Sector, id.Cell, HashChannel.PositionY);
            ulong hz = Hashing.Hash(seed, id.Sector, id.Cell, HashChannel.PositionZ);

            StarLocal offset = StarLocal.ForCell(id.Cell, hx, hy, hz);

            double importance = HashToUnit.FromHash(
                Hashing.Hash(seed, id.Sector, id.Cell, HashChannel.Importance));

            double radiusUnit = HashToUnit.FromHash(
                Hashing.Hash(seed, id.Sector, id.Cell, HashChannel.Radius));
            double radius = 0.5 + radiusUnit * 19.5;

            double spectralUnit = HashToUnit.FromHash(
                Hashing.Hash(seed, id.Sector, id.Cell, HashChannel.SpectralClass));
            int spectralIndex = (int)(spectralUnit * SpectralClassCount);
            if (spectralIndex >= SpectralClassCount)
            {
                spectralIndex = SpectralClassCount - 1;
            }

            return new StarData(
                new StarId(id),
                offset,
                importance,
                radius,
                (SpectralClass)spectralIndex);
        }
    }
}
