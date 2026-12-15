using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using MySky2.Core.Coordinates;
using MySky2.Core.Galaxy;

namespace MySky2.Core.Systems
{
    /// <summary>
    /// A star's system as pure data (spec §6): the star's spectral class, the planet count, and one
    /// orbit radius, phase, position and body radius per planet. A system is a function of
    /// <c>(galaxySeed, StarId)</c> and nothing else — no RNG object, no time, no scene state — so the
    /// same star is the same system on every visit and in every session (D16).
    ///
    /// <para>
    /// The exit test and the star-distance clamp live here too, because they are the two pure
    /// functions the state machine needs and neither belongs in a renderer.
    /// </para>
    /// </summary>
    public sealed class SolarSystemLayout
    {
        // Hash channels, following the TestSystem pattern (spec §6.1). 0x24 is the system yaw; the
        // planet colour is the planet index, so no channel is needed for it. 0x25–0x28 are the moons
        // (spec §6.4), keyed by a slot number so every moon has its own values.
        private const ulong OrbitAngleChannel = 0x21;
        private const ulong PlanetRadiusChannel = 0x22;
        private const ulong PlanetCountChannel = 0x23;
        private const ulong YawChannel = 0x24;
        private const ulong MoonCountChannel = 0x25;
        private const ulong MoonPhaseChannel = 0x26;
        private const ulong MoonOrbitChannel = 0x27;
        private const ulong MoonRadiusChannel = 0x28;

        // The planet's land and sea seed, and its surface type. They are separate channels on
        // purpose: changing the surface rule can never change a coastline (spec §6.3).
        private const ulong GeographyChannel = 0x29;
        private const ulong SurfaceChannel = 0x2A;

        /// <summary>Share of planets that are Earth-like before the at-least-one rule.</summary>
        private const double EarthLikeChance = 0.5;

        /// <summary>Mixer constant from spec §6.1; any odd bijection would do, this one is fixed.</summary>
        private const ulong StarMixConstant = 0xD6E8FEB86659FD93UL;

        private readonly SolarPlanet[] planets;
        private readonly ReadOnlyCollection<SolarPlanet> planetsView;

        private SolarSystemLayout(
            ulong systemSeed,
            SpectralClass spectral,
            double yaw,
            SolarPlanet[] planets)
        {
            SystemSeed = systemSeed;
            Spectral = spectral;
            Yaw = yaw;
            this.planets = planets;
            planetsView = new ReadOnlyCollection<SolarPlanet>(planets);
        }

        /// <summary>The mixed seed every channel of this system is drawn from.</summary>
        public ulong SystemSeed { get; }

        /// <summary>The star's spectral class, which is also its body colour.</summary>
        public SpectralClass Spectral { get; }

        /// <summary>Radians. The system frame's yaw in the galaxy; also orients the orbits.</summary>
        public double Yaw { get; }

        /// <summary>3–5 planets, ordered by increasing orbit radius.</summary>
        public IReadOnlyList<SolarPlanet> Planets
        {
            get { return planetsView; }
        }

        /// <summary>
        /// The system's seed: a fixed mix of the galaxy seed and the star's cell. Different stars in
        /// the same neighbourhood mix differently, and the same pair always mixes identically.
        /// </summary>
        public static ulong SeedFor(ulong galaxySeed, in StarId star)
        {
            unchecked
            {
                ulong cell = (ulong)(uint)star.Cell.GetHashCode();
                return HashMix.Mix64(galaxySeed ^ (cell * StarMixConstant));
            }
        }

