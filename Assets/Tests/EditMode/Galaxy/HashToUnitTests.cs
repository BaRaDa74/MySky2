using MySky2.Core.Coordinates;
using MySky2.Core.Galaxy;
using NUnit.Framework;

namespace MySky2.Core.Tests.Galaxy
{
    /// <summary>Spec §7.6 test 13.</summary>
    public sealed class HashToUnitTests
    {
        // #13 HashToUnit_InUnitInterval
        [Test]
        public void HashToUnit_InUnitInterval()
        {
            const int samples = 1000000;

            bool allInRange = true;
            double sum = 0.0;
            double previous = -1.0;
            int run = 0;
            int longestRun = 0;

            for (int i = 0; i < samples; i++)
            {
                var sector = new SectorCoord(i % 1024, (i / 1024) % 1024, i / 1048576);
                var cell = new CellCoord(i % 10, (i / 10) % 10, (i / 100) % 10);
                ulong h = Hashing.Hash((ulong)i, sector, cell, HashChannel.Importance);
                double u = HashToUnit.FromHash(h);

                if (!(u >= 0.0 && u < 1.0))
                {
                    allInRange = false;
                }

                sum += u;

                if (u == previous)
                {
                    run++;
                    if (run > longestRun)
                    {
                        longestRun = run;
                    }
                }
                else
                {
                    run = 1;
                    previous = u;
                }
            }

            Assert.That(allInRange, Is.True, "every draw must be in [0,1)");
            Assert.That(sum / samples, Is.EqualTo(0.5).Within(0.005), "mean must sit at 0.5");
            Assert.That(longestRun, Is.LessThan(64), "64 identical consecutive draws means a degenerate hash");
        }
    }
}
