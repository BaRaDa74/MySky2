using System;
using System.Collections.Generic;
using MySky2.Core.Coordinates;
using MySky2.Core.Galaxy;
using NUnit.Framework;

namespace MySky2.Core.Tests.Galaxy
{
    /// <summary>Spec §8 Stage 3 tests 2-6 and 10-11.</summary>
    public sealed class SectorStarCacheTests
    {
        private const double ViewDistance = CoordinateConstants.ViewDistance;
        private const double SqrViewDistance = ViewDistance * ViewDistance;

        private static SectorStarCache NewCache()
        {
            return new SectorStarCache(
                CoordinateConstants.DefaultGalaxySeed,
                new ConstantStarDensity(0.02));
        }

        private static GalaxyPosition At(int x, int y, int z)
        {
            return new GalaxyPosition(new SectorCoord(x, y, z), new Vec3d(500.0, 500.0, 500.0));
        }

        // #2 — the target sector's ring falls 5 -> 0 as the player walks towards it; nothing already
        // generated inside the target sphere may disappear.
        [Test]
        public void Approach_OnlyAddsStars()
        {
            var cache = NewCache();
            var target = At(0, 0, 0);

            cache.Update(At(5, 0, 0));
            HashSet<StarId> previous = InsideSphere(cache, target);
            int initial = previous.Count;

            for (int step = 4; step >= 0; step--)
            {
                cache.Update(At(step, 0, 0));
                HashSet<StarId> current = InsideSphere(cache, target);

                Assert.That(
                    previous.IsSubsetOf(current),
                    Is.True,
                    "ring " + step + " lost stars that were already generated");

                previous = current;
            }

            Assert.That(previous.Count, Is.GreaterThan(initial), "approaching must add stars");
            Assert.That(previous.Count, Is.GreaterThan(0));
        }

        // #3
        [Test]
        public void RegeneratedStar_IsIdentical()
        {
            var player = new GalaxyPosition(new SectorCoord(3, -2, 7), new Vec3d(321.5, 654.25, 12.0));

            var first = NewCache();
            first.Update(player);

            var second = NewCache();
            second.Update(player);

            Assert.That(second.TotalGenerated, Is.EqualTo(first.TotalGenerated));

            var byCell = new Dictionary<CellId, StarData>(second.TotalGenerated);
            for (int i = 0; i < second.Generated.Count; i++)
            {
                byCell.Add(second.Generated[i].Id.Cell, second.Generated[i]);
            }

            for (int i = 0; i < first.Generated.Count; i++)
            {
                StarData star = first.Generated[i];
                StarData again;
                Assert.That(byCell.TryGetValue(star.Id.Cell, out again), Is.True, "missing " + star.Id);

                Assert.That(again == star, Is.True, "regenerated star differs: " + star.Id);
                Assert.That(again.Offset == star.Offset, Is.True);
                Assert.That(again.Importance, Is.EqualTo(star.Importance));
                Assert.That(again.Radius, Is.EqualTo(star.Radius));
                Assert.That(again.Spectral, Is.EqualTo(star.Spectral));
                Assert.That(again.GetHashCode(), Is.EqualTo(star.GetHashCode()));
                Assert.That(again.Position, Is.EqualTo(star.Position));
            }
        }

        // #4
        [Test]
        public void ImportantStarsAppearBeforeUnimportant()
        {
            var player = At(0, 0, 0);
            var cache = NewCache();
            cache.Update(player);

            var generatedCells = new HashSet<CellId>();
            for (int i = 0; i < cache.Generated.Count; i++)
            {
                generatedCells.Add(cache.Generated[i].Id.Cell);
            }

            int atOuterRing = 0;
            for (int i = 0; i < cache.Generated.Count; i++)
            {
                StarData star = cache.Generated[i];
                int ring = star.Id.Cell.Sector.ChebyshevDistanceTo(player.Sector);
                if (ring != StarProgression.MaxRing)
                {
                    continue;
                }

                atOuterRing++;
                Assert.That(
                    StarProgression.GenerationRingFor(star.Importance),
                    Is.EqualTo(StarProgression.MaxRing),
                    "a ring-5 star below the ring-5 importance threshold was populated");
            }

            Assert.That(atOuterRing, Is.GreaterThan(0), "the outer ring must contribute stars");

            // And the converse: unimportant stars in a relevant ring-5 sector are still pending, even
            // when they would pass the sphere gate.
            var outerSector = new SectorCoord(5, 0, 0);
            Assert.That(
                SectorRelevance.CanHoldVisibleStar(outerSector, player.Sector, player.Local, ViewDistance),
                Is.True);

            var density = new ConstantStarDensity(0.02);
            int unimportantSeen = 0;
            for (int x = 0; x < CoordinateConstants.CellsPerSectorAxis; x++)
            {
                for (int y = 0; y < CoordinateConstants.CellsPerSectorAxis; y++)
                {
                    for (int z = 0; z < CoordinateConstants.CellsPerSectorAxis; z++)
                    {
                        var id = new CellId(outerSector, new CellCoord(x, y, z));
                        if (!StarFactory.Exists(id, CoordinateConstants.DefaultGalaxySeed, density))
                        {
                            continue;
                        }

                        StarData star = StarFactory.Create(id, CoordinateConstants.DefaultGalaxySeed);
                        if (StarProgression.GenerationRingFor(star.Importance) >= StarProgression.MaxRing)
                        {
                            continue;
                        }

                        unimportantSeen++;
                        Assert.That(
                            generatedCells.Contains(id),
                            Is.False,
                            "an unimportant ring-5 star was populated: " + id);
                    }
                }
            }

            Assert.That(unimportantSeen, Is.GreaterThan(0));
        }

