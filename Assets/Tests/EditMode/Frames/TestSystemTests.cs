using MySky2.Core.Coordinates;
using MySky2.Core.Frames;
using NUnit.Framework;

namespace MySky2.Core.Tests.Frames
{
    /// <summary>Spec §10 Stage 5 test 11: the prototype system is a pure function of its seed.</summary>
    public sealed class TestSystemTests
    {
        // #11
        [Test]
        public void TestSystem_HasDeterministicPlanets()
        {
            var star = new Vec3d(1234.5, -5678.25, 90.0);
            TestSystem first = TestSystem.Create(0x5EEDUL, star);
            TestSystem second = TestSystem.Create(0x5EEDUL, star);

            Assert.That(first.Planets.Count, Is.InRange(TestSystem.MinPlanets, TestSystem.MaxPlanets));
            Assert.That(second.Planets.Count, Is.EqualTo(first.Planets.Count));

            for (int i = 0; i < first.Planets.Count; i++)
            {
                TestPlanet a = first.Planets[i];
                TestPlanet b = second.Planets[i];

                Assert.That(b.Index, Is.EqualTo(i));
                Assert.That(b.PositionInSystem, Is.EqualTo(a.PositionInSystem), "planet " + i + " moved");
                Assert.That(b.OrbitRadiusInSystem, Is.EqualTo(a.OrbitRadiusInSystem));
                Assert.That(b.RadiusInSystem, Is.EqualTo(a.RadiusInSystem));
            }

            Assert.That(first.Frames.Contains(FrameKind.Galaxy), Is.True);
            Assert.That(first.Frames.Contains(FrameKind.StarSystem), Is.True);
            Assert.That(first.Frames.Contains(FrameKind.Planet), Is.True);
            Assert.That(first.Frames.Get(FrameKind.StarSystem).OriginInParent, Is.EqualTo(star));
            Assert.That(
                first.Frames.Get(FrameKind.Planet).OriginInParent,
                Is.EqualTo(first.Planets[0].PositionInSystem));

            // Without this the determinism check above would also pass for a constant system.
            TestSystem otherSeed = TestSystem.Create(0x5EEEUL, star);
            bool differs = otherSeed.Planets.Count != first.Planets.Count;
            for (int i = 0; i < otherSeed.Planets.Count && i < first.Planets.Count; i++)
            {
                if (!(otherSeed.Planets[i].PositionInSystem == first.Planets[i].PositionInSystem))
                {
                    differs = true;
                }
            }

            Assert.That(differs, Is.True, "a different seed produced an identical system");
        }
    }
}
