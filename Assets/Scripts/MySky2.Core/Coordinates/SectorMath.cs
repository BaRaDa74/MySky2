using System;

namespace MySky2.Core.Coordinates
{
    /// <summary>
    /// The one place an absolute coordinate is split into a sector index and a sector-local offset.
    /// Internal on purpose: this is the highest-risk code in the project (§13 risk 2), and two
    /// copies of the negative-value floor would mean two bug surfaces.
    /// </summary>
    internal static class SectorMath
    {
        /// <summary>
        /// Largest absolute coordinate that still has an int sector index: int.MaxValue * SectorSize.
        /// The binding constraint is the sector index, not double precision.
        /// </summary>
        public const double MaxSplitMagnitude = 2_147_483_647_000.0;

        /// <summary>
        /// Splits one absolute axis into (sector index, local in [0, SectorSize)).
        /// </summary>
        /// <exception cref="ArgumentException">The value is NaN or infinite.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The value is outside ±MaxSplitMagnitude.</exception>
        public static void SplitAbsolute(double value, out int sector, out double local)
        {
            // (int)Math.Floor(NaN) is undefined (it yields int.MinValue), which would silently place a
            // position in sector -2,147,483,648 rather than failing. Guard explicitly.
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                throw new ArgumentException("Absolute coordinate must be finite.", "value");
            }

            if (value > MaxSplitMagnitude || value < -MaxSplitMagnitude)
            {
                throw new ArgumentOutOfRangeException(
                    "value", value, "Absolute coordinate is outside the int sector domain.");
            }

            // Math.Floor, not integer division: C# truncates toward zero, so -0.5 / 1000 would give 0
            // instead of -1 and misplace the position by a whole sector.
            double shift = Math.Floor(value / CoordinateConstants.SectorSize);
            sector = (int)shift;
            local = value - shift * CoordinateConstants.SectorSize;

            // -0.0 -> +0.0 so logs and the HUD never print "-0.00".
            if (local == 0.0)
            {
                local = 0.0;
            }

            if (!(local >= 0.0 && local < CoordinateConstants.SectorSize))
            {
                throw new InvalidOperationException(
                    "Absolute coordinate split failed to produce a local offset in [0, 1000).");
            }
        }
    }
}
