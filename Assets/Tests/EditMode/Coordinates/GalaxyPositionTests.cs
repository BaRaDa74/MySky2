using System;
using MySky2.Core.Coordinates;
using NUnit.Framework;

namespace MySky2.Core.Tests.Coordinates
{
    /// <summary>
    /// Spec §6.6 tests 1-23 and 27-30, 33. One test per numbered row in the spec table.
    /// </summary>
    public sealed class GalaxyPositionTests
    {
        // #1
        [Test]
        public void FromAbsolute_AtOrigin()
        {
            GalaxyPosition p = GalaxyPosition.FromAbsolute(0.0, 0.0, 0.0);
            Assert.That(p.Sector, Is.EqualTo(new SectorCoord(0, 0, 0)));
            Assert.That(p.Local, Is.EqualTo(new Vec3d(0.0, 0.0, 0.0)));
        }

        // #2
        [Test]
        public void FromAbsolute_PositiveInsideFirstSector()
        {
            GalaxyPosition p = GalaxyPosition.FromAbsolute(999.999, 0.0, 0.0);
            Assert.That(p.Sector, Is.EqualTo(new SectorCoord(0, 0, 0)));
            Assert.That(p.Local.X, Is.EqualTo(999.999));
        }

        // #3
        [Test]
        public void FromAbsolute_ExactlyOnSectorBoundary()
        {
            GalaxyPosition p = GalaxyPosition.FromAbsolute(1000.0, 0.0, 0.0);
            Assert.That(p.Sector, Is.EqualTo(new SectorCoord(1, 0, 0)));
            Assert.That(p.Local, Is.EqualTo(new Vec3d(0.0, 0.0, 0.0)));
        }

        // #4
        [Test]
        public void FromAbsolute_NegativeJustBelowZero()
        {
            GalaxyPosition p = GalaxyPosition.FromAbsolute(-0.5, 0.0, 0.0);
            Assert.That(p.Sector, Is.EqualTo(new SectorCoord(-1, 0, 0)));
            Assert.That(p.Local.X, Is.EqualTo(999.5));
        }

        // #5
        [Test]
        public void FromAbsolute_NegativeBoundary()
        {
            GalaxyPosition p = GalaxyPosition.FromAbsolute(-1000.0, 0.0, 0.0);
            Assert.That(p.Sector, Is.EqualTo(new SectorCoord(-1, 0, 0)));
            Assert.That(p.Local, Is.EqualTo(new Vec3d(0.0, 0.0, 0.0)));
        }

        // #6
        [Test]
        public void FromAbsolute_NegativeWellBelow()
        {
            GalaxyPosition p = GalaxyPosition.FromAbsolute(-1000.5, 0.0, 0.0);
            Assert.That(p.Sector, Is.EqualTo(new SectorCoord(-2, 0, 0)));
            Assert.That(p.Local.X, Is.EqualTo(999.5));
        }

        // #7
        [Test]
        public void FromAbsolute_AllAxesNegative()
        {
            GalaxyPosition p = GalaxyPosition.FromAbsolute(-1.0, -1.0, -1.0);
            Assert.That(p.Sector, Is.EqualTo(new SectorCoord(-1, -1, -1)));
            Assert.That(p.Local, Is.EqualTo(new Vec3d(999.0, 999.0, 999.0)));
        }

        // #8 RoundTrip_ToAbsoluteAndBack_IsExact — exact, via equality operators, no epsilon.
        [Test]
        public void RoundTrip_ToAbsoluteAndBack_IsExact()
        {
            var rng = new System.Random(8008);
            for (int i = 0; i < 1000; i++)
            {
                var sector = new SectorCoord(rng.Next(-1000, 1001), rng.Next(-1000, 1001), rng.Next(-1000, 1001));
                GalaxyPosition original = new GalaxyPosition(sector, LatticeLocal(rng));

                GalaxyPosition roundTripped = GalaxyPosition.FromAbsolute(original.ToAbsoluteUnits());
                Assert.That(roundTripped, Is.EqualTo(original), "round trip differed at iteration " + i);
            }
        }

