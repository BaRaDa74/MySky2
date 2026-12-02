using System;
using MySky2.Core.Coordinates;

namespace MySky2.Core.Galaxy
{
    /// <summary>
    /// Which sectors can possibly hold a visible star (§5.1, §8). The 11^3 cube is the data bound and
    /// a provable superset of the view sphere; this class is what lets the population loop skip the
    /// 316 sectors that are permanently dead and the ones that are merely far away right now.
    /// </summary>
    public static class SectorRelevance
    {
        /// <summary>
        /// Minimum possible distance from the player to any point of <paramref name="sector"/>.
        /// Per axis, with d the sector index difference and L the player's local offset:
        /// d &gt; 0 gives d*1000 - L, d == 0 gives 0, d &lt; 0 gives L + (|d| - 1)*1000 — the |d| - 1
        /// because a neighbouring sector touches the player's own. The three gaps are orthogonal.
        /// </summary>
        public static double MinDistanceTo(
            in SectorCoord sector,
            in SectorCoord playerSector,
            in Vec3d playerLocal)
        {
            RequireLocal(playerLocal);

            double gx = AxisGap((long)sector.X - playerSector.X, playerLocal.X);
            double gy = AxisGap((long)sector.Y - playerSector.Y, playerLocal.Y);
            double gz = AxisGap((long)sector.Z - playerSector.Z, playerLocal.Z);

            return Math.Sqrt(gx * gx + gy * gy + gz * gz);
        }

        /// <summary>
        /// True when the sector can hold a star inside the view sphere. Strict: a sector whose nearest
        /// point is exactly 5,000 away cannot, because stars are inset 10 units inside their cells
        /// (§5.1) — that is what excludes the 72 boundary offsets.
        /// </summary>
        public static bool CanHoldVisibleStar(
            in SectorCoord sector,
            in SectorCoord playerSector,
            in Vec3d playerLocal,
            double viewDistance)
        {
            if (!(viewDistance > 0.0))
            {
                return false;
            }

            return MinDistanceTo(sector, playerSector, playerLocal) < viewDistance;
        }

        /// <summary>
        /// Number of sectors in the cube that can hold a visible star right now (720 at local
        /// (0,0,0), 823 at (500,500,500) for the default radius and view distance).
        /// </summary>
        public static int CountRelevant(
            in SectorCoord playerSector,
            in Vec3d playerLocal,
            int radius,
            double viewDistance)
        {
            RequireLocal(playerLocal);

            int count = 0;
            for (int dx = -radius; dx <= radius; dx++)
            {
                for (int dy = -radius; dy <= radius; dy++)
                {
                    for (int dz = -radius; dz <= radius; dz++)
                    {
                        SectorCoord sector;
                        try
                        {
                            sector = playerSector.Offset(dx, dy, dz);
                        }
                        catch (OverflowException)
                        {
                            // Only reachable at an int-extreme position; the sector does not exist.
                            continue;
                        }

                        if (CanHoldVisibleStar(sector, playerSector, playerLocal, viewDistance))
                        {
                            count++;
                        }
                    }
                }
            }

            return count;
        }

        private static double AxisGap(long delta, double local)
        {
            if (delta > 0)
            {
                return delta * (double)CoordinateConstants.SectorSize - local;
            }

            if (delta == 0)
            {
                return 0.0;
            }

            return local + (Math.Abs(delta) - 1L) * (double)CoordinateConstants.SectorSize;
        }

        /// <summary>
        /// <see cref="GalaxyPosition"/> already guarantees this range; checking here keeps a hand-built
        /// <see cref="Vec3d"/> from silently producing a NaN gap and a false "not relevant".
        /// </summary>
        private static void RequireLocal(in Vec3d local)
        {
            if (!IsLocalAxis(local.X) || !IsLocalAxis(local.Y) || !IsLocalAxis(local.Z))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(local),
                    local,
                    "Player local offset must be finite and within [0, SectorSize) on every axis.");
            }
        }

        private static bool IsLocalAxis(double value)
        {
            return value >= 0.0 && value < CoordinateConstants.SectorSize;
        }
    }
}
