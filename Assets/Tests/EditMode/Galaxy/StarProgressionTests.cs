using System;
using System.Collections.Generic;
using MySky2.Core.Coordinates;
using MySky2.Core.Galaxy;
using NUnit.Framework;

namespace MySky2.Core.Tests.Galaxy
{
    /// <summary>Spec §8 Stage 3 tests 1 and 7-9 plus the ring/sphere composition.</summary>
    public sealed class StarProgressionTests
    {
        // #1
        [Test]
        public void Importance_DeterminesGenerationRing()
        {
            Assert.That(StarProgression.GenerationRingFor(0.0), Is.EqualTo(StarProgression.MinRing));
            Assert.That(StarProgression.GenerationRingFor(1.0), Is.EqualTo(5));

            // "5" is written literally here on purpose: §8.1 settles MaxRing at 5, and a silent
            // change back to 3 must break this test, not follow it around.
            Assert.That(StarProgression.MaxRing, Is.EqualTo(5));

            int previous = StarProgression.MinRing - 1;
            for (int i = 0; i <= 1000; i++)
            {
                double importance = i / 1000.0;
                int ring = StarProgression.GenerationRingFor(importance);

                Assert.That(ring, Is.GreaterThanOrEqualTo(previous), "ring must be monotonic in importance");
                Assert.That(ring, Is.InRange(StarProgression.MinRing, StarProgression.MaxRing));

                previous = ring;
            }
        }

        // #7
        [Test]
        public void RingGateAlone_OverReaches_CornerStarNotPopulated()
        {
            var playerSector = new SectorCoord(0, 0, 0);
            var playerLocal = new Vec3d(999.99, 999.99, 999.99);
            var cornerSector = new SectorCoord(3, 3, 3);

            // The ring gate admits a maximally important star at ring 3 ...
            Assert.That(StarProgression.WithinGenerationRing(3, 1.0), Is.True);

            // ... and the sector itself is close enough to hold a visible star: at the far corner of
            // its own sector the player is (3,000 - 999.99) * sqrt(3) = 3,464 from it ...
            double minDistance = SectorRelevance.MinDistanceTo(cornerSector, playerSector, playerLocal);
            Assert.That(minDistance, Is.EqualTo((3000.0 - 999.99) * Math.Sqrt(3.0)).Within(1e-9));
            Assert.That(
                SectorRelevance.CanHoldVisibleStar(cornerSector, playerSector, playerLocal, CoordinateConstants.ViewDistance),
                Is.True);

            // ... but the far corner of that sector is 4,000 * sqrt(3) = 6,928 units away, so the
            // exact gate rejects it. Ring alone over-reaches; the sphere is what removes the corners.
            double sqrDistance = 3.0 * 4000.0 * 4000.0;
            Assert.That(Math.Sqrt(sqrDistance), Is.EqualTo(6928.0).Within(0.5));
            Assert.That(StarProgression.WithinViewDistance(sqrDistance, CoordinateConstants.ViewDistance), Is.False);
            Assert.That(
                StarProgression.WithinViewDistance(
                    sqrDistance,
                    CoordinateConstants.PopulationMargin * CoordinateConstants.ViewDistance),
                Is.False);
        }

        // #8 (first half)
        [Test]
        public void StarAt4999_IsPopulated()
        {
            const double distance = 4999.0;
            Assert.That(
                StarProgression.WithinViewDistance(distance * distance, CoordinateConstants.ViewDistance),
                Is.True);

            // The boundary is inclusive: exactly 5,000 units still counts.
            Assert.That(
                StarProgression.WithinViewDistance(
                    CoordinateConstants.ViewDistance * CoordinateConstants.ViewDistance,
                    CoordinateConstants.ViewDistance),
                Is.True);
        }

        // #8 (second half). Note: 5,001 is still *generated* inside the 1.05x anti-churn margin, but
        // it is never part of the visible set — the sphere cut for visibility is exact.
        [Test]
        public void StarAt5001_IsNot()
        {
            const double distance = 5001.0;
            Assert.That(
                StarProgression.WithinViewDistance(distance * distance, CoordinateConstants.ViewDistance),
                Is.False);
        }

        // #9
        [Test]
        public void MaxRing_CoversTheViewSphere()
        {
            var player = new GalaxyPosition(new SectorCoord(0, 0, 0), new Vec3d(500.0, 500.0, 500.0));
            var rng = new System.Random(20260829);
            const int samples = 10000;

            int ringFive = 0;
            int maxRingSeen = 0;

            for (int i = 0; i < samples; i++)
            {
                Vec3d offset = PointInBall(rng, 4999.0);
                GalaxyPosition sample = player.Offset(offset);
                int ring = sample.Sector.ChebyshevDistanceTo(player.Sector);

                Assert.That(
                    StarProgression.WithinGenerationRing(ring, 1.0),
                    Is.True,
                    "point inside the view sphere landed at ring " + ring);

                if (ring > maxRingSeen)
                {
                    maxRingSeen = ring;
                }

                if (ring == StarProgression.MaxRing)
                {
                    ringFive++;
                }
            }

            Assert.That(maxRingSeen, Is.EqualTo(StarProgression.MaxRing));
            Assert.That(ringFive, Is.GreaterThan(0));

            // §5.1's measured figure: the sphere touches 823 of the 1,331 sectors at this local.
            Assert.That(
                SectorRelevance.CountRelevant(
                    player.Sector, player.Local, StarProgression.MaxRing, CoordinateConstants.ViewDistance),
                Is.EqualTo(823));
        }

        /// <summary>Uniform point in a ball, from a fixed seed so a failure is reproducible.</summary>
        private static Vec3d PointInBall(System.Random rng, double radius)
        {
            while (true)
            {
                var p = new Vec3d(
                    (rng.NextDouble() * 2.0 - 1.0) * radius,
                    (rng.NextDouble() * 2.0 - 1.0) * radius,
                    (rng.NextDouble() * 2.0 - 1.0) * radius);

                if (p.SqrLength <= radius * radius)
                {
                    return p;
                }
            }
        }
    }
}
