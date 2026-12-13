using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using MySky2.Core.Coordinates;
using MySky2.Core.Galaxy;

namespace MySky2.Core.Geography
{
    /// <summary>
    /// One planet's continents and the rule that turns a direction into land or sea (spec:
    /// planet-geography-spec.md). It is a pure function of its settings: the same settings always
    /// give the same geography, on any mesh, at any resolution, in any session.
    ///
    /// <para>
    /// The field is built in three parts. First, each landmass scores a sample by its stretched
    /// angular distance; the continent is the highest score. Second, three bands of gradient noise
    /// distort the score: a large band moves whole coastlines, a medium band makes bays, and a small
    /// band makes detail. Third, a domain warp moves the sample direction before anything is read,
    /// so the coastline bends instead of only wobbling. The sea level is solved once from the
    /// requested land coverage, on an equal-area set of directions.
    /// </para>
    ///
    /// <para>
    /// There is no latitude/longitude sampling anywhere, so there is no seam and no polar stretch.
    /// The only input to <see cref="Field"/> and <see cref="IsLand"/> is a unit direction.
    /// </para>
    /// </summary>
    public sealed class PlanetGeography
    {
        /// <summary>
        /// Directions used to solve the sea level for the requested coverage. 4,096 is enough for a
        /// coverage estimate inside 1% and costs a few milliseconds once per planet.
        /// </summary>
        public const int CoverageSampleCount = 4096;

        // Internal hash channels. They are separate from the layout channels on purpose: editing a
        // coastline number here can never change a planet's layout or its surface type.
        private const int PrimaryChannel = 0x40;
        private const int IslandChannel = 0x50;
        private const int WarpChannel = 0x60;

        private const double TwoPi = Math.PI * 2.0;
        private static readonly double GoldenAngle = Math.PI * (3.0 - Math.Sqrt(5.0));

        private readonly PlanetGeographySettings settings;
        private readonly Landmass[] landmasses;
        private readonly ReadOnlyCollection<Landmass> landmassesView;
        private readonly double seaLevel;
        private readonly uint noiseSeed;
        private readonly uint warpSeed;

        private PlanetGeography(
            PlanetGeographySettings settings,
            Landmass[] landmasses,
            double seaLevel)
        {
            this.settings = settings;
            this.landmasses = landmasses;
            landmassesView = new ReadOnlyCollection<Landmass>(landmasses);
            this.seaLevel = seaLevel;

            uint baseSeed = unchecked((uint)(settings.Seed ^ (settings.Seed >> 32)));
            noiseSeed = unchecked(baseSeed ^ 0xA511E9B3u);
            warpSeed = unchecked(baseSeed ^ 0x6D2B79F5u);
        }

        /// <summary>The settings this geography was built from, including the planet seed.</summary>
        public PlanetGeographySettings Settings
        {
            get { return settings; }
        }

        /// <summary>The continent field value where land starts. Solved from the requested coverage.</summary>
        public double SeaLevel
        {
            get { return seaLevel; }
        }

        /// <summary>1–8 continents, then the secondary islands, in the order they were drawn.</summary>
        public IReadOnlyList<Landmass> Landmasses
        {
            get { return landmassesView; }
        }

        /// <summary>
        /// Builds the planet for <paramref name="settings"/>. The sea level is solved once here, so
        /// every later sample is a cheap pure function.
        /// </summary>
        public static PlanetGeography Create(PlanetGeographySettings settings)
        {
            Landmass[] landmasses = BuildLandmasses(settings);
            double seaLevel = SolveSeaLevel(settings, landmasses);
            return new PlanetGeography(settings, landmasses, seaLevel);
        }

        /// <summary>
        /// The continent field at <paramref name="direction"/>: landmass influence plus multi-scale
        /// noise, after a domain warp. Higher is more land; <see cref="SeaLevel"/> is the coast.
        /// </summary>
        public double Field(in Vec3d direction)
        {
            return FieldAt(direction.Normalized, settings, landmasses, noiseSeed, warpSeed);
        }

