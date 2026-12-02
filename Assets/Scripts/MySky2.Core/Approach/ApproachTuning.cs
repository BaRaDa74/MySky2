using System;

namespace MySky2.Core.Approach
{
    /// <summary>
    /// The three radii that shape a star's well, and the two pure functions derived from them
    /// (stage 6). Distances are galaxy units; nothing here knows about frames or rendering.
    ///
    /// <para>
    /// The ordering <c>EntryDistance &lt;= CaptureDistance &lt;= SlowdownDistance</c> is enforced in
    /// the constructor, so a mis-typed inspector value fails at startup instead of producing a curve
    /// that never brakes or a stage that can never be reached.
    /// </para>
    ///
    /// <para>
    /// <see cref="SpeedFractionAt"/> and <see cref="StageAt"/> are total: no distance, not even NaN or
    /// infinity, can return a fraction outside <c>[MinimumSpeedFraction, 1]</c>. A NaN would otherwise
    /// propagate into the craft's position and never come back.
    /// </para>
    /// </summary>
    public readonly struct ApproachTuning
    {
        /// <summary>Distance at which braking starts, in galaxy units.</summary>
        public readonly double SlowdownDistance;

        /// <summary>Distance at which the craft is held at <see cref="MinimumSpeedFraction"/>.</summary>
        public readonly double CaptureDistance;

        /// <summary>Distance at which <see cref="StarApproach.EntryReady"/> becomes true.</summary>
        public readonly double EntryDistance;

        /// <summary>Speed at and inside the capture radius, as a fraction of the craft's base speed.</summary>
        public readonly float MinimumSpeedFraction;

        public ApproachTuning(
            double slowdownDistance,
            double captureDistance,
            double entryDistance,
            float minimumSpeedFraction)
        {
            if (!(slowdownDistance > 0.0) || double.IsInfinity(slowdownDistance))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(slowdownDistance),
                    slowdownDistance,
                    "The slowdown distance must be finite and positive.");
            }

            if (!(captureDistance > 0.0) || captureDistance > slowdownDistance)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(captureDistance),
                    captureDistance,
                    "The capture distance must be positive and no greater than the slowdown distance.");
            }

            if (!(entryDistance > 0.0) || entryDistance > captureDistance)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(entryDistance),
                    entryDistance,
                    "The entry distance must be positive and no greater than the capture distance.");
            }

            if (!(minimumSpeedFraction > 0f) || minimumSpeedFraction > 1f)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(minimumSpeedFraction),
                    minimumSpeedFraction,
                    "The minimum speed fraction must be in (0, 1].");
            }

            SlowdownDistance = slowdownDistance;
            CaptureDistance = captureDistance;
            EntryDistance = entryDistance;
            MinimumSpeedFraction = minimumSpeedFraction;
        }

        /// <summary>
        /// Placeholder values in galaxy units: brake over a quarter sector, hold inside 0.06 and arm
        /// entry at 0.025. The stars in the placeholder galaxy average ~200 units apart, so a well
        /// much wider than that would brake everywhere and the wheel would never show. The rig's
        /// serialized radii default to the same numbers.
        /// </summary>
        public static ApproachTuning Default
        {
            get { return new ApproachTuning(250.0, 60.0, 25.0, 0.15f); }
        }

        /// <summary>
        /// The stage at <paramref name="distance"/>. Each boundary belongs to the stage that is
        /// actually in force there, so the stage always agrees with <see cref="SpeedFractionAt"/>:
        /// exactly at the slowdown distance is still cruise (no braking), exactly at the capture
        /// distance is capture (already held at the minimum speed).
        /// </summary>
        public ApproachStage StageAt(double distance)
        {
            if (double.IsNaN(distance))
            {
                return ApproachStage.Cruise;
            }

            if (distance >= SlowdownDistance)
            {
                return ApproachStage.Cruise;
            }

            if (distance > CaptureDistance)
            {
                return ApproachStage.Approaching;
            }

            if (distance > EntryDistance)
            {
                return ApproachStage.Capture;
            }

            return ApproachStage.Entry;
        }

        /// <summary>
        /// Speed as a fraction of the craft's base speed. 1 outside the slowdown radius, a smoothstep
        /// fall to <see cref="MinimumSpeedFraction"/> at the capture radius, and flat below it:
        /// the derivative is zero at both ends, so the craft eases into the brake and eases out of it
        /// rather than starting to stutter the instant it crosses a threshold.
        /// </summary>
        public float SpeedFractionAt(double distance)
        {
            // Written as a negated comparison so NaN and +infinity take the cruise branch.
            if (!(distance < SlowdownDistance))
            {
                return 1f;
            }

            if (distance <= CaptureDistance)
            {
                return MinimumSpeedFraction;
            }

            double span = SlowdownDistance - CaptureDistance;
            double t = (distance - CaptureDistance) / span;
            t = t * t * (3.0 - 2.0 * t);

            return (float)(MinimumSpeedFraction + (1.0 - MinimumSpeedFraction) * t);
        }
    }
}
