using MySky2.Core.Coordinates;
using MySky2.Core.Systems;
using NUnit.Framework;

namespace MySky2.Core.Tests.Systems
{
    /// <summary>
    /// The link between the tile camera and the planet-bound main camera (spec: landing-spec.md §6):
    /// the height band, the orbit angle from a tile offset, and the tangent frame at the orbit point.
    /// </summary>
    public sealed class PlanetOrbitTests
    {
        private const double RadiusUnits = 3000.0;
        private const double RadiusKm = SolarSystemConstants.PlanetRadiusKm;

        // #1 — height 100 is 1.02 radii, height 2000 is 1.05 radii, linear and clamped.
        [Test]
        public void HeightBand_MapsTheTwoEndsAndClamps()
        {
            Assert.That(
                PlanetOrbit.DistanceRadii(SolarSystemConstants.PlanetSpaceHeightMin),
                Is.EqualTo(1.02).Within(1e-12));
            Assert.That(
                PlanetOrbit.DistanceRadii(SolarSystemConstants.PlanetSpaceHeightMax),
                Is.EqualTo(1.05).Within(1e-12));
            Assert.That(
                PlanetOrbit.DistanceRadii(1050.0),
                Is.EqualTo(1.035).Within(1e-12));

            Assert.That(PlanetOrbit.DistanceRadii(0.0), Is.EqualTo(1.02).Within(1e-12));
            Assert.That(PlanetOrbit.DistanceRadii(5000.0), Is.EqualTo(1.05).Within(1e-12));
            Assert.That(PlanetOrbit.ClampHeight(0.0), Is.EqualTo(100.0));
            Assert.That(PlanetOrbit.ClampHeight(9000.0), Is.EqualTo(2000.0));

            Assert.That(PlanetOrbit.Height(1.02), Is.EqualTo(100.0).Within(1e-9));
            Assert.That(PlanetOrbit.Height(1.05), Is.EqualTo(2000.0).Within(1e-9));
            Assert.That(PlanetOrbit.Height(1.035), Is.EqualTo(1050.0).Within(1e-7));
            Assert.That(PlanetOrbit.Height(1.0), Is.EqualTo(100.0));
            Assert.That(PlanetOrbit.Height(5.0), Is.EqualTo(2000.0));
        }

        // #2 — one 5 km tile on a 6,000 km planet is 0.000833 rad; a smaller moon turns more.
        [Test]
        public void Angle_IsTheTileDistanceOverTheBodyRadius()
        {
            double tileAngle = PlanetOrbit.AngleRadians(
                SolarSystemConstants.SurfacePatchSize,
                RadiusKm);
            Assert.That(tileAngle, Is.EqualTo(5.0 / 6000.0).Within(1e-15));
            Assert.That(tileAngle, Is.EqualTo(0.000833).Within(1e-6));

            double moonAngle = PlanetOrbit.AngleRadians(
                SolarSystemConstants.SurfacePatchSize,
                240.0);
            Assert.That(moonAngle, Is.GreaterThan(tileAngle));
            Assert.That(moonAngle, Is.EqualTo(5.0 / 240.0).Within(1e-15));

            Assert.That(PlanetOrbit.AngleRadians(100.0, RadiusKm), Is.EqualTo(1.0 / 6000.0).Within(1e-15));
        }

        // #3 — the camera orbits along the great circle of the offset, its up is the normal there,
        // and the heading over the ground is kept as it orbits.
        [Test]
        public void Place_OrbitsTheBodyAndKeepsTheHeading()
        {
            var normal = new Vec3d(0.0, 0.0, 1.0);
            var east = new Vec3d(1.0, 0.0, 0.0);
            var north = new Vec3d(0.0, 1.0, 0.0);

            PlanetOrbitPlace place = PlanetOrbit.Place(
                normal,
                east,
                north,
                500.0,
                0.0,
                100.0,
                RadiusUnits,
                RadiusKm);

            double angle = PlanetOrbit.AngleRadians(500.0, RadiusKm);

            // The up is the normal at the place, and the place is that normal times the distance.
            Assert.That(place.Normal.SqrLength, Is.EqualTo(1.0).Within(1e-12));
            Assert.That(Dot(place.Normal, place.Position.Normalized), Is.EqualTo(1.0).Within(1e-12));
            Assert.That(
                place.Position.Length,
                Is.EqualTo(RadiusUnits * 1.02).Within(1e-6));
            Assert.That(place.Normal.X, Is.EqualTo(System.Math.Sin(angle)).Within(1e-12));
            Assert.That(place.Normal.Z, Is.EqualTo(System.Math.Cos(angle)).Within(1e-12));

            // The tangent frame is still perpendicular to the normal, and north did not twist.
            Assert.That(Dot(place.East, place.Normal), Is.EqualTo(0.0).Within(1e-12));
            Assert.That(Dot(place.North, place.Normal), Is.EqualTo(0.0).Within(1e-12));
            Assert.That(Dot(place.North, north), Is.EqualTo(1.0).Within(1e-12));

            // Height 2000 is the full 1.05 radii.
            PlanetOrbitPlace high = PlanetOrbit.Place(
                normal, east, north, 0.0, 0.0, 2000.0, RadiusUnits, RadiusKm);
            Assert.That(
                high.Position.Length,
                Is.EqualTo(RadiusUnits * 1.05).Within(1e-6));
            Assert.That(high.Normal, Is.EqualTo(normal));

            // At the landing point the frame is the landing frame.
            PlanetOrbitPlace landing = PlanetOrbit.Place(
                normal, east, north, 0.0, 0.0, 100.0, RadiusUnits, RadiusKm);
            Assert.That(landing.Normal.X, Is.EqualTo(0.0).Within(1e-12));
            Assert.That(landing.Normal.Z, Is.EqualTo(1.0).Within(1e-12));
            Assert.That(landing.East.X, Is.EqualTo(1.0).Within(1e-12));
            Assert.That(landing.North.Y, Is.EqualTo(1.0).Within(1e-12));
        }

        private static double Dot(in Vec3d a, in Vec3d b)
        {
            return a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        }
    }
}
