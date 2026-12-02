using System;
using MySky2.Core.Coordinates;
using MySky2.Core.Galaxy;
using NUnit.Framework;

namespace MySky2.Core.Tests.Galaxy
{
    /// <summary>Spec §7.6 tests 6, 7, 15 and 16.</summary>
    public sealed class StarLocalTests
    {
        private const ulong Seed = CoordinateConstants.DefaultGalaxySeed;

        // #6 Position_RespectsInsetMargin — exact integer bounds, no floating point.
        [Test]
        public void Position_RespectsInsetMargin()
        {
            Assert.That(
                StarLocal.InsetUnits,
                Is.EqualTo(CoordinateConstants.CellInsetFraction * StarLocal.CellUnits),
                "InsetUnits must stay 10% of a cell edge");
            Assert.That(StarLocal.SpanUnits, Is.EqualTo(StarLocal.CellUnits - 2 * StarLocal.InsetUnits));

            var rng = new System.Random(6066);
            for (int i = 0; i < 10000; i++)
            {
                var cell = new CellCoord(rng.Next(10), rng.Next(10), rng.Next(10));
                var id = new CellId(
                    new SectorCoord(rng.Next(-5, 6), rng.Next(-5, 6), rng.Next(-5, 6)),
                    cell);

                StarLocal offset = StarFactory.Create(id, Seed).Offset;

                AssertInsideCell(cell.X, offset.X);
                AssertInsideCell(cell.Y, offset.Y);
                AssertInsideCell(cell.Z, offset.Z);
            }
        }

        // #7 StarLocal_RejectsOutOfRange — a star can never escape [0, 1000).
        [Test]
        public void StarLocal_RejectsOutOfRange()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new StarLocal(16000, 0, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new StarLocal(0, 16000, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new StarLocal(0, 0, 16000));
            Assert.Throws<ArgumentOutOfRangeException>(() => new StarLocal(ushort.MaxValue, 0, 0));

            var highest = new StarLocal(StarLocal.SectorUnits - 1, StarLocal.SectorUnits - 1, StarLocal.SectorUnits - 1);
            Vec3d local = highest.ToLocalDouble();
            Assert.That(local.X, Is.GreaterThanOrEqualTo(0.0));
            Assert.That(local.X, Is.LessThan(CoordinateConstants.SectorSize));
            Assert.That(local.Z, Is.LessThan(CoordinateConstants.SectorSize));
        }

        // #15 StarLocal_ConversionIsExact — every n/16 survives both directions.
        [Test]
        public void StarLocal_ConversionIsExact()
        {
            for (int n = 0; n < StarLocal.SectorUnits; n++)
            {
                var value = new StarLocal((ushort)n, (ushort)n, (ushort)n);
                Vec3d local = value.ToLocalDouble();

                Assert.That(local.X, Is.EqualTo(n / 16.0));
                Assert.That(local.Y, Is.EqualTo(n / 16.0));
                Assert.That(local.Z, Is.EqualTo(n / 16.0));

                var back = new StarLocal(
                    (ushort)(local.X * StarLocal.UnitsPerUnit),
                    (ushort)(local.Y * StarLocal.UnitsPerUnit),
                    (ushort)(local.Z * StarLocal.UnitsPerUnit));
                Assert.That(back == value, Is.True, "n/16 must round-trip exactly for n = " + n);
            }
        }

        // #16 SectorUnits_FitsUshort — guards decision 22 against a later sector-size change.
        [Test]
        public void SectorUnits_FitsUshort()
        {
            Assert.That(StarLocal.SectorUnits, Is.LessThanOrEqualTo(ushort.MaxValue));
            Assert.That(StarLocal.SectorUnits, Is.EqualTo(16000));
        }

        private static void AssertInsideCell(byte cellAxis, ushort offset)
        {
            int low = cellAxis * StarLocal.CellUnits + StarLocal.InsetUnits;
            int high = low + StarLocal.SpanUnits;

            Assert.That(high, Is.EqualTo(cellAxis * StarLocal.CellUnits + 1440));
            Assert.That((int)offset, Is.GreaterThanOrEqualTo(low));
            Assert.That((int)offset, Is.LessThan(high));
        }
    }
}
