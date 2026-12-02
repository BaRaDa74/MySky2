using System;
using MySky2.Core.Coordinates;

namespace MySky2.Core.Galaxy
{
    /// <summary>
    /// Uniform star density — the Stage 2 placeholder (§7.4). Galaxy shape arrives later behind
    /// <see cref="IStarDensity"/> without touching generation.
    /// </summary>
    public sealed class ConstantStarDensity : IStarDensity
    {
        private readonly double _probability;

        /// <summary>Throws unless the probability is a real number in [0,1] — NaN included.</summary>
        public ConstantStarDensity(double probability)
        {
            if (!(probability >= 0.0 && probability <= 1.0))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(probability),
                    probability,
                    "Star density must be within [0, 1].");
            }

            _probability = probability;
        }

        public double ProbabilityAt(in SectorCoord sector, ulong galaxySeed)
        {
            return _probability;
        }
    }
}
