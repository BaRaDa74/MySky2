using MySky2.Core.Coordinates;
using MySky2.Core.Systems;
using NUnit.Framework;

namespace MySky2.Core.Tests.Systems
{
    /// <summary>
    /// The surface rules (spec: landing-spec.md §6). Pure numbers: no camera, no body, no time.
    /// </summary>
    public sealed class BodyGravityTests
    {
        // #1 — the normal is straight away from the centre, and the plane clamp holds the eye height.
        [Test]
        public void SurfaceRules_HoldTheNormalAndTheEyeHeight()
        {
            var centre = new Vec3d(10.0, -4.0, 3.0);
            var above = centre + new Vec3d(0.0, 3000.0, 0.0);

            Vec3d normal = BodyGravity.SurfaceNormal(centre, above);
            Assert.That(normal.X, Is.EqualTo(0.0).Within(1e-12));
            Assert.That(normal.Y, Is.EqualTo(1.0).Within(1e-12));

            Assert.That(
                BodyGravity.ClampToEyeHeight(0.0),
                Is.EqualTo(SolarSystemConstants.SurfaceEyeHeight));
            Assert.That(
                BodyGravity.ClampToEyeHeight(250.0),
                Is.EqualTo(250.0),
                "the clamp is a floor, not a lock");
        }
    }
}