        /// <summary>Builds the layout for <paramref name="star"/> in the galaxy seeded by <paramref name="galaxySeed"/>.</summary>
        public static SolarSystemLayout Create(ulong galaxySeed, in StarData star)
        {
            ulong seed = SeedFor(galaxySeed, star.Id);

            int span = SolarSystemConstants.PlanetCountMax - SolarSystemConstants.PlanetCountMin + 1;
            int count = SolarSystemConstants.PlanetCountMin + (int)(Unit(seed, PlanetCountChannel, 0) * span);
            if (count > SolarSystemConstants.PlanetCountMax)
            {
                count = SolarSystemConstants.PlanetCountMax;
            }

            // Surface rolls first, so the at-least-one rule can fall back to the least likely planet.
            double[] surfaceRolls = new double[count];
            bool anyEarthLike = false;
            int lowestRoll = 0;
            for (int i = 0; i < count; i++)
            {
                surfaceRolls[i] = Unit(seed, SurfaceChannel, i);
                if (surfaceRolls[i] < EarthLikeChance)
                {
                    anyEarthLike = true;
                }

                if (surfaceRolls[i] < surfaceRolls[lowestRoll])
                {
                    lowestRoll = i;
                }
            }

            // Every system shows at least one Earth-like planet, so a visit can see the feature.
            if (!anyEarthLike)
            {
                surfaceRolls[lowestRoll] = 0.0;
            }

            var planets = new SolarPlanet[count];
            for (int i = 0; i < count; i++)
            {
                double orbit = SolarSystemConstants.OrbitRadiusFirst + i * SolarSystemConstants.OrbitRadiusStep;
                if (orbit > SolarSystemConstants.OrbitRadiusMax)
                {
                    orbit = SolarSystemConstants.OrbitRadiusMax;
                }

                double phase = Unit(seed, OrbitAngleChannel, i) * 2.0 * Math.PI;
                double radius = SolarSystemConstants.PlanetRadiusMin +
                                Unit(seed, PlanetRadiusChannel, i) *
                                (SolarSystemConstants.PlanetRadiusMax - SolarSystemConstants.PlanetRadiusMin);

                var position = new Vec3d(
                    orbit * Math.Cos(phase),
                    0.0,
                    orbit * Math.Sin(phase));

                planets[i] = new SolarPlanet(
                    i,
                    orbit,
                    phase,
                    position,
                    radius,
                    GeographySeedFor(seed, i),
                    surfaceRolls[i] < EarthLikeChance ? PlanetSurface.EarthLike : PlanetSurface.Barren,
                    CreateMoons(seed, i, radius));
            }

            return new SolarSystemLayout(
                seed,
                star.Spectral,
                Unit(seed, YawChannel, 0) * 2.0 * Math.PI,
                planets);
        }

        /// <summary>
        /// The land and sea seed of one planet: a pure mix of the system seed, the fixed geography
        /// channel and the planet index. Nothing about the surface type is an input, so a change to
        /// the surface rule cannot regenerate existing geography.
        /// </summary>
        public static ulong GeographySeedFor(ulong systemSeed, int planetIndex)
        {
            unchecked
            {
                return HashMix.Mix64(
                    systemSeed +
                    GeographyChannel * 0x9E3779B97F4A7C15UL +
                    (ulong)planetIndex * 0xD6E8FEB86659FD93UL);
            }
        }

        /// <summary>
        /// Builds one planet's moons (spec §6.4). The count is drawn from a single roll so the layout is
        /// stable: 35% of planets have none, 45% have one and 20% have two. Every moon orbit is 4–10
        /// planet radii out and every moon is 0.12–0.30 of its planet's radius, which keeps a moon
        /// outside its planet at every drawn scale, because both are multiplied by the planet's factor.
        /// </summary>
        private static SolarMoon[] CreateMoons(ulong seed, int planetIndex, double planetRadius)
        {
            double roll = Unit(seed, MoonCountChannel, planetIndex);
            int count = roll < 0.35 ? 0 : (roll < 0.80 ? 1 : 2);

            if (count == 0)
            {
                return System.Array.Empty<SolarMoon>();
            }

            var moons = new SolarMoon[count];
            for (int m = 0; m < count; m++)
            {
                // A slot per planet-and-moon pair, so sister moons never share their numbers.
                int slot = planetIndex * SolarSystemConstants.MoonCountMax + m;

                double phase = Unit(seed, MoonPhaseChannel, slot) * 2.0 * Math.PI;
                double orbit = planetRadius * (SolarSystemConstants.MoonOrbitMinRadii +
                                               Unit(seed, MoonOrbitChannel, slot) *
                                               (SolarSystemConstants.MoonOrbitMaxRadii -
                                                SolarSystemConstants.MoonOrbitMinRadii));
                double radius = planetRadius * (SolarSystemConstants.MoonRadiusMinFraction +
                                                Unit(seed, MoonRadiusChannel, slot) *
                                                (SolarSystemConstants.MoonRadiusMaxFraction -
                                                 SolarSystemConstants.MoonRadiusMinFraction));

                var offset = new Vec3d(
                    orbit * Math.Cos(phase),
                    0.0,
                    orbit * Math.Sin(phase));

                moons[m] = new SolarMoon(m, orbit, phase, offset, radius);
            }

            return moons;
        }

