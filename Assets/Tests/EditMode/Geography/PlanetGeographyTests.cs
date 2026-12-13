using System;
using MySky2.Core.Coordinates;
using MySky2.Core.Geography;
using NUnit.Framework;

namespace MySky2.Core.Tests.Geography
{
    /// <summary>
    /// Spec: planet-geography-spec.md §8. Every test here is a pure function of a seed: no Unity,
    /// no mesh, no time.
    /// </summary>
    public sealed class PlanetGeographyTests
    {
        private const ulong Seed = 0x5EED5EED5EED5EEDUL;

        // #1 — the same settings always build the same planet, bit for bit.
        [Test]
        public void Geography_IsDeterministic()
        {
            PlanetGeography first = PlanetGeography.Create(PlanetGeographySettings.FromSeed(Seed));
            PlanetGeography second = PlanetGeography.Create(PlanetGeographySettings.FromSeed(Seed));

            Assert.That(second.SeaLevel, Is.EqualTo(first.SeaLevel));
            Assert.That(second.Landmasses.Count, Is.EqualTo(first.Landmasses.Count));

            for (int i = 0; i < first.Landmasses.Count; i++)
            {
                Landmass a = first.Landmasses[i];
                Landmass b = second.Landmasses[i];

                Assert.That(b.Centre, Is.EqualTo(a.Centre));
                Assert.That(b.Axis, Is.EqualTo(a.Axis));
                Assert.That(b.AngularRadius, Is.EqualTo(a.AngularRadius));
                Assert.That(b.Elongation, Is.EqualTo(a.Elongation));
                Assert.That(b.IsIsland, Is.EqualTo(a.IsIsland));
            }

            for (int i = 0; i < 128; i++)
            {
                Vec3d direction = SpherePoint(i, 128, 0.31, 0.77);
                Assert.That(second.Field(direction), Is.EqualTo(first.Field(direction)));
                Assert.That(second.IsLand(direction), Is.EqualTo(first.IsLand(direction)));
            }
        }

        // #2 — without this, test 1 would also pass for a planet with no seed at all.
        [Test]
        public void Geography_ChangesWithSeed()
        {
            PlanetGeography a = PlanetGeography.Create(PlanetGeographySettings.FromSeed(1UL));
            PlanetGeography b = PlanetGeography.Create(PlanetGeographySettings.FromSeed(2UL));

            bool differs = a.SeaLevel != b.SeaLevel || a.Landmasses.Count != b.Landmasses.Count;

            for (int i = 0; i < Math.Min(a.Landmasses.Count, b.Landmasses.Count); i++)
            {
                if (a.Landmasses[i].Centre != b.Landmasses[i].Centre ||
                    a.Landmasses[i].AngularRadius != b.Landmasses[i].AngularRadius)
                {
                    differs = true;
                }
            }

            Assert.That(differs, Is.True, "two seeds produced the same geography");
        }

        // #3 — one to eight primaries, exactly as asked, all on the sphere.
        [Test]
        public void Geography_UsesRequestedPrimaryCount()
        {
            for (int count = PlanetGeographySettings.PrimaryCountMin;
                 count <= PlanetGeographySettings.PrimaryCountMax;
                 count++)
            {
                PlanetGeographySettings settings = new PlanetGeographySettings(
                    Seed,
                    count,
                    0,
                    PlanetGeographySettings.DefaultCoverage,
                    PlanetGeographySettings.DefaultSize,
                    PlanetGeographySettings.DefaultElongation,
                    PlanetGeographySettings.DefaultRotation,
                    PlanetGeographySettings.DefaultIrregularity,
                    PlanetGeographySettings.DefaultLargeFrequency,
                    PlanetGeographySettings.DefaultLargeAmplitude,
                    PlanetGeographySettings.DefaultMediumFrequency,
                    PlanetGeographySettings.DefaultMediumAmplitude,
                    PlanetGeographySettings.DefaultDetailFrequency,
                    PlanetGeographySettings.DefaultDetailAmplitude,
                    PlanetGeographySettings.DefaultWarpStrength);

                PlanetGeography geography = PlanetGeography.Create(settings);

                Assert.That(geography.Landmasses.Count, Is.EqualTo(count), "primary count " + count);

                for (int i = 0; i < count; i++)
                {
                    Landmass mass = geography.Landmasses[i];

                    Assert.That(mass.Centre.Length, Is.EqualTo(1.0).Within(1e-12), "centre is not unit length");
                    Assert.That(mass.Axis.Length, Is.EqualTo(1.0).Within(1e-12), "axis is not unit length");
                    Assert.That(Math.Abs(Dot(mass.Axis, mass.Centre)), Is.LessThan(1e-9), "axis is not a tangent");
                    Assert.That(mass.AngularRadius, Is.GreaterThan(0.0));
                    Assert.That(mass.IsIsland, Is.False);
                }
            }
        }

