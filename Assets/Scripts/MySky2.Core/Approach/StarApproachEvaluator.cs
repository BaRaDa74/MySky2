using System.Collections.Generic;
using MySky2.Core.Coordinates;
using MySky2.Core.Galaxy;

namespace MySky2.Core.Approach
{
    /// <summary>
    /// Finds the nearest star of the streamed population and classifies the approach (stage 6).
    ///
    /// <para>
    /// It searches <see cref="SectorStarCache.Visible"/>, which is the same list the renderer
    /// partitions into the sky and the near-star buffer, and it searches <see cref="StarData"/> rather
    /// than the GPU buffer because only the data still carries a <see cref="StarId"/>. Reading the
    /// buffer back would also cost a GPU stall every frame for a number already in CPU memory.
    /// </para>
    ///
    /// <para>
    /// One squared-distance comparison per star, no allocation, and an early exit inside the entry
    /// radius: once any star is that close, a nearer one cannot change the decision.
    /// </para>
    /// </summary>
    public static class StarApproachEvaluator
    {
        public static StarApproach Evaluate(
            in Vec3d playerAbsolute,
            IReadOnlyList<StarData> stars,
            in ApproachTuning tuning)
        {
            if (stars == null || stars.Count == 0)
            {
                return StarApproach.None;
            }

            double entrySqr = tuning.EntryDistance * tuning.EntryDistance;
            double bestSqr = double.PositiveInfinity;
            StarData best = default(StarData);
            bool found = false;

            for (int i = 0; i < stars.Count; i++)
            {
                StarData star = stars[i];
                double sqr = Vec3d.SqrDistance(playerAbsolute, star.Position.ToAbsoluteUnits());

                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = star;
                    found = true;

                    if (sqr <= entrySqr)
                    {
                        break;
                    }
                }
            }

            if (!found)
            {
                return StarApproach.None;
            }

            double distance = System.Math.Sqrt(bestSqr);
            return new StarApproach(
                best.Id,
                distance,
                tuning.StageAt(distance),
                tuning.SpeedFractionAt(distance));
        }
    }
}