        /// <summary>
        /// True once the craft is on or outside the exit ellipsoid (spec §7.5):
        /// <c>(x/500,000)² + (y/50,000)² + (z/500,000)² &gt;= 1</c>, in system units.
        /// </summary>
        public static bool IsOutsideExitVolume(in Vec3d systemPosition)
        {
            double x = systemPosition.X / SolarSystemConstants.ExitRadiusXZ;
            double y = systemPosition.Y / SolarSystemConstants.ExitRadiusY;
            double z = systemPosition.Z / SolarSystemConstants.ExitRadiusXZ;
            return x * x + y * y + z * z >= 1.0;
        }

        /// <summary>
        /// Holds the craft outside the star's mesh: below <see cref="SolarSystemConstants.MinStarDistance"/>
        /// the distance is raised to it, keeping the direction. A craft exactly at the origin is pushed
        /// along +X, which is an arbitrary but stable choice; it cannot happen by flying.
        /// </summary>
        public static Vec3d ClampToMinStarDistance(in Vec3d systemPosition)
        {
            double min = SolarSystemConstants.MinStarDistance;
            double sqr = systemPosition.SqrLength;
            if (!(sqr < min * min))
            {
                return systemPosition;
            }

            Vec3d direction = systemPosition.Normalized;
            if (direction.SqrLength == 0.0)
            {
                return new Vec3d(min, 0.0, 0.0);
            }

            return direction * min;
        }

        /// <summary>
        /// The body whose surface is nearest to the craft, as a distance from its surface
        /// (spec: landing-spec.md §1). Planets and moons are tested; the star never is. A moon that
        /// the craft is above is therefore nearer than its planet.
        ///
        /// <para>
        /// <paramref name="radiusKm"/> is the body's physical radius in kilometres: a planet is
        /// <see cref="SolarSystemConstants.PlanetRadiusKm"/>, and a moon is that times its radius
        /// fraction of its planet.
        /// </para>
        /// </summary>
        public bool TryGetNearestBody(
            in Vec3d systemPosition,
            out Vec3d centre,
            out double radius,
            out double radiusKm)
        {
            bool found = false;
            double best = 0.0;
            centre = Vec3d.Zero;
            radius = 0.0;
            radiusKm = 0.0;

            for (int i = 0; i < planets.Length; i++)
            {
                SolarPlanet planet = planets[i];
                Consider(
                    planet.Position,
                    planet.Radius,
                    SolarSystemConstants.PlanetRadiusKm,
                    systemPosition,
                    ref found,
                    ref best,
                    ref centre,
                    ref radius,
                    ref radiusKm);

                for (int m = 0; m < planet.Moons.Count; m++)
                {
                    SolarMoon moon = planet.Moons[m];
                    double moonKm = SolarSystemConstants.PlanetRadiusKm * (moon.Radius / planet.Radius);
                    Consider(
                        planet.Position + moon.Offset,
                        moon.Radius,
                        moonKm,
                        systemPosition,
                        ref found,
                        ref best,
                        ref centre,
                        ref radius,
                        ref radiusKm);
                }
            }

            return found;
        }

        /// <summary>
        /// Holds the craft at least <see cref="SolarSystemConstants.BodyMinStandoffRadii"/> radii, or
        /// <see cref="SolarSystemConstants.BodyMinStandoffSystemUnits"/>, from a body's centre. The
        /// direction is kept, so the craft slides along the surface instead of stopping dead.
        /// </summary>
        public static Vec3d ClampToBodyStandoff(in Vec3d systemPosition, in Vec3d bodyCentre, double bodyRadius)
        {
            double min = bodyRadius * SolarSystemConstants.BodyMinStandoffRadii;
            if (min < SolarSystemConstants.BodyMinStandoffSystemUnits)
            {
                min = SolarSystemConstants.BodyMinStandoffSystemUnits;
            }

            Vec3d offset = systemPosition - bodyCentre;
            if (!(offset.SqrLength < min * min))
            {
                return systemPosition;
            }

            Vec3d direction = offset.Normalized;
            if (direction.SqrLength == 0.0)
            {
                direction = new Vec3d(0.0, 0.0, 1.0);
            }

            return bodyCentre + direction * min;
        }

