using MySky2.Core.Coordinates;

namespace MySky2.Core.Galaxy
{
    /// <summary>
    /// Probability that a cell contains a star. Constant today; galaxy shape later (§7.4).
    /// </summary>
    public interface IStarDensity
    {
        /// <summary>
        /// Probability in [0,1] that <paramref name="sector"/>'s cells hold stars, given
        /// <paramref name="galaxySeed"/>. The seed is part of the contract even though the constant
        /// implementation ignores it: shape noise must be able to depend on it without widening
        /// this interface.
        /// </summary>
        double ProbabilityAt(in SectorCoord sector, ulong galaxySeed);
    }
}