        // #9
        [Test]
        public void Offset_CrossesPositiveBoundary()
        {
            GalaxyPosition start = new GalaxyPosition(new SectorCoord(0, 0, 0), new Vec3d(500.0, 0.0, 0.0));
            GalaxyPosition moved = start.Offset(new Vec3d(600.0, 0.0, 0.0));
            Assert.That(moved.Sector, Is.EqualTo(new SectorCoord(1, 0, 0)));
            Assert.That(moved.Local.X, Is.EqualTo(100.0));
        }

        // #10
        [Test]
        public void Offset_CrossesNegativeBoundary()
        {
            GalaxyPosition start = new GalaxyPosition(new SectorCoord(0, 0, 0), new Vec3d(50.0, 0.0, 0.0));
            GalaxyPosition moved = start.Offset(new Vec3d(-100.0, 0.0, 0.0));
            Assert.That(moved.Sector, Is.EqualTo(new SectorCoord(-1, 0, 0)));
            Assert.That(moved.Local.X, Is.EqualTo(950.0));
        }

        // #11
        [Test]
        public void Offset_LargeDelta_CarriesMultipleSectors()
        {
            GalaxyPosition start = new GalaxyPosition(new SectorCoord(0, 0, 0), new Vec3d(0.0, 0.0, 0.0));
            GalaxyPosition moved = start.Offset(new Vec3d(12345.5, 0.0, 0.0));
            Assert.That(moved.Sector, Is.EqualTo(new SectorCoord(12, 0, 0)));
            Assert.That(moved.Local.X, Is.EqualTo(345.5));
        }

        // #12
        [Test]
        public void Offset_LargeNegativeDelta_CarriesMultipleSectors()
        {
            GalaxyPosition start = new GalaxyPosition(new SectorCoord(0, 0, 0), new Vec3d(500.0, 0.0, 0.0));
            GalaxyPosition moved = start.Offset(new Vec3d(-12000.0, 0.0, 0.0));
            Assert.That(moved.Sector, Is.EqualTo(new SectorCoord(-12, 0, 0)));
            Assert.That(moved.Local.X, Is.EqualTo(500.0));
        }

        // #13
        [Test]
        public void Offset_Zero_LeavesPositionUnchanged()
        {
            GalaxyPosition start = new GalaxyPosition(new SectorCoord(-3, 4, 5), new Vec3d(12.5, 600.25, 999.0));
            Assert.That(start.Offset(Vec3d.Zero), Is.EqualTo(start));
        }

        // #14
        [Test]
        public void Invariant_LocalAlwaysInRange()
        {
            var rng = new System.Random(1414);
            GalaxyPosition p = GalaxyPosition.FromAbsolute(0.0, 0.0, 0.0);

            for (int i = 0; i < 10000; i++)
            {
                var delta = new Vec3d(
                    (rng.NextDouble() * 2.0 - 1.0) * 1e6,
                    (rng.NextDouble() * 2.0 - 1.0) * 1e6,
                    (rng.NextDouble() * 2.0 - 1.0) * 1e6);

                p = p.Offset(delta);

                AssertAxisInRange(p.Local.X, "X", i);
                AssertAxisInRange(p.Local.Y, "Y", i);
                AssertAxisInRange(p.Local.Z, "Z", i);
            }
        }

        // #15 Offset_IsAdditive — relative 1e-15 of the larger coordinate magnitude.
        [Test]
        public void Offset_IsAdditive()
        {
            var rng = new System.Random(1515);
            for (int i = 0; i < 1000; i++)
            {
                var start = new GalaxyPosition(
                    new SectorCoord(rng.Next(-100, 101), rng.Next(-100, 101), rng.Next(-100, 101)),
                    new Vec3d(rng.NextDouble() * 1000.0, rng.NextDouble() * 1000.0, rng.NextDouble() * 1000.0));

                Vec3d a = RandomDelta(rng);
                Vec3d b = RandomDelta(rng);

                Vec3d twoStep = start.Offset(a).Offset(b).ToAbsoluteUnits();
                Vec3d oneStep = start.Offset(new Vec3d(a.X + b.X, a.Y + b.Y, a.Z + b.Z)).ToAbsoluteUnits();

                AssertAdditiveClose(twoStep.X, oneStep.X);
                AssertAdditiveClose(twoStep.Y, oneStep.Y);
                AssertAdditiveClose(twoStep.Z, oneStep.Z);
            }
        }

