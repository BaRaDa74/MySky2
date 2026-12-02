using System;
using MySky2.Core.Coordinates;
using MySky2.Core.Galaxy;
using NUnit.Framework;

namespace MySky2.Core.Tests.Galaxy
{
    /// <summary>Spec §7.6 test 11.</summary>
    public sealed class CellCoordTests
    {
        // #11 CellCoord_RejectsOutOfRange
        [Test]
        public void CellCoord_RejectsOutOfRange()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new CellCoord(-1, 0, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new CellCoord(0, -1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new CellCoord(0, 0, -1));

            Assert.Throws<ArgumentOutOfRangeException>(
                () => new CellCoord(CoordinateConstants.CellsPerSectorAxis, 0, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new CellCoord(0, 10, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new CellCoord(0, 0, 10));

            // Both ends of the legal range are accepted, so the guard is not off by one.
            var low = new CellCoord(0, 0, 0);
            var high = new CellCoord(9, 9, 9);
            Assert.That(low.X, Is.EqualTo(0));
            Assert.That(high.Z, Is.EqualTo(CoordinateConstants.CellsPerSectorAxis - 1));

            var same = new CellCoord(9, 9, 9);
            Assert.That(high == same, Is.True);
            Assert.That(high.GetHashCode(), Is.EqualTo(same.GetHashCode()));
            Assert.That(high == low, Is.False);
        }
    }
}
