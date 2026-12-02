using System.Collections.Generic;
using MySky2.Core.Coordinates;
using NUnit.Framework;

namespace MySky2.Core.Tests.Coordinates
{
    /// <summary>
    /// Spec §6.6 tests 24, 25, 26 and 34.
    /// </summary>
    public sealed class SectorCoordTests
    {
        // #24 ChebyshevDistance_MatchesDefinition
        [Test]
        public void ChebyshevDistance_MatchesDefinition()
        {
            var origin = new SectorCoord(0, 0, 0);
            Assert.That(origin.ChebyshevDistanceTo(new SectorCoord(-5, 3, 7)), Is.EqualTo(7));
            Assert.That(origin.ChebyshevDistanceTo(new SectorCoord(0, 0, 0)), Is.EqualTo(0));
            Assert.That(origin.ChebyshevDistanceTo(new SectorCoord(-2, 2, 1)), Is.EqualTo(2));
            Assert.That(new SectorCoord(4, -1, 9).ChebyshevDistanceTo(origin), Is.EqualTo(9));
        }

        // #25 SectorCoord_Offset_ThrowsOnOverflow — a wrapped sector index would corrupt every cache.
        [Test]
        public void SectorCoord_Offset_ThrowsOnOverflow()
        {
            var max = new SectorCoord(int.MaxValue, 0, 0);
            Assert.Throws<System.OverflowException>(() => max.Offset(1, 0, 0));

            var min = new SectorCoord(0, int.MinValue, 0);
            Assert.Throws<System.OverflowException>(() => min.Offset(0, -1, 0));

            Assert.That(max.Offset(0, 1, -1), Is.EqualTo(new SectorCoord(int.MaxValue, 1, -1)));
        }

        // #26 SectorCoord_EqualityAndHashing
        [Test]
        public void SectorCoord_EqualityAndHashing()
        {
            var a = new SectorCoord(1, -2, 3);
            var b = new SectorCoord(1, -2, 3);
            var c = new SectorCoord(1, -2, 4);

            Assert.That(a == b, Is.True);
            Assert.That(a != b, Is.False);
            Assert.That(a == c, Is.False);
            Assert.That(a.GetHashCode(), Is.EqualTo(b.GetHashCode()));

            var set = new HashSet<SectorCoord> { a, b, c, new SectorCoord(0, 0, 0) };
            Assert.That(set.Count, Is.EqualTo(3));
            Assert.That(set.Contains(new SectorCoord(1, -2, 3)), Is.True);
            Assert.That(set.Contains(new SectorCoord(9, 9, 9)), Is.False);
        }

        // #34 ChebyshevDistance_Saturates_AtIntExtremes — total over the whole int domain, no throw.
        [Test]
        public void ChebyshevDistance_Saturates_AtIntExtremes()
        {
            var origin = new SectorCoord(0, 0, 0);
            var extreme = new SectorCoord(int.MinValue, 0, 0);
            Assert.That(extreme.ChebyshevDistanceTo(origin), Is.EqualTo(int.MaxValue));
            Assert.That(origin.ChebyshevDistanceTo(extreme), Is.EqualTo(int.MaxValue));
            Assert.That(
                new SectorCoord(int.MinValue, int.MaxValue, 0).ChebyshevDistanceTo(
                    new SectorCoord(int.MaxValue, int.MinValue, 0)),
                Is.EqualTo(int.MaxValue));
        }
    }
}
