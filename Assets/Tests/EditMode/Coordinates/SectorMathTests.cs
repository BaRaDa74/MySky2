using System;
using MySky2.Core.Coordinates;
using NUnit.Framework;

namespace MySky2.Core.Tests.Coordinates
{
    /// <summary>
    /// Spec §6.6 tests 31, 32 and 37. SectorMath is internal; the test assembly reaches it through the
    /// InternalsVisibleTo declared in Assets/Scripts/MySky2.Core/AssemblyInfo.cs.
    /// </summary>
    public sealed class SectorMathTests
    {
        // #31 SplitAbsolute_RejectsNonFinite — never the silent 0 that (int)Math.Floor(NaN) produces.
        [Test]
        public void SplitAbsolute_RejectsNonFinite()
        {
            int sector;
            double local;

            Assert.Throws<ArgumentException>(() => SectorMath.SplitAbsolute(double.NaN, out sector, out local));
            Assert.Throws<ArgumentException>(() => SectorMath.SplitAbsolute(double.PositiveInfinity, out sector, out local));
            Assert.Throws<ArgumentException>(() => SectorMath.SplitAbsolute(double.NegativeInfinity, out sector, out local));
        }

        // #32 SplitAbsolute_RejectsBeyondIntSectorRange
        [Test]
        public void SplitAbsolute_RejectsBeyondIntSectorRange()
        {
            int sector;
            double local;

            Assert.Throws<ArgumentOutOfRangeException>(
                () => SectorMath.SplitAbsolute(2147483648000.0, out sector, out local));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => SectorMath.SplitAbsolute(-2147483648000.0, out sector, out local));

            SectorMath.SplitAbsolute(2147483647000.0, out sector, out local);
            Assert.That(sector, Is.EqualTo(int.MaxValue));
            Assert.That(local, Is.EqualTo(0.0));

            SectorMath.SplitAbsolute(-2147483647000.0, out sector, out local);
            Assert.That(sector, Is.EqualTo(-int.MaxValue));
            Assert.That(local, Is.EqualTo(0.0));
        }

        // #37 SectorRadius_MatchesViewDistanceDerivation — §5 cannot derive the const in code.
        [Test]
        public void SectorRadius_MatchesViewDistanceDerivation()
        {
            int derived = (int)Math.Ceiling(CoordinateConstants.ViewDistance / CoordinateConstants.SectorSize);
            Assert.That(CoordinateConstants.SectorRadius, Is.EqualTo(derived));
            Assert.That(CoordinateConstants.SectorRadius, Is.EqualTo(5));

            int cubeWidth = 2 * CoordinateConstants.SectorRadius + 1;
            Assert.That(cubeWidth * cubeWidth * cubeWidth, Is.EqualTo(1331));
        }
    }
}