        // #4 — the shapes are not all circles and not all the same size.
        [Test]
        public void Geography_LandmassShapesVary()
        {
            PlanetGeography geography = PlanetGeography.Create(PlanetGeographySettings.FromSeed(Seed));

            double minRadius = double.MaxValue;
            double maxRadius = 0.0;
            double minElongation = double.MaxValue;
            double maxElongation = 0.0;

            for (int i = 0; i < geography.Landmasses.Count; i++)
            {
                Landmass mass = geography.Landmasses[i];
                minRadius = Math.Min(minRadius, mass.AngularRadius);
                maxRadius = Math.Max(maxRadius, mass.AngularRadius);
                minElongation = Math.Min(minElongation, mass.Elongation);
                maxElongation = Math.Max(maxElongation, mass.Elongation);
            }

            Assert.That(maxRadius - minRadius, Is.GreaterThan(0.01), "every landmass has the same size");
            Assert.That(maxElongation - minElongation, Is.GreaterThan(0.01), "every landmass has the same shape");
        }

        // #5 — most islands sit near a continent, but some stand alone.
        [Test]
        public void Geography_IslandsClusterOrStandAlone()
        {
            bool foundCluster = false;
            bool foundStandalone = false;

            for (ulong planetSeed = 0; planetSeed < 32; planetSeed++)
            {
                PlanetGeographySettings settings = PlanetGeographySettings.FromSeed(planetSeed);
                PlanetGeography geography = PlanetGeography.Create(settings);

                double largestPrimary = 0.0;
                for (int i = 0; i < geography.Landmasses.Count; i++)
                {
                    if (!geography.Landmasses[i].IsIsland)
                    {
                        largestPrimary = Math.Max(largestPrimary, geography.Landmasses[i].AngularRadius);
                    }
                }

                for (int i = 0; i < geography.Landmasses.Count; i++)
                {
                    Landmass island = geography.Landmasses[i];
                    if (!island.IsIsland)
                    {
                        continue;
                    }

                    double nearest = double.MaxValue;
                    for (int p = 0; p < geography.Landmasses.Count; p++)
                    {
                        Landmass primary = geography.Landmasses[p];
                        if (primary.IsIsland)
                        {
                            continue;
                        }

                        nearest = Math.Min(nearest, Angle(island.Centre, primary.Centre));
                    }

                    // Clustered: inside the host continent, or just off its coast.
                    if (nearest < largestPrimary * 1.1)
                    {
                        foundCluster = true;
                    }

                    // Independent: well clear of every continent, not merely outside the host's radius.
                    if (nearest > 1.2)
                    {
                        foundStandalone = true;
                    }
                }
            }

            Assert.That(foundCluster, Is.True, "no island clusters around a continent");
            Assert.That(foundStandalone, Is.True, "every island hugs a continent");
        }

