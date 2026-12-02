using System;
using System.Collections.Generic;
using MySky2.Core.Coordinates;
using MySky2.Core.Galaxy;
using NUnit.Framework;

namespace MySky2.Core.Tests.Galaxy
{
    /// <summary>Spec §7.6 tests 1, 2, 3, 4, 8, 9 and 10.</summary>
    public sealed class StarFactoryTests
    {
        private const ulong Seed = CoordinateConstants.DefaultGalaxySeed;

        // #1 SameSeedSameCell_ProducesIdenticalStar
        [Test]
        public void SameSeedSameCell_ProducesIdenticalStar()
        {
            var id = new CellId(new SectorCoord(3, -1, 7), new CellCoord(4, 5, 6));
            StarData first = StarFactory.Create(id, Seed);

            for (int i = 0; i < 10; i++)
            {
                StarData again = StarFactory.Create(id, Seed);

                Assert.That(again.Id, Is.EqualTo(first.Id));
                Assert.That(again.Offset == first.Offset, Is.True);
                Assert.That(again.Importance, Is.EqualTo(first.Importance));
                Assert.That(again.Radius, Is.EqualTo(first.Radius));
                Assert.That(again.Spectral, Is.EqualTo(first.Spectral));
                Assert.That(again == first, Is.True);
                Assert.That(again.Position, Is.EqualTo(first.Position));
            }
        }

        // #2 DifferentSeed_ProducesDifferentStar — a single equal pair is a 1-in-2^53 flake.
        [Test]
        public void DifferentSeed_ProducesDifferentStar()
        {
            const int total = 1000;
            int different = 0;

            for (int i = 0; i < total; i++)
            {
                CellId id = SampleCell(i);
                StarData a = StarFactory.Create(id, Seed);
                StarData b = StarFactory.Create(id, Seed + 1UL);

                if (!(a.Offset == b.Offset) || a.Importance != b.Importance)
                {
                    different++;
                }
            }

            Assert.That(
                different,
                Is.GreaterThanOrEqualTo(990),
                "a different seed must change at least 99% of stars");
        }

        // #3 DifferentCell_ProducesDifferentStar
        [Test]
        public void DifferentCell_ProducesDifferentStar()
        {
            const int total = 1000;
            var offsets = new HashSet<StarLocal>();

            for (int i = 0; i < total; i++)
            {
                CellId id = SampleCell(i);

                StarData a = StarFactory.Create(id, Seed);
                StarData b = StarFactory.Create(id, Seed);
                Assert.That(b == a, Is.True, "generation must be idempotent for " + id);

                offsets.Add(a.Offset);
            }

            Assert.That(offsets.Count, Is.GreaterThanOrEqualTo(990), "distinct cells must not share a position");
        }

        // #4 GenerationOrder_DoesNotAffectResult — order must be invisible in the output.
        [Test]
        public void GenerationOrder_DoesNotAffectResult()
        {
            const int total = 1000;
            var ids = new CellId[total];
            var baseline = new Dictionary<CellId, StarData>();

            for (int i = 0; i < total; i++)
            {
                ids[i] = SampleCell(i);
                baseline[ids[i]] = StarFactory.Create(ids[i], Seed);
            }

            var rng = new System.Random(4444);
            for (int pass = 0; pass < 5; pass++)
            {
                var order = (CellId[])ids.Clone();
                Shuffle(order, rng);

                for (int i = 0; i < order.Length; i++)
                {
                    StarData star = StarFactory.Create(order[i], Seed);
                    Assert.That(star == baseline[order[i]], Is.True, "order changed the result for " + order[i]);
                }
            }
        }

        // #8 Exists_MatchesDensityOverLargeSample — sigma = 44.3, so +/-200 is +/-4.5 sigma.
        [Test]
        public void Exists_MatchesDensityOverLargeSample()
        {
            const int total = 100000;
            var density = new ConstantStarDensity(0.02);

            int stars = 0;
            for (int i = 0; i < total; i++)
            {
                if (StarFactory.Exists(SampleCell(i), Seed, density))
                {
                    stars++;
                }
            }

            Assert.That(stars, Is.InRange(1800, 2200), "100k distinct cells at p=0.02 should yield 2000 +/- 200");
        }

        // #9 Exists_IsStable
        [Test]
        public void Exists_IsStable()
        {
            var density = new ConstantStarDensity(0.35);
            var rng = new System.Random(9099);

            for (int i = 0; i < 1000; i++)
            {
                var id = new CellId(
                    new SectorCoord(rng.Next(-1000, 1001), rng.Next(-1000, 1001), rng.Next(-1000, 1001)),
                    new CellCoord(rng.Next(10), rng.Next(10), rng.Next(10)));

                bool first = StarFactory.Exists(id, Seed, density);
                bool again = StarFactory.Exists(id, Seed, density);
                Assert.That(again, Is.EqualTo(first), "existence must not depend on call order");
            }
        }

        // #10 ExistsHandlesDensityExtremes
        [Test]
        public void ExistsHandlesDensityExtremes()
        {
            var never = new ConstantStarDensity(0.0);
            var always = new ConstantStarDensity(1.0);

            for (int i = 0; i < 1000; i++)
            {
                CellId id = SampleCell(i);
                Assert.That(StarFactory.Exists(id, Seed, never), Is.False, "p=0 must never produce a star");
                Assert.That(StarFactory.Exists(id, Seed, always), Is.True, "p=1 must always produce a star");
            }

            // A constant density accepts only a real [0,1] probability, NaN included.
            Assert.Throws<ArgumentOutOfRangeException>(() => new ConstantStarDensity(double.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ConstantStarDensity(-0.1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ConstantStarDensity(1.1));

            // A density that returns NaN through the interface must throw, not empty the galaxy.
            Assert.Throws<ArgumentException>(
                () => StarFactory.Exists(SampleCell(0), Seed, new FixedDensity(double.NaN)));

            // Saturating values outside [0,1] mean always / never rather than silently clamping.
            Assert.That(StarFactory.Exists(SampleCell(0), Seed, new FixedDensity(1.0000000001)), Is.True);
            Assert.That(StarFactory.Exists(SampleCell(0), Seed, new FixedDensity(-1e-9)), Is.False);
        }

        private static CellId SampleCell(int index)
        {
            int cell = index % 1000;
            int sector = index / 1000;

            return new CellId(
                new SectorCoord((sector % 40) - 20, ((sector / 40) % 40) - 20, sector / 1600),
                new CellCoord(cell % 10, (cell / 10) % 10, cell / 100));
        }

        private static void Shuffle<T>(T[] items, System.Random rng)
        {
            for (int i = items.Length - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                T swap = items[i];
                items[i] = items[j];
                items[j] = swap;
            }
        }

        /// <summary>A density that reports exactly what the test asks for, including NaN.</summary>
        private sealed class FixedDensity : IStarDensity
        {
            private readonly double _probability;

            public FixedDensity(double probability)
            {
                _probability = probability;
            }

            public double ProbabilityAt(in SectorCoord sector, ulong galaxySeed)
            {
                return _probability;
            }
        }
    }
}
