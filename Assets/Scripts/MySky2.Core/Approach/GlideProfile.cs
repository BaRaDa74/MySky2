using System;
using MySky2.Core.Coordinates;
using MySky2.Core.Systems;

namespace MySky2.Core.Approach
{
    /// <summary>
    /// The entry glide (spec §7.3): a fixed 2.5 s move along the arrival bearing from the entry
    /// distance to the standoff, with a smoothstep so it starts and ends at rest.
    ///
    /// <para>
    /// It is position-interpolated, not velocity-integrated. That is deliberate: the duration stays
    /// exact whatever the wheel says, the motion does not need a second position update in the same
    /// frame, and the forced speed never fights the well. Average speed is 2,000 system units per
    /// second, i.e. about 2 galaxy units per second — slower than the well's floor, so entry reads as
    /// the star capturing the craft.
    /// </para>
    /// </summary>
    public readonly struct GlideProfile
    {
        /// <summary>System units. Where the craft starts: 25,000 on a normal approach.</summary>
        public readonly double EntryDistance;

        /// <summary>System units. Where the craft is parked: 20,000, the 30% framing distance.</summary>
        public readonly double Standoff;

        /// <summary>Seconds. 2.5.</summary>
        public readonly double Duration;

        public GlideProfile(double entryDistance, double standoff, double duration)
        {
            if (double.IsNaN(entryDistance) || double.IsInfinity(entryDistance) || entryDistance <= 0.0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(entryDistance),
                    entryDistance,
                    "The glide's entry distance must be finite and positive.");
            }

            if (double.IsNaN(standoff) || double.IsInfinity(standoff) || standoff <= 0.0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(standoff),
                    standoff,
                    "The glide's standoff must be finite and positive.");
            }

            if (double.IsNaN(duration) || double.IsInfinity(duration) || duration <= 0.0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(duration),
                    duration,
                    "The glide's duration must be finite and positive.");
            }

            EntryDistance = entryDistance;
            Standoff = standoff;
            Duration = duration;
        }

        /// <summary>The designed glide: 25,000 → 20,000 over 2.5 s.</summary>
        public static GlideProfile Standard
        {
            get
            {
                return new GlideProfile(
                    SolarSystemConstants.EntryDistanceSystem,
                    SolarSystemConstants.StandoffSystem,
                    SolarSystemConstants.GlideDuration);
            }
        }

        /// <summary>
        /// A glide from the distance the craft was actually at when entry fired. If that is inside the
        /// standoff (entry fired at 18,000 because the player turned late), the same profile runs
        /// outward to 20,000: documented behaviour, not a bug (§13 risk 4).
        /// </summary>
        public static GlideProfile FromDistance(double entryDistance)
        {
            if (double.IsNaN(entryDistance) || double.IsInfinity(entryDistance) || entryDistance <= 0.0)
            {
                return Standard;
            }

            return new GlideProfile(
                entryDistance,
                SolarSystemConstants.StandoffSystem,
                SolarSystemConstants.GlideDuration);
        }

        /// <summary>
        /// Eased progress in [0, 1]: 0 before the glide starts, 1 once <paramref name="elapsed"/> reaches
        /// <see cref="Duration"/>. Smoothstep has zero derivative at both ends, so the tool does not
        /// jolt at either.
        /// </summary>
        public double ProgressAt(double elapsed)
        {
            if (!(elapsed > 0.0))
            {
                return 0.0;
            }

            if (elapsed >= Duration)
            {
                return 1.0;
            }

            double t = elapsed / Duration;
            return t * t * (3.0 - 2.0 * t);
        }

        /// <summary>System units from the star at <paramref name="elapsed"/> seconds into the glide.</summary>
        public double DistanceAt(double elapsed)
        {
            return EntryDistance + (Standoff - EntryDistance) * ProgressAt(elapsed);
        }

        /// <summary>Position along <paramref name="radial"/> (star → craft, in system units) at <paramref name="elapsed"/>.</summary>
        public Vec3d PositionAt(in Vec3d radial, double elapsed)
        {
            Vec3d direction = radial.Normalized;
            if (direction.SqrLength == 0.0)
            {
                // Degenerate bearing: any fixed direction beats a zero position, which would put the
                // craft inside the star.
                direction = new Vec3d(0.0, 0.0, 1.0);
            }

            return direction * DistanceAt(elapsed);
        }

        /// <summary>True once the glide has run its full duration.</summary>
        public bool IsComplete(double elapsed)
        {
            return elapsed >= Duration;
        }
    }
}