        /// <summary>True when <paramref name="direction"/> is land.</summary>
        public bool IsLand(in Vec3d direction)
        {
            Vec3d d = direction.Normalized;
            return FieldAt(d, settings, landmasses, noiseSeed, warpSeed) > seaLevel;
        }

        private static double FieldAt(
            in Vec3d direction,
            in PlanetGeographySettings settings,
            Landmass[] landmasses,
            uint noiseSeed,
            uint warpSeed)
        {
            Vec3d d = direction.Normalized;
            if (d.SqrLength == 0.0)
            {
                return 0.0;
            }

            Vec3d warped = Warp(d, settings, warpSeed);

            double influence = Influence(warped, landmasses);
            double detail =
                settings.LargeAmplitude * GradientNoise3.Noise(warped * settings.LargeFrequency, noiseSeed) +
                settings.MediumAmplitude * GradientNoise3.Noise(warped * settings.MediumFrequency, noiseSeed + 1u) +
                settings.DetailAmplitude * GradientNoise3.Noise(warped * settings.DetailFrequency, noiseSeed + 2u);

            // Noise distorts the coast; far out at sea it fades, so the open ocean stays water.
            double shore = influence * 1.8;
            if (shore > 1.0)
            {
                shore = 1.0;
            }

            return influence + settings.Irregularity * detail * (0.16 + 0.84 * shore);
        }

        /// <summary>Moves the sample direction by a 3D noise offset, then puts it back on the sphere.</summary>
        private static Vec3d Warp(in Vec3d direction, in PlanetGeographySettings settings, uint warpSeed)
        {
            if (!(settings.WarpStrength > 0.0))
            {
                return direction;
            }

            double frequency = settings.LargeFrequency;
            var offset = new Vec3d(
                GradientNoise3.Noise(direction * frequency, warpSeed),
                GradientNoise3.Noise(direction * frequency, warpSeed + 1u),
                GradientNoise3.Noise(direction * frequency, warpSeed + 2u));

            Vec3d moved = direction + offset * (0.18 * settings.WarpStrength);
            Vec3d normal = moved.Normalized;
            return normal.SqrLength > 0.0 ? normal : direction;
        }

        /// <summary>The maximum landmass influence: 1 at a centre, 0 at the edge of the shape.</summary>
        private static double Influence(in Vec3d direction, Landmass[] landmasses)
        {
            double best = 0.0;

            for (int i = 0; i < landmasses.Length; i++)
            {
                Landmass mass = landmasses[i];

                double dot = Dot(direction, mass.Centre);
                if (dot > 1.0)
                {
                    dot = 1.0;
                }
                else if (dot < -1.0)
                {
                    dot = -1.0;
                }

                double angle = Math.Acos(dot);
                Vec3d tangent = direction - mass.Centre * dot;

                double along = 1.0;
                if (tangent.SqrLength > 1e-20)
                {
                    along = Dot(tangent.Normalized, mass.Axis);
                }

                // Area-preserving ellipse on the sphere: longer on the axis, shorter across it.
                double stretch = 1.0 + mass.Elongation;
                double across = 1.0 - along * along;
                if (across < 0.0)
                {
                    across = 0.0;
                }

                double first = angle * along / stretch;
                double second = angle * Math.Sqrt(across) * stretch;
                double distance = Math.Sqrt(first * first + second * second);

                double score = 1.0 - distance / mass.AngularRadius;
                if (score <= best)
                {
                    continue;
                }

                if (score > 1.0)
                {
                    score = 1.0;
                }

                best = score * score * (3.0 - 2.0 * score);
            }

            return best;
        }