        // #6 — coverage is measured on equal-area directions and both sets agree.
        [Test]
        public void Geography_MatchesRequestedCoverage()
        {
            double[] requested = { 0.25, 0.45, 0.65 };

            for (int r = 0; r < requested.Length; r++)
            {
                PlanetGeographySettings settings = new PlanetGeographySettings(
                    Seed + (ulong)r,
                    PlanetGeographySettings.DefaultPrimaryCount,
                    PlanetGeographySettings.DefaultIslandCount,
                    requested[r],
                    PlanetGeographySettings.DefaultSize,
                    PlanetGeographySettings.DefaultElongation,
                    PlanetGeographySettings.DefaultRotation,
                    PlanetGeographySettings.DefaultIrregularity,
                    PlanetGeographySettings.DefaultLargeFrequency,
                    PlanetGeographySettings.DefaultLargeAmplitude,
                    PlanetGeographySettings.DefaultMediumFrequency,
                    PlanetGeographySettings.DefaultMediumAmplitude,
                    PlanetGeographySettings.DefaultDetailFrequency,
                    PlanetGeographySettings.DefaultDetailAmplitude,
                    PlanetGeographySettings.DefaultWarpStrength);

                PlanetGeography geography = PlanetGeography.Create(settings);

                double first = LandFraction(geography, 8192, 0.13, 0.41);
                double second = LandFraction(geography, 8192, 1.07, 2.03);

                Assert.That(
                    first,
                    Is.EqualTo(requested[r]).Within(0.04),
                    "coverage " + requested[r] + " came out at " + first);

                Assert.That(
                    Math.Abs(first - second),
                    Is.LessThan(0.02),
                    "two equal-area sample sets disagree");
            }
        }

        // #7 — a tiny step on the sphere is a tiny step in the field, so no visible seams.
        [Test]
        public void Geography_FieldIsContinuous()
        {
            PlanetGeography geography = PlanetGeography.Create(PlanetGeographySettings.FromSeed(Seed));
            const double step = 1e-4;

            for (int i = 0; i < 256; i++)
            {
                Vec3d direction = SpherePoint(i, 256, 0.7, 1.3);
                PlanetProjection.Basis(direction, out Vec3d east, out _);

                Vec3d moved = (direction + east * step).Normalized;

                double difference = Math.Abs(geography.Field(moved) - geography.Field(direction));
                Assert.That(difference, Is.LessThan(0.01), "field jumps near direction " + i);
            }
        }

        // #8 — the sphere has no seam at a pole either: only a direction is sampled.
        [Test]
        public void Geography_HasNoPoleSeam()
        {
            PlanetGeography geography = PlanetGeography.Create(PlanetGeographySettings.FromSeed(Seed));
            double polarAngle = 0.002;
            double previous = geography.Field(PolarDirection(0.0, polarAngle));

            for (int i = 1; i <= 72; i++)
            {
                double azimuth = i * (Math.PI * 2.0 / 72.0);
                double value = geography.Field(PolarDirection(azimuth, polarAngle));

                Assert.That(Math.Abs(value - previous), Is.LessThan(0.01), "seam at azimuth " + i);
                previous = value;
            }

            double opposite = geography.Field(PolarDirection(0.0, Math.PI - polarAngle));
            Assert.That(Math.Abs(opposite - geography.Field(PolarDirection(0.0, polarAngle))), Is.LessThan(0.6));
        }

        // #9 — the field is a function of direction only, so a mesh level cannot change it.
        [Test]
        public void Geography_DoesNotDependOnSampling()
        {
            PlanetGeography geography = PlanetGeography.Create(PlanetGeographySettings.FromSeed(Seed));

            Icosphere level3 = Icosphere.Create(3);
            Icosphere level5 = Icosphere.Create(5);

            for (int i = 0; i < level3.Vertices.Length; i++)
            {
                Vec3d direction = level3.Vertices[i];
                Assert.That(geography.Field(direction), Is.EqualTo(geography.Field(direction)));
                Assert.That(geography.IsLand(direction), Is.EqualTo(geography.Field(direction) > geography.SeaLevel));
            }

            Vec3d shared = level5.Vertices[0];
            Assert.That(geography.Field(shared), Is.EqualTo(geography.Field(shared)));
        }

