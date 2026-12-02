using System;
using MySky2.Core.Coordinates;

namespace MySky2.Core.Galaxy
{
    /// <summary>
    /// Stage 3 admissibility gates (§8, §8.1). A star exists in the address space forever, but it is
    /// only allowed to be materialised once the player is close enough for its importance. Both gates
    /// are pure functions of the current player position, so no generation order can change them.
    /// </summary>
    public static class StarProgression
    {
        /// <summary>Threshold floor for the least important star: adjacent sectors always qualify.</summary>
        public const int MinRing = 1;

        /// <summary>
        /// 5, i.e. <see cref="CoordinateConstants.SectorRadius"/> (§5.1). A ring-3 cap would leave the
        /// outer band of the 5,000-unit view sphere permanently starless.
        /// </summary>
        public const int MaxRing = CoordinateConstants.SectorRadius;

        /// <summary>
        /// The ring at which a star of this importance becomes eligible: 0 -> <see cref="MinRing"/>,
        /// 1 -> <see cref="MaxRing"/>, monotonic in between. Importance outside [0,1] is clamped, since
        /// the gate must stay total over hash output.
        /// </summary>
        public static int GenerationRingFor(double importance)
        {
            if (double.IsNaN(importance))
            {
                throw new ArgumentException(
                    "Importance must be a real number; NaN would make the generation ring undefined.",
                    nameof(importance));
            }

            double clamped = importance;
            if (clamped < 0.0)
            {
                clamped = 0.0;
            }
            else if (clamped > 1.0)
            {
                clamped = 1.0;
            }

            // BCL Math.Round (banker's rounding). It is monotonic, which is all the ordering guarantee
            // needs; pinning a midpoint convention here would only move a threshold by one step.
            return MinRing + (int)Math.Round(clamped * (MaxRing - MinRing));
        }

        /// <summary>
        /// Ring 0 is always eligible: a star in the player's own sector can never be farther than
        /// sqrt(3) * 1,000 ~ 1,732 units, so the sphere gate can never reject it and the ring gate must
        /// never be the reason a star beside the player is missing (§8.1).
        /// </summary>
        public static bool WithinGenerationRing(int sectorRing, double importance)
        {
            if (sectorRing < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(sectorRing),
                    sectorRing,
                    "Sector ring is a Chebyshev distance and cannot be negative.");
            }

            if (sectorRing == 0)
            {
                return true;
            }

            return sectorRing <= GenerationRingFor(importance);
        }

        /// <summary>
        /// Squared-distance form of the exact gate (§6.5). The caller decides the radius: the strict
        /// <see cref="CoordinateConstants.ViewDistance"/> decides visibility, and the
        /// <see cref="CoordinateConstants.PopulationMargin"/> multiple decides generation.
        /// </summary>
        public static bool WithinViewDistance(double sqrDistanceToPlayer, double radius)
        {
            if (double.IsNaN(sqrDistanceToPlayer) || double.IsNaN(radius))
            {
                return false;
            }

            if (!(radius > 0.0))
            {
                return false;
            }

            return sqrDistanceToPlayer <= radius * radius;
        }
    }
}