        /// <summary>
        /// Chooses the sea level that gives the requested land coverage (spec §3.4). The samples are
        /// one equal-area Fibonacci set, offset and tilted by the seed, so neither a pole nor a
        /// meridian is over-weighted.
        /// </summary>
        private static double SolveSeaLevel(
            in PlanetGeographySettings settings,
            Landmass[] landmasses)
        {
            uint noiseSeed = unchecked((uint)(settings.Seed ^ (settings.Seed >> 32)) ^ 0xA511E9B3u);
            uint warpSeed = unchecked((uint)(settings.Seed ^ (settings.Seed >> 32)) ^ 0x6D2B79F5u);

            double azimuth = Unit(settings.Seed, PrimaryChannel, 3) * TwoPi;
            double tilt = Unit(settings.Seed, PrimaryChannel, 4) * TwoPi;

            var values = new double[CoverageSampleCount];
            for (int i = 0; i < values.Length; i++)
            {
                Vec3d point = SpherePoint(i, values.Length, azimuth, tilt);
                values[i] = FieldAt(point, settings, landmasses, noiseSeed, warpSeed);
            }

            Array.Sort(values);

            double position = (1.0 - settings.Coverage) * (values.Length - 1);
            int lower = (int)Math.Floor(position);
            if (lower < 0)
            {
                lower = 0;
            }

            int upper = lower + 1 < values.Length ? lower + 1 : values.Length - 1;
            double fraction = position - lower;

            return values[lower] + (values[upper] - values[lower]) * fraction;
        }

        private static Landmass[] BuildLandmasses(in PlanetGeographySettings settings)
        {
            ulong seed = settings.Seed;
            int primaryCount = settings.PrimaryCount;

            // A continent that covers coverage/count of the sphere has radius sqrt(4C/N).
            double baseRadius = Math.Sqrt(4.0 * settings.Coverage / primaryCount);
            double sizeFactor = 0.55 + 0.9 * settings.Size;
            double spacing = Math.Sqrt(4.0 * Math.PI / primaryCount);

            double azimuth = (Unit(seed, PrimaryChannel, 0) + settings.Rotation) * TwoPi;
            double tilt = Unit(seed, PrimaryChannel, 1) * TwoPi;

            var primaries = new Landmass[primaryCount];
            for (int i = 0; i < primaryCount; i++)
            {
                double y = 1.0 - 2.0 * (i + 0.5) / primaryCount;
                double ring = Math.Sqrt(Math.Max(0.0, 1.0 - y * y));
                double angle = GoldenAngle * i + azimuth;

                Vec3d centre = RotateX(
                    new Vec3d(Math.Cos(angle) * ring, y, Math.Sin(angle) * ring),
                    tilt);

                // Jitter each centre along a tangent so the pattern is not a clean spiral.
                double jitter = (Unit(seed, PrimaryChannel, 10 + i) - 0.5) * 0.6 * spacing;
                Vec3d tangent = Tangent(centre, Unit(seed, PrimaryChannel, 20 + i) * TwoPi);
                centre = (centre * Math.Cos(jitter) + tangent * Math.Sin(jitter)).Normalized;

                double radius = baseRadius * sizeFactor *
                                (0.72 + 0.56 * Unit(seed, PrimaryChannel, 30 + i));
                radius = Math.Max(0.02, radius);

                double stretch = settings.Elongation *
                                 (0.35 + 1.3 * Unit(seed, PrimaryChannel, 40 + i));
                if (stretch > 0.9)
                {
                    stretch = 0.9;
                }

                Vec3d axis = Tangent(centre, Unit(seed, PrimaryChannel, 50 + i) * TwoPi);

                primaries[i] = new Landmass(centre, radius, stretch, axis, false);
            }

            int islandCount = settings.IslandCount;
            if (islandCount == 0)
            {
                return primaries;
            }

            var all = new Landmass[primaryCount + islandCount];
            Array.Copy(primaries, all, primaryCount);

            for (int i = 0; i < islandCount; i++)
            {
                bool independent = Unit(seed, IslandChannel, i * 8) < 0.25;
                Vec3d centre;
                double radius;

                if (independent)
                {
                    centre = IndependentCentre(seed, i, primaries);
                    radius = baseRadius * sizeFactor *
                             (0.10 + 0.22 * Unit(seed, IslandChannel, i * 8 + 1));
                }
                else
                {
                    int parent = (int)(Unit(seed, IslandChannel, i * 8 + 2) * primaryCount);
                    if (parent >= primaryCount)
                    {
                        parent = primaryCount - 1;
                    }

                    Landmass host = primaries[parent];
                    double distance = host.AngularRadius *
                                      (0.75 + 1.1 * Unit(seed, IslandChannel, i * 8 + 3));
                    Vec3d offset = Tangent(host.Centre, Unit(seed, IslandChannel, i * 8 + 4) * TwoPi);
                    centre = (host.Centre * Math.Cos(distance) + offset * Math.Sin(distance)).Normalized;

                    radius = host.AngularRadius * (0.18 + 0.30 * Unit(seed, IslandChannel, i * 8 + 5)) *
                             (0.7 + 0.6 * settings.Size);
                }

                radius = Math.Max(0.008, radius);

                double stretch = settings.Elongation *
                                 (0.35 + 1.3 * Unit(seed, IslandChannel, i * 8 + 6));
                if (stretch > 0.9)
                {
                    stretch = 0.9;
                }

                Vec3d axis = Tangent(centre, Unit(seed, IslandChannel, i * 8 + 7) * TwoPi);

                all[primaryCount + i] = new Landmass(centre, radius, stretch, axis, true);
            }

            return all;
        }

