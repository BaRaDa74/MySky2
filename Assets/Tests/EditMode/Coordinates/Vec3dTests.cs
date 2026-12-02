using System;
using MySky2.Core.Coordinates;
using NUnit.Framework;

namespace MySky2.Core.Tests.Coordinates
{
    /// <summary>
    /// Test 35 and test 36 from spec §6.6: the shared equality surface and the deterministic hash.
    /// </summary>
    public sealed class Vec3dTests
    {
        // #35 EqualitySurface_IsConsistent — all three core value types.
        [Test]
        public void EqualitySurface_IsConsistent()
        {
            var v1 = new Vec3d(1.5, -2.25, 3.0);
            var v2 = new Vec3d(1.5, -2.25, 3.0);
            var v3 = new Vec3d(1.5, -2.25, 3.0000000000000004); // one ulp above 3.0
            Assert.That(v1 == v2, Is.True);
            Assert.That(v1 != v2, Is.False);
            Assert.That(v1 == v3, Is.False);
            Assert.That(v1 != v3, Is.True);
            AssertEqualitySurface(v1, v2, v3);

            var s1 = new SectorCoord(1, -2, 3);
            var s2 = new SectorCoord(1, -2, 3);
            var s3 = new SectorCoord(1, -2, 4);
            Assert.That(s1 == s2, Is.True);
            Assert.That(s1 != s2, Is.False);
            Assert.That(s1 == s3, Is.False);
            Assert.That(s1 != s3, Is.True);
            AssertEqualitySurface(s1, s2, s3);

            var p1 = new GalaxyPosition(new SectorCoord(1, -2, 3), new Vec3d(10.5, 20.25, 30.125));
            var p2 = new GalaxyPosition(new SectorCoord(1, -2, 3), new Vec3d(10.5, 20.25, 30.125));
            var p3 = new GalaxyPosition(new SectorCoord(1, -2, 4), new Vec3d(10.5, 20.25, 30.125));
            Assert.That(p1 == p2, Is.True);
            Assert.That(p1 != p2, Is.False);
            Assert.That(p1 == p3, Is.False);
            Assert.That(p1 != p3, Is.True);
            AssertEqualitySurface(p1, p2, p3);
        }

        // #36 GetHashCode_IsDeterministic — golden constants pin the mix itself.
        [Test]
        public void GetHashCode_IsDeterministic()
        {
            var a = new SectorCoord(1, -2, 3);
            var b = new SectorCoord(1, -2, 3);
            Assert.That(a.GetHashCode(), Is.EqualTo(b.GetHashCode()));
            Assert.That(
                a.GetHashCode(),
                Is.EqualTo(-1429679192),
                "golden SectorCoord hash changed: the mix is part of the contract, not an implementation detail");

            var v = new Vec3d(1.0, 2.0, 3.0);
            var w = new Vec3d(1.0, 2.0, 3.0);
            Assert.That(v.GetHashCode(), Is.EqualTo(w.GetHashCode()));
            Assert.That(
                v.GetHashCode(),
                Is.EqualTo(609154373),
                "golden Vec3d hash changed: the mix is part of the contract, not an implementation detail");
        }

        private static void AssertEqualitySurface<T>(T equalValue, T otherEqualValue, T differentValue)
            where T : IEquatable<T>
        {
            Assert.That(equalValue.Equals(otherEqualValue), Is.True);
            Assert.That(equalValue.Equals((object)otherEqualValue), Is.True);
            Assert.That(equalValue.GetHashCode(), Is.EqualTo(otherEqualValue.GetHashCode()));
            Assert.That(equalValue.Equals(differentValue), Is.False);
            Assert.That(equalValue.Equals((object)differentValue), Is.False);
            Assert.That(equalValue.Equals(null), Is.False);
        }
    }
}
