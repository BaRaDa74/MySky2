using System;
using System.Collections.Generic;
using MySky2.Core.Coordinates;
using MySky2.Core.Galaxy;
using NUnit.Framework;

namespace MySky2.Core.Tests.Galaxy
{
    /// <summary>Spec §9 Stage 4 tests 13-17: the relevance predicate behind the population loop.</summary>
    public sealed class SectorRelevanceTests
    {
        private const double ViewDistance = CoordinateConstants.ViewDistance;
        private const int Radius = CoordinateConstants.SectorRadius;

        private static readonly Vec3d[] ExtremeLocals =
        {
            new Vec3d(0.0, 0.0, 0.0),
            new Vec3d(999.99, 0.0, 0.0),
            new Vec3d(0.0, 999.99, 0.0),
            new Vec3d(0.0, 0.0, 999.99),
            new Vec3d(999.99, 999.99, 0.0),
            new Vec3d(999.99, 0.0, 999.99),
            new Vec3d(0.0, 999.99, 999.99),
            new Vec3d(999.99, 999.99, 999.99),
        };

        private static double Distance(in Vec3d a, in Vec3d b)
        {
            double dx = a.X - b.X;
            double dy = a.Y - b.Y;
            double dz = a.Z - b.Z;
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        // #13 — the containment proof: nothing the predicate accepts lies outside the cube.
        [Test]
        public void SectorRelevance_NeverExceedsCube()
        {
            var centers = new[]
            {
                new SectorCoord(0, 0, 0),
                new SectorCoord(2, -3, 4),
                new SectorCoord(-7, 0, 5),
            };

            int accepted = 0;
            for (int c = 0; c < centers.Length; c++)
            {
                for (int l = 0; l < ExtremeLocals.Length; l++)
                {
                    SectorCoord center = centers[c];
                    Vec3d local = ExtremeLocals[l];

                    for (int dx = -Radius; dx <= Radius; dx++)
                    {
                        for (int dy = -Radius; dy <= Radius; dy++)
                        {
                            for (int dz = -Radius; dz <= Radius; dz++)
                            {
                                SectorCoord sector = center.Offset(dx, dy, dz);
                                if (!SectorRelevance.CanHoldVisibleStar(sector, center, local, ViewDistance))
                                {
                                    continue;
                                }

                                accepted++;
                                Assert.That(
                                    sector.ChebyshevDistanceTo(center),
                                    Is.LessThanOrEqualTo(Radius),
                                    "a visible star could exist outside the cube at " + sector);
                            }
                        }
                    }
                }
            }

            Assert.That(accepted, Is.GreaterThan(0), "the predicate must accept something");
        }

        // #14 — the analytic minimum must equal the minimum over the sector's points, including the
        // clamped nearest point (the corners alone under-sample a sector the player stands in).
        [Test]
        public void MinDistance_MatchesBruteForce()
        {
            var random = new Random(20260929);
            var players = new[]
            {
                new GalaxyPosition(new SectorCoord(0, 0, 0), new Vec3d(0.0, 0.0, 0.0)),
                new GalaxyPosition(new SectorCoord(0, 0, 0), new Vec3d(500.0, 500.0, 500.0)),
                new GalaxyPosition(new SectorCoord(-1, 2, 0), new Vec3d(999.99, 123.5, 700.25)),
            };

            int checkedSectors = 0;
            for (int p = 0; p < players.Length; p++)
            {
                GalaxyPosition player = players[p];
                Vec3d playerAbsolute = player.ToAbsoluteUnits();

                for (int s = 0; s < 24; s++)
                {
                    var offset = new SectorCoord(
                        random.Next(-Radius, Radius + 1),
                        random.Next(-Radius, Radius + 1),
                        random.Next(-Radius, Radius + 1));
                    SectorCoord sector = player.Sector.Offset(offset.X, offset.Y, offset.Z);

                    double formula = SectorRelevance.MinDistanceTo(sector, player.Sector, player.Local);
                    Vec3d origin = sector.OriginInAbsoluteUnits;
                    double size = CoordinateConstants.SectorSize;

                    // The clamped nearest point: exactly the distance the formula claims.
                    Vec3d nearest = new Vec3d(
                        Math.Min(Math.Max(playerAbsolute.X, origin.X), origin.X + size),
                        Math.Min(Math.Max(playerAbsolute.Y, origin.Y), origin.Y + size),
                        Math.Min(Math.Max(playerAbsolute.Z, origin.Z), origin.Z + size));
                    double sampled = Distance(playerAbsolute, nearest);

                    for (int sample = 0; sample < 10000; sample++)
                    {
                        Vec3d point = new Vec3d(
                            origin.X + random.NextDouble() * size,
                            origin.Y + random.NextDouble() * size,
                            origin.Z + random.NextDouble() * size);
                        sampled = Math.Min(sampled, Distance(playerAbsolute, point));
                    }

                    Assert.That(
                        Math.Abs(sampled - formula),
                        Is.LessThanOrEqualTo(1e-6),
                        "min distance to " + sector + " disagrees with brute force");

                    checkedSectors++;
                }
            }

            Assert.That(checkedSectors, Is.EqualTo(players.Length * 24));
        }

        // #15 — the 316 offsets no player local can make relevant, checked against generated stars.
        [Test]
        public void NeverRelevantSectors_ContainNoVisibleStars()
        {
            var never = new List<SectorCoord>();
            var origin = new SectorCoord(0, 0, 0);

            for (int dx = -Radius; dx <= Radius; dx++)
            {
                for (int dy = -Radius; dy <= Radius; dy++)
                {
                    for (int dz = -Radius; dz <= Radius; dz++)
                    {
                        var sector = new SectorCoord(dx, dy, dz);
                        bool everRelevant = false;
                        for (int l = 0; l < ExtremeLocals.Length; l++)
                        {
                            if (SectorRelevance.CanHoldVisibleStar(sector, origin, ExtremeLocals[l], ViewDistance))
                            {
                                everRelevant = true;
                                break;
                            }
                        }

                        if (!everRelevant)
                        {
                            never.Add(sector);
                        }
                    }
                }
            }

            Assert.That(never.Count, Is.EqualTo(316), "§5.1 measures 316 permanently irrelevant offsets");

            var density = new ConstantStarDensity(0.02);
            int stars = 0;

            for (int seedIndex = 0; seedIndex < 50; seedIndex++)
            {
                ulong seed = unchecked(0x1234_5678_9ABC_DEF1UL + (ulong)seedIndex * 0x9E37_79B9_7F4A_7C15UL);

                for (int n = 0; n < never.Count; n++)
                {
                    SectorCoord sector = never[n];
                    GalaxyPosition player = new GalaxyPosition(origin, NearestLocal(sector));

                    for (int x = 0; x < CoordinateConstants.CellsPerSectorAxis; x++)
                    {
                        for (int y = 0; y < CoordinateConstants.CellsPerSectorAxis; y++)
                        {
                            for (int z = 0; z < CoordinateConstants.CellsPerSectorAxis; z++)
                            {
                                var id = new CellId(sector, new CellCoord(x, y, z));
                                if (!StarFactory.Exists(id, seed, density))
                                {
                                    continue;
                                }

                                StarData star = StarFactory.Create(id, seed);
                                Assert.That(
                                    player.SqrDistanceTo(star.Position),
                                    Is.GreaterThan(ViewDistance * ViewDistance),
                                    "a star in a permanently irrelevant sector was visible: " + id);
                                stars++;
                            }
                        }
                    }
                }
            }

            Assert.That(stars, Is.GreaterThan(1000), "the sample must actually generate stars");
        }

        // #16 — the measured figures of §5.1.
        [Test]
        public void RelevantCount_AtKnownPlayerLocals()
        {
            var origin = new SectorCoord(0, 0, 0);

            Assert.That(SectorRelevance.CountRelevant(origin, new Vec3d(0.0, 0.0, 0.0), Radius, ViewDistance),
                Is.EqualTo(720));
            Assert.That(SectorRelevance.CountRelevant(origin, new Vec3d(500.0, 500.0, 500.0), Radius, ViewDistance),
                Is.EqualTo(823));
            Assert.That(SectorRelevance.CountRelevant(origin, new Vec3d(999.99, 999.99, 999.99), Radius, ViewDistance),
                Is.EqualTo(756));
        }

        // #17
        [Test]
        public void Relevance_IsMonotonicInPlayerLocal()
        {
            var target = new SectorCoord(3, 0, 0);
            double previous = double.MaxValue;

            for (int step = 0; step <= 200; step++)
            {
                double x = -1000.0 + step * 22.5;
                GalaxyPosition player = GalaxyPosition.FromAbsolute(x, 500.0, 500.0);

                double distance = SectorRelevance.MinDistanceTo(target, player.Sector, player.Local);
                Assert.That(
                    distance,
                    Is.LessThanOrEqualTo(previous + 1e-9),
                    "min distance increased while approaching, at x = " + x);

                previous = distance;
            }

            Assert.That(previous, Is.EqualTo(0.0).Within(1e-9), "the walk must reach the target sector");
        }

        /// <summary>The local that brings the player closest to a sector, given the sector's offset from S(0,0,0).</summary>
        private static Vec3d NearestLocal(in SectorCoord sector)
        {
            const double near = 0.0;
            const double far = 999.99;
            return new Vec3d(
                sector.X > 0 ? far : near,
                sector.Y > 0 ? far : near,
                sector.Z > 0 ? far : near);
        }
    }
}