        /// <summary>A small island group that does not hug a continent, but does avoid one.</summary>
        private static Vec3d IndependentCentre(ulong seed, int index, Landmass[] primaries)
        {
            Vec3d centre = RandomDirection(seed, index * 3);

            for (int attempt = 0; attempt < 8; attempt++)
            {
                bool clear = true;
                for (int p = 0; p < primaries.Length; p++)
                {
                    double dot = Math.Max(-1.0, Math.Min(1.0, Dot(centre, primaries[p].Centre)));
                    if (Math.Acos(dot) < primaries[p].AngularRadius * 1.1)
                    {
                        clear = false;
                        break;
                    }
                }

                if (clear)
                {
                    return centre;
                }

                centre = RandomDirection(seed, index * 3 + attempt + 1);
            }

            return centre;
        }

        private static Vec3d RandomDirection(ulong seed, int slot)
        {
            double z = 2.0 * Unit(seed, WarpChannel, slot * 2) - 1.0;
            double angle = TwoPi * Unit(seed, WarpChannel, slot * 2 + 1);
            double ring = Math.Sqrt(Math.Max(0.0, 1.0 - z * z));
            return new Vec3d(Math.Cos(angle) * ring, z, Math.Sin(angle) * ring);
        }

        /// <summary>An equal-area sphere point; the same set is used for the coverage estimate.</summary>
        private static Vec3d SpherePoint(int index, int count, double azimuth, double tilt)
        {
            double y = 1.0 - 2.0 * (index + 0.5) / count;
            double ring = Math.Sqrt(Math.Max(0.0, 1.0 - y * y));
            double angle = GoldenAngle * index + azimuth;
            return RotateX(new Vec3d(Math.Cos(angle) * ring, y, Math.Sin(angle) * ring), tilt);
        }

        private static Vec3d Tangent(in Vec3d centre, double angle)
        {
            PlanetProjection.Basis(centre, out Vec3d east, out Vec3d north);
            return (east * Math.Cos(angle) + north * Math.Sin(angle)).Normalized;
        }

        private static Vec3d RotateX(in Vec3d point, double angle)
        {
            double cos = Math.Cos(angle);
            double sin = Math.Sin(angle);
            return new Vec3d(
                point.X,
                point.Y * cos - point.Z * sin,
                point.Y * sin + point.Z * cos);
        }

        private static double Dot(in Vec3d a, in Vec3d b)
        {
            return a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        }

        /// <summary>One hash channel of the planet seed to [0, 1).</summary>
        private static double Unit(ulong seed, int channel, int index)
        {
            unchecked
            {
                ulong h = HashMix.Mix64(
                    seed +
                    (ulong)channel * 0x9E3779B97F4A7C15UL +
                    (ulong)index * 0xD6E8FEB86659FD93UL);
                return HashToUnit.FromHash(h);
            }
        }
    }
}