        // #16
        [Test]
        public void DistanceTo_SameSector()
        {
            var a = new GalaxyPosition(new SectorCoord(0, 0, 0), new Vec3d(10.0, 20.0, 30.0));
            var b = new GalaxyPosition(new SectorCoord(0, 0, 0), new Vec3d(13.0, 24.0, 30.0));
            Assert.That(a.DistanceTo(b), Is.EqualTo(5.0));
            Assert.That(a.SqrDistanceTo(b), Is.EqualTo(25.0));
        }

        // #17
        [Test]
        public void DistanceTo_AdjacentSectors()
        {
            var a = new GalaxyPosition(new SectorCoord(0, 0, 0), new Vec3d(999.0, 0.0, 0.0));
            var b = new GalaxyPosition(new SectorCoord(1, 0, 0), new Vec3d(1.0, 0.0, 0.0));
            Assert.That(a.DistanceTo(b), Is.EqualTo(2.0));
        }

        // #18
        [Test]
        public void DistanceTo_AcrossOrigin()
        {
            var minusOne = new GalaxyPosition(new SectorCoord(-1, 0, 0), Vec3d.Zero);
            var zero = new GalaxyPosition(new SectorCoord(0, 0, 0), Vec3d.Zero);
            var plusOne = new GalaxyPosition(new SectorCoord(1, 0, 0), Vec3d.Zero);

            Assert.That(minusOne.DistanceTo(plusOne), Is.EqualTo(2000.0));
            Assert.That(minusOne.DistanceTo(zero), Is.EqualTo(1000.0));
            Assert.That(zero.DistanceTo(plusOne), Is.EqualTo(1000.0));
        }

        // #19
        [Test]
        public void DistanceTo_IsSymmetric()
        {
            var rng = new System.Random(1919);
            for (int i = 0; i < 1000; i++)
            {
                GalaxyPosition a = RandomPosition(rng);
                GalaxyPosition b = RandomPosition(rng);
                Assert.That(a.DistanceTo(b), Is.EqualTo(b.DistanceTo(a)));
            }
        }

        // #20
        [Test]
        public void DistanceTo_ZeroForSamePosition()
        {
            var p = new GalaxyPosition(new SectorCoord(-7, 2, 0), new Vec3d(123.25, 999.5, 0.0));
            Assert.That(p.DistanceTo(p), Is.EqualTo(0.0));
            Assert.That(p.SqrDistanceTo(p), Is.EqualTo(0.0));
        }

        // #21
        [Test]
        public void DistanceTo_TranslationInvariant()
        {
            var a = new GalaxyPosition(new SectorCoord(3, -7, 11), new Vec3d(123.5, 456.25, 789.125));
            var b = new GalaxyPosition(new SectorCoord(4, 2, -5), new Vec3d(900.5, 1.25, 2.5));
            var shift = new Vec3d(1_000_000 * 1000.0, 1_000_000 * 1000.0, 1_000_000 * 1000.0);

            double original = a.DistanceTo(b);
            double shifted = a.Offset(shift).DistanceTo(b.Offset(shift));
            Assert.That(shifted, Is.EqualTo(original));
        }

        // #22 Precision_SubMillimetreAtTenBillionUnits — the whole point of double.
        [Test]
        public void Precision_SubMillimetreAtTenBillionUnits()
        {
            double tenBillion = 1e10;
            GalaxyPosition a = GalaxyPosition.FromAbsolute(tenBillion, 0.0, 0.0);
            GalaxyPosition b = GalaxyPosition.FromAbsolute(tenBillion + 0.001, 0.0, 0.0);

            Assert.That(a.Sector, Is.EqualTo(new SectorCoord(10_000_000, 0, 0)));
            Assert.That(b.ToAbsoluteUnits().X, Is.Not.EqualTo(a.ToAbsoluteUnits().X));

            // The ulp at 1e10 is 1.9e-6, so a 0.001 unit separation survives with ~2e-6 of rounding;
            // that is the resolution the double design buys, and it would be zero with a float.
            Assert.That(b.DistanceTo(a), Is.EqualTo(0.001).Within(2e-6));
        }

