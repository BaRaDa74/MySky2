namespace MySky2.Core.Systems
{
    /// <summary>
    /// The speed a planet or a moon allows, in the same radii as the drawn size (spec §6.5, §8).
    /// The craft is slowed from a few radii outside true size, and it keeps moving at the orbit
    /// radius, so it can still reach the surface in a later step.
    ///
    /// <para>
    /// The result is a fraction of the speed the craft would fly at, and it multiplies the system's
    /// existing speed scale. One path, no second cap: the fraction can only make the craft slower,
    /// and the wheel stays the number the player chose. The fraction is
    /// <see cref="SolarSystemConstants.BodyOrbitSpeedFraction"/> at the orbit band and 1 outside the
    /// brake radius.
    /// </para>
    ///
    /// <para>
    /// Every function is total: a zero radius or a NaN distance means "no limit", never an
    /// exception, and the result is always in <c>[BodyOrbitSpeedFraction, 1]</c>.
    /// </para>
    /// </summary>
    public static class BodySpeedLimit
    {
        /// <summary>The planet rule: it slows from 9.6 radii and holds at 2 radii.</summary>
        public static double Fraction(double distance, double trueRadius)
        {
            return Fraction(
                distance,
                trueRadius,
                SolarSystemConstants.BodyBrakeRadii,
                SolarSystemConstants.BodyOrbitRadii);
        }

        /// <summary>The moon rule: it slows from 19.2 moon radii and holds at 3.</summary>
        public static double MoonFraction(double distance, double trueRadius)
        {
            return Fraction(
                distance,
                trueRadius,
                SolarSystemConstants.MoonBrakeRadii,
                SolarSystemConstants.MoonOrbitRadii);
        }

        /// <summary>
        /// Speed fraction for a body of <paramref name="trueRadius"/> seen at
        /// <paramref name="distance"/>, in the same units: 1 outside <paramref name="brakeRadii"/>
        /// radii, a fall with the remaining distance past that, and
        /// <see cref="SolarSystemConstants.BodyOrbitSpeedFraction"/> at or inside
        /// <paramref name="orbitRadii"/> radii.
        /// </summary>
        public static double Fraction(
            double distance,
            double trueRadius,
            double brakeRadii,
            double orbitRadii)
        {
            double floor = SolarSystemConstants.BodyOrbitSpeedFraction;

            if (!(trueRadius > 0.0) || double.IsNaN(distance))
            {
                return 1.0;
            }

            if (!(brakeRadii > orbitRadii))
            {
                return 1.0;
            }

            double radii = distance / trueRadius;
            if (!(radii < brakeRadii))
            {
                return 1.0;
            }

            // The gap to the orbit, over the whole band: 1 at the brake radius, 0 at the orbit.
            double remaining = (radii - orbitRadii) * trueRadius;
            if (!(remaining > 0.0))
            {
                return floor;
            }

            double fraction = remaining / ((brakeRadii - orbitRadii) * trueRadius);
            if (fraction > 1.0)
            {
                fraction = 1.0;
            }

            // Map [0, 1] to [floor, 1], so the craft keeps moving at the orbit band.
            return floor + (1.0 - floor) * fraction;
        }
    }
}