        // #5 — intermediate queries must not loosen any threshold: the stars admissible at the final
        // position are identical whether or not the player took a path to get there.
        [Test]
        public void GenerationThreshold_IsNeverLoosenedByOrder()
        {
            var finalPlayer = At(0, 0, 0);

            var direct = NewCache();
            direct.Update(finalPlayer);

            var indirect = NewCache();
            indirect.Update(At(5, 0, 0));
            indirect.Update(new GalaxyPosition(new SectorCoord(3, 1, 0), new Vec3d(900.0, 100.0, 400.0)));
            indirect.Update(finalPlayer);

            Dictionary<CellId, StarData> directEligible = EligibleAt(direct, finalPlayer);
            Dictionary<CellId, StarData> indirectEligible = EligibleAt(indirect, finalPlayer);

            Assert.That(indirectEligible.Count, Is.EqualTo(directEligible.Count));

            foreach (KeyValuePair<CellId, StarData> pair in directEligible)
            {
                StarData other;
                Assert.That(indirectEligible.TryGetValue(pair.Key, out other), Is.True, "missing " + pair.Key);
                Assert.That(other == pair.Value, Is.True, "different data for " + pair.Key);
            }

            Assert.That(indirect.TotalGenerated, Is.GreaterThanOrEqualTo(direct.TotalGenerated));
        }

        // #6 — the cache must cover exactly the cells the gates admit: no lost, no duplicated stars.
        // The reference is an independent enumeration of the address space, not a statistical estimate.
        [Test]
        public void TotalGenerated_MatchesAnalyticCount()
        {
            var player = At(0, 0, 0);
            var cache = NewCache();
            cache.Update(player);

            var density = new ConstantStarDensity(0.02);
            var expected = new HashSet<CellId>();

            for (int dx = -CoordinateConstants.SectorRadius; dx <= CoordinateConstants.SectorRadius; dx++)
            {
                for (int dy = -CoordinateConstants.SectorRadius; dy <= CoordinateConstants.SectorRadius; dy++)
                {
                    for (int dz = -CoordinateConstants.SectorRadius; dz <= CoordinateConstants.SectorRadius; dz++)
                    {
                        var sector = player.Sector.Offset(dx, dy, dz);
                        if (!SectorRelevance.CanHoldVisibleStar(
                                sector, player.Sector, player.Local, ViewDistance))
                        {
                            continue;
                        }

                        for (int x = 0; x < CoordinateConstants.CellsPerSectorAxis; x++)
                        {
                            for (int y = 0; y < CoordinateConstants.CellsPerSectorAxis; y++)
                            {
                                for (int z = 0; z < CoordinateConstants.CellsPerSectorAxis; z++)
                                {
                                    var id = new CellId(sector, new CellCoord(x, y, z));
                                    if (!StarFactory.Exists(id, CoordinateConstants.DefaultGalaxySeed, density))
                                    {
                                        continue;
                                    }

                                    StarData star = StarFactory.Create(id, CoordinateConstants.DefaultGalaxySeed);
                                    if (IsAdmissible(star, player))
                                    {
                                        expected.Add(id);
                                    }
                                }
                            }
                        }
                    }
                }
            }

            Assert.That(expected.Count, Is.GreaterThan(0));
            Assert.That(cache.TotalGenerated, Is.EqualTo(expected.Count));

            var actual = new HashSet<CellId>();
            for (int i = 0; i < cache.Generated.Count; i++)
            {
                Assert.That(actual.Add(cache.Generated[i].Id.Cell), Is.True, "duplicate star generated");
            }

            Assert.That(actual.SetEquals(expected), Is.True, "cache and address space disagree");
        }