        // #23
        [Test]
        public void SectorOrigin_MatchesFromAbsolute()
        {
            int[] indices = { 0, 1, -1, 7, -999, 123456 };
            foreach (int n in indices)
            {
                var sector = new SectorCoord(n, n, n);
                Vec3d fromAbsolute = GalaxyPosition.FromAbsolute(n * 1000.0, n * 1000.0, n * 1000.0)
                    .ToAbsoluteUnits();
                Assert.That(sector.OriginInAbsoluteUnits, Is.EqualTo(fromAbsolute), "n = " + n);
            }
        }

        // #27
        [Test]
        public void Local_IsNeverNegativeZero()
        {
            double negativeZero = BitConverter.Int64BitsToDouble(long.MinValue);
            Assert.That(BitConverter.DoubleToInt64Bits(negativeZero), Is.EqualTo(long.MinValue));

            GalaxyPosition fromLocal = new GalaxyPosition(
                new SectorCoord(0, 0, 0),
                new Vec3d(negativeZero, negativeZero, negativeZero));
            Assert.That(BitConverter.DoubleToInt64Bits(fromLocal.Local.X), Is.EqualTo(0L));
            Assert.That(BitConverter.DoubleToInt64Bits(fromLocal.Local.Y), Is.EqualTo(0L));
            Assert.That(BitConverter.DoubleToInt64Bits(fromLocal.Local.Z), Is.EqualTo(0L));

            GalaxyPosition fromAbsolute = GalaxyPosition.FromAbsolute(negativeZero, negativeZero, negativeZero);
            Assert.That(BitConverter.DoubleToInt64Bits(fromAbsolute.Local.X), Is.EqualTo(0L));

            GalaxyPosition afterOffset = fromLocal.Offset(new Vec3d(negativeZero, negativeZero, negativeZero));
            Assert.That(BitConverter.DoubleToInt64Bits(afterOffset.Local.X), Is.EqualTo(0L));
        }

        // #28
        [Test]
        public void Local_NeverEqualsOrExceedsSectorSize()
        {
            GalaxyPosition exact = new GalaxyPosition(new SectorCoord(0, 0, 0), new Vec3d(1000.0, 1000.0, 1000.0));
            Assert.That(exact.Sector, Is.EqualTo(new SectorCoord(1, 1, 1)));
            Assert.That(exact.Local, Is.EqualTo(new Vec3d(0.0, 0.0, 0.0)));

            GalaxyPosition overflow = new GalaxyPosition(new SectorCoord(0, 0, 0), new Vec3d(1000.5, 0.0, 0.0));
            Assert.That(overflow.Sector, Is.EqualTo(new SectorCoord(1, 0, 0)));
            Assert.That(overflow.Local.X, Is.EqualTo(0.5));

            GalaxyPosition fromAbsolute = GalaxyPosition.FromAbsolute(1000.0, 0.0, 0.0);
            Assert.That(fromAbsolute.Local.X, Is.LessThan(CoordinateConstants.SectorSize));
        }

        // #29
        [Test]
        public void SqrDistanceTo_MatchesSquaredDistance()
        {
            var rng = new System.Random(2929);
            for (int i = 0; i < 1000; i++)
            {
                GalaxyPosition a = RandomPosition(rng);
                GalaxyPosition b = RandomPosition(rng);

                double sqr = a.SqrDistanceTo(b);
                double distance = a.DistanceTo(b);

                Assert.That(sqr, Is.GreaterThanOrEqualTo(0.0));
                Assert.That(double.IsNaN(sqr), Is.False);
                Assert.That(double.IsNaN(distance), Is.False);

                // sqrt is correctly rounded (<= 0.5 ulp) and squaring the result adds <= 0.5 ulp, so a
                // 3e-16 relative band is ~1.4 ulp: tight enough to catch a formula error, wide enough
                // to absorb both roundings by construction.
                Assert.That(distance * distance, Is.EqualTo(sqr).Within(Math.Max(1e-12, sqr * 3e-16)));
            }
        }