        /// <summary>
        /// True while the craft is close enough to a body to enter its planet space
        /// (spec: landing-spec.md §1). The craft enters and leaves at the same distance; the small
        /// tolerance stops a boundary rounding from missing the door.
        /// </summary>
        public static bool IsAtPlanetSpaceDoor(double distanceFromCentre, double bodyRadius)
        {
            return distanceFromCentre <= bodyRadius * SolarSystemConstants.PlanetSpaceEnterRadii * (1.0 + 1e-9);
        }

        /// <summary>
        /// True once the craft is far enough from a body to leave its surface space. The eye height
        /// sets a floor, so a moon smaller than the eye height can still be left.
        /// </summary>
        public static bool IsOutsideSurfaceDoor(double distanceFromCentre, double bodyRadius)
        {
            double exit = bodyRadius * SolarSystemConstants.SurfaceExitRadii;
            double clear = bodyRadius + SolarSystemConstants.SurfaceEyeHeight * 1.5;
            if (clear > exit)
            {
                exit = clear;
            }

            return distanceFromCentre > exit;
        }

        /// <summary>One candidate body in <see cref="TryGetNearestBody"/>: nearest surface wins.</summary>
        private static void Consider(
            in Vec3d position,
            double bodyRadius,
            double bodyRadiusKm,
            in Vec3d systemPosition,
            ref bool found,
            ref double best,
            ref Vec3d centre,
            ref double radius,
            ref double radiusKm)
        {
            double distance = Vec3d.Distance(systemPosition, position) - bodyRadius;
            if (found && !(distance < best))
            {
                return;
            }

            found = true;
            best = distance;
            centre = position;
            radius = bodyRadius;
            radiusKm = bodyRadiusKm;
        }

        /// <summary>
        /// Fraction of viewport height the star subtends at the standoff, for a given vertical FOV
        /// (spec §5.4): <c>atan(R / d) / tan(fovY / 2)</c>.
        /// </summary>
        public static double StarScreenFraction(double fovYDegrees)
        {
            double halfFov = fovYDegrees * 0.5 * (Math.PI / 180.0);
            if (!(halfFov > 0.0) || halfFov >= Math.PI * 0.5)
            {
                return 0.0;
            }

            return Math.Atan(SolarSystemConstants.StarVisualRadius / SolarSystemConstants.StandoffSystem) /
                   Math.Tan(halfFov);
        }

        /// <summary>
        /// The standoff that would make a star of <see cref="SolarSystemConstants.StarVisualRadius"/>
        /// cover <paramref name="fraction"/> of the viewport: the inverse of
        /// <see cref="StarScreenFraction"/>. Used to check that the constant pair really frames the
        /// star at 30%, not to set it at runtime.
        /// </summary>
        public static double StandoffForScreenFraction(double fraction, double fovYDegrees)
        {
            double halfFov = fovYDegrees * 0.5 * (Math.PI / 180.0);
            if (!(fraction > 0.0) || !(halfFov > 0.0) || halfFov >= Math.PI * 0.5)
            {
                return 0.0;
            }

            double angle = fraction * Math.Tan(halfFov);
            if (angle >= Math.PI * 0.5)
            {
                return 0.0;
            }

            return SolarSystemConstants.StarVisualRadius / Math.Tan(angle);
        }

        /// <summary>
        /// System units per second for a wheel setting (spec §8). The wheel number is the player's
        /// feel number, so the same wheel value is one tenth of the frame-consistent speed.
        /// </summary>
        public static double SystemUnitsPerSecond(double wheelUnitsPerSecond)
        {
            return wheelUnitsPerSecond * SolarSystemConstants.SystemSpeedPerWheelUnit;
        }

        /// <summary>One hash channel to [0, 1); the only source of variation in a system.</summary>
        private static double Unit(ulong seed, ulong channel, int index)
        {
            unchecked
            {
                ulong h = HashMix.Mix64(
                    seed + channel * 0x9E3779B97F4A7C15UL + (ulong)index * 0xD6E8FEB86659FD93UL);
                return HashToUnit.FromHash(h);
            }
        }
    }
}