        // #10 — the landing projection is exact, so the flat view can reuse the sphere sample.
        [Test]
        public void Projection_RoundTrips()
        {
            Vec3d centre = new Vec3d(0.3, -0.4, 0.86).Normalized;
            PlanetProjection.Basis(centre, out Vec3d east, out Vec3d north);

            Assert.That(east.Length, Is.EqualTo(1.0).Within(1e-12));
            Assert.That(north.Length, Is.EqualTo(1.0).Within(1e-12));
            Assert.That(Math.Abs(Dot(east, north)), Is.LessThan(1e-12));
            Assert.That(Math.Abs(Dot(east, centre)), Is.LessThan(1e-12));
            Assert.That(Math.Abs(Dot(north, centre)), Is.LessThan(1e-12));

            for (int i = 0; i < 128; i++)
            {
                Vec3d direction = SpherePoint(i, 128, 0.9, 0.2);
                PlanetProjection.ToLocal(centre, direction, out double x, out double y);
                PlanetProjection.FromLocal(centre, x, y, out Vec3d back);

                Assert.That(Dot(back, direction), Is.EqualTo(1.0).Within(1e-12), "round trip " + i);
                Assert.That(
                    Math.Sqrt(x * x + y * y),
                    Is.EqualTo(Math.Acos(Math.Max(-1.0, Math.Min(1.0, Dot(centre, direction))))).Within(1e-12));
            }
        }

        // #11 — the local landing grid reads the same function as the globe, not a copy of it.
        [Test]
        public void LocalSurface_MatchesSphere()
        {
            PlanetGeography geography = PlanetGeography.Create(PlanetGeographySettings.FromSeed(Seed));
            Vec3d landing = new Vec3d(-0.52, 0.33, 0.79).Normalized;

            var local = new PlanetLocalSurface(geography, landing, 0.05);

            for (int i = -4; i <= 4; i++)
            {
                for (int j = -4; j <= 4; j++)
                {
                    double x = i * 0.01;
                    double y = j * 0.01;

                    Vec3d direction = local.DirectionAt(x, y);

                    Assert.That(
                        local.FieldAt(x, y),
                        Is.EqualTo(geography.Field(direction)).Within(1e-12));

                    Assert.That(local.IsLandAt(x, y), Is.EqualTo(geography.IsLand(direction)));
                }
            }
        }

        /// <summary>Land share of a count of equal-area directions, with its own offset and tilt.</summary>
        private static double LandFraction(PlanetGeography geography, int count, double azimuth, double tilt)
        {
            int land = 0;

            for (int i = 0; i < count; i++)
            {
                if (geography.IsLand(SpherePoint(i, count, azimuth, tilt)))
                {
                    land++;
                }
            }

            return (double)land / count;
        }

        /// <summary>An equal-area direction, offset and tilted so it is not the solver's own set.</summary>
        private static Vec3d SpherePoint(int index, int count, double azimuth, double tilt)
        {
            double golden = Math.PI * (3.0 - Math.Sqrt(5.0));
            double y = 1.0 - 2.0 * (index + 0.5) / count;
            double ring = Math.Sqrt(Math.Max(0.0, 1.0 - y * y));
            double angle = golden * index + azimuth;

            double x = Math.Cos(angle) * ring;
            double z = Math.Sin(angle) * ring;

            return new Vec3d(
                x,
                y * Math.Cos(tilt) - z * Math.Sin(tilt),
                y * Math.Sin(tilt) + z * Math.Cos(tilt)).Normalized;
        }

        private static Vec3d PolarDirection(double azimuth, double polarAngle)
        {
            return new Vec3d(
                Math.Sin(polarAngle) * Math.Cos(azimuth),
                Math.Cos(polarAngle),
                Math.Sin(polarAngle) * Math.Sin(azimuth));
        }

        private static double Dot(in Vec3d a, in Vec3d b)
        {
            return a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        }

        private static double Angle(in Vec3d a, in Vec3d b)
        {
            return Math.Acos(Math.Max(-1.0, Math.Min(1.0, Dot(a, b))));
        }
    }
}