        // #30 DeltaTo_IsAntisymmetric — exact, no tolerance.
        [Test]
        public void DeltaTo_IsAntisymmetric()
        {
            var rng = new System.Random(3030);
            for (int i = 0; i < 1000; i++)
            {
                GalaxyPosition a = RandomPosition(rng);
                GalaxyPosition b = RandomPosition(rng);

                Vec3d forward = a.DeltaTo(b);
                Vec3d backward = b.DeltaTo(a);

                Assert.That(backward.X, Is.EqualTo(-forward.X));
                Assert.That(backward.Y, Is.EqualTo(-forward.Y));
                Assert.That(backward.Z, Is.EqualTo(-forward.Z));
                Assert.That(backward, Is.EqualTo(-forward));
            }
        }

        // #33 RoundTrip_AtDomainEdge_IsExact — ulp at the edge is 2.44e-4, so sub-millimetre survives.
        [Test]
        public void RoundTrip_AtDomainEdge_IsExact()
        {
            double edge = 2147483647000.0 - 0.5;
            GalaxyPosition p = GalaxyPosition.FromAbsolute(edge, 0.0, 0.0);

            Assert.That(p.Sector, Is.EqualTo(new SectorCoord(2147483646, 0, 0)));
            Assert.That(p.Local.X, Is.EqualTo(999.5));
            Assert.That(p.ToAbsoluteUnits().X, Is.EqualTo(edge));

            GalaxyPosition roundTripped = GalaxyPosition.FromAbsolute(p.ToAbsoluteUnits());
            Assert.That(roundTripped, Is.EqualTo(p));
        }

        /// <summary>
        /// Sector-local offsets on a 1/1024 lattice. Exact round-tripping needs sector * 1000 + local
        /// to be representable in a double; a 1e6-unit sector offset plus an arbitrary 1e-3 fraction
        /// needs more than 53 mantissa bits, so an arbitrary double local would make the test assert
        /// rounding rather than the split. A 1/1024 lattice needs at most 20 + 10 bits, so it is exact.
        /// </summary>
        private static Vec3d LatticeLocal(System.Random rng)
        {
            const int steps = CoordinateConstants.SectorSize * 1024;
            return new Vec3d(
                rng.Next(0, steps) / 1024.0,
                rng.Next(0, steps) / 1024.0,
                rng.Next(0, steps) / 1024.0);
        }

        private static Vec3d RandomDelta(System.Random rng)
        {
            // §6.6 pins |delta| <= 1e6 for the additivity tolerance to be meaningful.
            return new Vec3d(
                (rng.NextDouble() * 2.0 - 1.0) * 1e6,
                (rng.NextDouble() * 2.0 - 1.0) * 1e6,
                (rng.NextDouble() * 2.0 - 1.0) * 1e6);
        }

        private static GalaxyPosition RandomPosition(System.Random rng)
        {
            return new GalaxyPosition(
                new SectorCoord(rng.Next(-2000, 2001), rng.Next(-2000, 2001), rng.Next(-2000, 2001)),
                new Vec3d(rng.NextDouble() * 1000.0, rng.NextDouble() * 1000.0, rng.NextDouble() * 1000.0));
        }

        /// <summary>
        /// Relative 1e-15, but relative to the largest magnitude the arithmetic actually visited. A flat
        /// absolute tolerance would be wrong here: at 1e9 coordinates one ulp is 1.2e-7, so an absolute
        /// 1e-9 band would fail correct arithmetic. Scaling only to the *result* is wrong in the other
        /// direction: each delta may reach 1e6 while the result is order 1e4, so the two paths round at
        /// ~1e6 and a result-only band is three decades too tight. Hence the 2 x 1e6 term, which is the
        /// delta bound this test pins (1e-15 * 2e6 ~ 2e-9 units).
        /// </summary>
        private static void AssertAdditiveClose(double expected, double actual)
        {
            double resultMagnitude = Math.Max(1.0, Math.Max(Math.Abs(expected), Math.Abs(actual)));
            double scale = resultMagnitude + 2.0 * 1e6;
            Assert.That(actual, Is.EqualTo(expected).Within(1e-15 * scale));
        }

        private static void AssertAxisInRange(double value, string axis, int iteration)
        {
            Assert.That(value, Is.GreaterThanOrEqualTo(0.0), "local " + axis + " below 0 at iteration " + iteration);
            Assert.That(value, Is.LessThan(CoordinateConstants.SectorSize), "local " + axis + " >= 1000 at " + iteration);
        }
    }
}
