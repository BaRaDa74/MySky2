namespace MySky2.Core.Systems
{
    /// <summary>
    /// The distance scale that fakes planetary size (spec §6.5): a body is drawn at its true radius
    /// close up, shrinks as it gets farther, and never gets smaller than a fixed fraction of its true
    /// radius, so a distant body is still a visible point.
    ///
    /// <para>
    /// The factor is 1 inside <c>nearRadii</c> body radii. Past that it falls with the distance, and it
    /// stops at <c>farScale</c>, which is below 1 on purpose: real sizes would make a body a few pixels
    /// across from across the system, so the floor is a small lie that keeps it findable, not a large
    /// one that makes it look close.
    /// </para>
    ///
    /// <para>
    /// Planets and moons do not share the numbers. A moon is a small fraction of its planet, so it
    /// keeps true size over a longer run (<see cref="SolarSystemConstants.MoonNearRadii"/>) and its
    /// floor is half the planet's (<see cref="SolarSystemConstants.MoonFarVisualScale"/>): far from the
    /// craft a moon is drawn at half its true fraction of the planet, and a craft close to the moon
    /// sees it at true size.
    /// </para>
    ///
    /// <para>
    /// This is deliberately a pure function of numbers: the renderer calls it once per body per frame,
    /// and a moon's distance is measured to the moon itself, never to its planet.
    /// </para>
    /// </summary>
    public static class BodyVisualScale
    {
        /// <summary>The planet rule: true size inside 8 radii, no smaller than 0.4x true.</summary>
        public static double Factor(double trueRadius, double distance)
        {
            return Factor(
                trueRadius,
                distance,
                SolarSystemConstants.BodyNearRadii,
                SolarSystemConstants.BodyFarVisualScale);
        }

        /// <summary>The moon rule: true size inside 16 radii, no smaller than 0.2x true.</summary>
        public static double MoonFactor(double trueRadius, double distance)
        {
            return Factor(
                trueRadius,
                distance,
                SolarSystemConstants.MoonNearRadii,
                SolarSystemConstants.MoonFarVisualScale);
        }

        /// <summary>
        /// Multiplier for a body of <paramref name="trueRadius"/> seen at <paramref name="distance"/>,
        /// in the same units: 1 within <paramref name="nearRadii"/> radii, falling with the distance,
        /// and never below <paramref name="farScale"/>.
        /// </summary>
        public static double Factor(double trueRadius, double distance, double nearRadii, double farScale)
        {
            if (!(trueRadius > 0.0) || double.IsNaN(distance))
            {
                return 1.0;
            }

            // Radii away from the body. One radius away is true size, eight radii away is one eighth
            // of the near-band size, and the floor takes over from there.
            double radii = distance / trueRadius;
            if (!(radii > nearRadii))
            {
                return 1.0;
            }

            double factor = nearRadii / radii;
            return factor > farScale ? factor : farScale;
        }

        /// <summary>The radius to draw for a planet: the true radius times <see cref="Factor"/>.</summary>
        public static double VisualRadius(double trueRadius, double distance)
        {
            return trueRadius * Factor(trueRadius, distance);
        }

        /// <summary>The radius to draw for a moon: the true radius times <see cref="MoonFactor"/>.</summary>
        public static double MoonVisualRadius(double trueRadius, double distance)
        {
            return trueRadius * MoonFactor(trueRadius, distance);
        }
    }
}