        // #10
        [Test]
        public void StarWithinMargin_IsGeneratedOnce_ThenStable()
        {
            var player = At(0, 0, 0);
            var cache = NewCache();
            cache.Update(player);

            int total = cache.TotalGenerated;
            Assert.That(total, Is.GreaterThan(0));

            // A star in the anti-churn shell: generated (inside 1.05x) but never visible (outside 1.0x).
            StarData marginStar = default;
            double best = double.MaxValue;
            for (int i = 0; i < cache.Generated.Count; i++)
            {
                double distance = player.DistanceTo(cache.Generated[i].Position);
                if (distance > 5010.0 && distance < 5240.0 && distance < best)
                {
                    best = distance;
                    marginStar = cache.Generated[i];
                }
            }

            Assert.That(best, Is.LessThan(double.MaxValue), "expected a star inside the 1.05x margin shell");

            cache.Update(player);
            Assert.That(cache.LastAdded, Is.EqualTo(0), "a repeat update must not regenerate anything");
            Assert.That(cache.TotalGenerated, Is.EqualTo(total));

            // Hovering just beside that star keeps it cached and bit-identical.
            cache.Update(player.Offset(new Vec3d(3.0, 0.0, 0.0)));
            Assert.That(Contains(cache.Generated, marginStar.Id.Cell, marginStar), Is.True);
            Assert.That(Contains(cache.Visible, marginStar.Id.Cell, marginStar), Is.False);
        }

        // #11
        [Test]
        public void StarsBeyondViewDistance_AreNeverInVisibleSet()
        {
            var positions = new[]
            {
                At(0, 0, 0),
                new GalaxyPosition(new SectorCoord(0, 0, 0), new Vec3d(250.0, 250.0, 250.0)),
                new GalaxyPosition(new SectorCoord(0, 0, 0), new Vec3d(999.99, 999.99, 999.99)),
                new GalaxyPosition(new SectorCoord(1, 0, 0), new Vec3d(500.0, 500.0, 500.0)),
                new GalaxyPosition(new SectorCoord(-2, 4, 1), new Vec3d(10.0, 987.0, 456.0)),
                new GalaxyPosition(new SectorCoord(7, -3, -5), new Vec3d(640.0, 320.0, 160.0)),
            };

            var cache = NewCache();
            int checkedStars = 0;

            for (int p = 0; p < positions.Length; p++)
            {
                GalaxyPosition player = positions[p];
                cache.Update(player);

                for (int i = 0; i < cache.Visible.Count; i++)
                {
                    StarData star = cache.Visible[i];
                    double sqrDistance = player.SqrDistanceTo(star.Position);
                    Assert.That(
                        sqrDistance,
                        Is.LessThanOrEqualTo(SqrViewDistance),
                        "visible star beyond the view sphere: " + star.Id);
                    checkedStars++;
                }
            }

            Assert.That(checkedStars, Is.GreaterThan(10000), "the sample must actually cover the visible set");
        }

        /// <summary>Ids of cached stars inside the strict view sphere of <paramref name="player"/>.</summary>
        private static HashSet<StarId> InsideSphere(SectorStarCache cache, in GalaxyPosition player)
        {
            var ids = new HashSet<StarId>();
            for (int i = 0; i < cache.Generated.Count; i++)
            {
                StarData star = cache.Generated[i];
                if (player.SqrDistanceTo(star.Position) <= SqrViewDistance)
                {
                    ids.Add(star.Id);
                }
            }

            return ids;
        }

        /// <summary>Recomputes the two star-level gates for an already cached star.</summary>
        private static bool IsAdmissible(in StarData star, in GalaxyPosition player)
        {
            int ring = star.Id.Cell.Sector.ChebyshevDistanceTo(player.Sector);
            return StarProgression.WithinGenerationRing(ring, star.Importance)
                && StarProgression.WithinViewDistance(
                    player.SqrDistanceTo(star.Position),
                    CoordinateConstants.PopulationMargin * ViewDistance);
        }

        /// <summary>Cached stars that are admissible at this position, keyed by address.</summary>
        private static Dictionary<CellId, StarData> EligibleAt(SectorStarCache cache, in GalaxyPosition player)
        {
            var eligible = new Dictionary<CellId, StarData>();
            for (int i = 0; i < cache.Generated.Count; i++)
            {
                StarData star = cache.Generated[i];
                if (IsAdmissible(star, player))
                {
                    eligible.Add(star.Id.Cell, star);
                }
            }

            return eligible;
        }

        private static bool Contains(IReadOnlyList<StarData> stars, in CellId id, in StarData expected)
        {
            for (int i = 0; i < stars.Count; i++)
            {
                if (stars[i].Id.Cell == id && stars[i] == expected)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
