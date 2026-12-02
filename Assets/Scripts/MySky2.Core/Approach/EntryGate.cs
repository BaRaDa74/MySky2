using System;
using MySky2.Core.Coordinates;
using MySky2.Core.Frames;
using MySky2.Core.Systems;

namespace MySky2.Core.Approach
{
    /// <summary>
    /// The pure predicate behind automatic entry (spec §7.2): the craft must be in galaxy space,
    /// inside the entry radius, and facing the star within a 30° cone.
    ///
    /// <para>
    /// The facing gate exists so entry is something the player does, not something that happens
    /// behind them: flying past a star with it over your shoulder should not capture the camera. There
    /// is no hysteresis — the HUD shows the angle, so the gate is explainable rather than mysterious.
    /// </para>
    /// </summary>
    public static class EntryGate
    {
        /// <summary>
        /// True when entry should fire. <paramref name="facingAngleDegrees"/> is the angle between the
        /// camera's forward axis and the direction to the star, both in galaxy axes.
        /// </summary>
        public static bool IsSatisfied(
            FrameKind frame,
            in StarApproach approach,
            double facingAngleDegrees)
        {
            if (frame != FrameKind.Galaxy)
            {
                return false;
            }

            if (!approach.HasStar)
            {
                return false;
            }

            // Negated comparison so NaN distance can never pass the gate.
            if (!(approach.Distance <= SolarSystemConstants.EntryDistanceGalaxy))
            {
                return false;
            }

            if (double.IsNaN(facingAngleDegrees))
            {
                return false;
            }

            return facingAngleDegrees <= SolarSystemConstants.EntryConeDegrees;
        }

        /// <summary>
        /// Angle between two directions, in degrees in [0, 180]. A zero-length input is reported as
        /// 180° — "not facing" — because there is no meaningful angle to compute and being inside the
        /// entry radius with no direction must not arm anything.
        /// </summary>
        public static double FacingAngleDegrees(in Vec3d forward, in Vec3d toStar)
        {
            Vec3d f = forward.Normalized;
            Vec3d d = toStar.Normalized;
            if (f.SqrLength == 0.0 || d.SqrLength == 0.0)
            {
                return 180.0;
            }

            double dot = f.X * d.X + f.Y * d.Y + f.Z * d.Z;
            if (dot > 1.0)
            {
                dot = 1.0;
            }
            else if (dot < -1.0)
            {
                dot = -1.0;
            }

            return Math.Acos(dot) * (180.0 / Math.PI);
        }
    }
}
