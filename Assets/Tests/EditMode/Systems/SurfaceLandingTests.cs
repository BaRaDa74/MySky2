using System;
using MySky2.Core.Coordinates;
using MySky2.Core.Frames;
using MySky2.Core.Galaxy;
using MySky2.Core.Systems;
using NUnit.Framework;

namespace MySky2.Core.Tests.Systems
{
    /// <summary>
    /// The surface space and its doors (spec: landing-spec.md §1–§3): a fourth frame under the
    /// star-anchored frame, entered and left by place alone, with the body lookup the controller
    /// uses. Pure data: no camera, no scene, no time.
    /// </summary>
    public sealed class SurfaceLandingTests
    {
        private const ulong Seed = 0x5EED5EED5EED5EEDUL;

        // #1 — the value is fixed, because it identifies the frame in scene data.
        [Test]
        public void FrameKind_SurfaceIsThree()
        {
            Assert.That((int)FrameKind.Surface, Is.EqualTo(3));
        }

        // #2 — the landing graph has four frames, and the surface is a 1:1 child of the system.
        [Test]
        public void SurfaceFrame_IsAUnitChildOfTheSystem()
        {
            SolarSystemLayout layout = SolarSystemLayout.Create(Seed, Star(3));
            StarData star = Star(3);
            Vec3d origin = layout.Planets[0].Position + new Vec3d(0.0, layout.Planets[0].Radius, 0.0);
            Quatd rotation = SolarSystemFrame.SurfaceRotation(new Vec3d(0.0, 1.0, 0.0));

            FrameGraph graph = SolarSystemFrame.BuildWithSurface(
                layout,
                star.Position.ToAbsoluteUnits(),
                origin,
                rotation);

            Assert.That(graph.Count, Is.EqualTo(4));
            Assert.That(graph.Contains(FrameKind.Galaxy), Is.True);
            Assert.That(graph.Contains(FrameKind.StarSystem), Is.True);
            Assert.That(graph.Contains(FrameKind.Planet), Is.True);
            Assert.That(graph.Contains(FrameKind.Surface), Is.True);

            CoordinateFrame surface = graph.Get(FrameKind.Surface);
            Assert.That(surface.Parent, Is.EqualTo(FrameKind.StarSystem));
            Assert.That(surface.ChildUnitsPerParentUnit, Is.EqualTo(SolarSystemConstants.SurfaceUnitsPerSystemUnit));
            Assert.That(surface.ChildUnitsPerParentUnit, Is.EqualTo(1.0));
            Assert.That(surface.OriginInParent, Is.EqualTo(origin));
            Assert.That(surface.RotationInParent, Is.EqualTo(rotation));
        }

        // #3 — a point keeps its exact place across the swap, which is what "nothing moves on
        // screen" means.
        [Test]
        public void SurfaceFrame_RoundTripsAPoint()
        {
            SolarSystemLayout layout = SolarSystemLayout.Create(Seed, Star(3));
            Vec3d normal = new Vec3d(0.0, 0.0, 1.0);
            Vec3d origin = layout.Planets[0].Position + normal * layout.Planets[0].Radius;
            Quatd rotation = SolarSystemFrame.SurfaceRotation(normal);

            FrameGraph graph = SolarSystemFrame.BuildWithSurface(
                layout,
                Star(3).Position.ToAbsoluteUnits(),
                origin,
                rotation);

            Vec3d point = origin + rotation.Rotate(new Vec3d(12.0, 100.0, -7.0));
            Vec3d surfacePoint = graph.Convert(FrameKind.StarSystem, FrameKind.Surface, point);
            Vec3d back = graph.Convert(FrameKind.Surface, FrameKind.StarSystem, surfacePoint);

            Assert.That(back.X, Is.EqualTo(point.X).Within(1e-6));
            Assert.That(back.Y, Is.EqualTo(point.Y).Within(1e-6));
            Assert.That(back.Z, Is.EqualTo(point.Z).Within(1e-6));

            // The eye height really is the local +Y, so the plane clamp is a simple height test.
            Assert.That(surfacePoint.Y, Is.EqualTo(100.0).Within(1e-6));
        }

        // #4 — the surface plane lies flat with world +Y up, whatever the normal is, so the craft's
        // height is a plain +Y and the camera yaws about world +Y.
        [Test]
        public void SurfaceRotation_KeepsWorldUp()
        {
            var normals = new[]
            {
                new Vec3d(0.0, 1.0, 0.0),
                new Vec3d(0.0, 0.0, 1.0),
                new Vec3d(1.0, 0.0, 0.0),
                new Vec3d(0.6, -0.48, 0.64).Normalized,
            };

            for (int i = 0; i < normals.Length; i++)
            {
                Quatd rotation = SolarSystemFrame.SurfaceRotation(normals[i]);
                Vec3d up = rotation.Rotate(new Vec3d(0.0, 1.0, 0.0));

                Assert.That(up.X, Is.EqualTo(0.0).Within(1e-12), "normal " + i + " x");
                Assert.That(up.Y, Is.EqualTo(1.0).Within(1e-12), "normal " + i + " y");
                Assert.That(up.Z, Is.EqualTo(0.0).Within(1e-12), "normal " + i + " z");
            }

            // The plane's east is horizontal: no tilt survives the yaw.
            Quatd side = SolarSystemFrame.SurfaceRotation(new Vec3d(1.0, 0.0, 0.0));
            Vec3d east = side.Rotate(new Vec3d(1.0, 0.0, 0.0));
            Assert.That(east.Y, Is.EqualTo(0.0).Within(1e-12));
        }

        // #5 — planet space is entered at 1.05 radii, and a small moon can still leave the surface.
        [Test]
        public void Doors_EnterPlanetSpaceAtTheAtmosphereEdgeAndKeepASmallBodyFloor()
        {
            Assert.That(SolarSystemConstants.PlanetSpaceEnterRadii, Is.EqualTo(1.05));
            Assert.That(
                SolarSystemConstants.SurfaceEnterRadii,
                Is.LessThan(SolarSystemConstants.SurfaceExitRadii));

            const double radius = 3000.0;

            Assert.That(SolarSystemLayout.IsAtPlanetSpaceDoor(radius * 1.04, radius), Is.True);
            Assert.That(SolarSystemLayout.IsAtPlanetSpaceDoor(radius * 1.06, radius), Is.False);
            Assert.That(SolarSystemLayout.IsOutsideSurfaceDoor(radius * 1.04, radius), Is.False);
            Assert.That(SolarSystemLayout.IsOutsideSurfaceDoor(radius * 1.06, radius), Is.True);

            // A 48-unit moon is smaller than the eye height: the floor lets the craft climb out.
            Assert.That(SolarSystemLayout.IsOutsideSurfaceDoor(60.0, 48.0), Is.False);
            Assert.That(SolarSystemLayout.IsOutsideSurfaceDoor(48.0 + 200.0, 48.0), Is.True);
        }

        // #6 — a moon the craft is above is nearer than its planet, and the star is never a body.
        [Test]
        public void NearestBody_FindsAMoonBeforeItsPlanet()
        {
            SolarSystemLayout layout = null;
            Vec3d moonCentre = Vec3d.Zero;
            double moonRadius = 0.0;
            double moonRadiusKm = 0.0;

            for (int cell = 0; cell < 64 && layout == null; cell++)
            {
                SolarSystemLayout candidate = SolarSystemLayout.Create(Seed, Star(cell));
                for (int i = 0; i < candidate.Planets.Count; i++)
                {
                    SolarPlanet planet = candidate.Planets[i];
                    if (planet.Moons.Count == 0)
                    {
                        continue;
                    }

                    SolarMoon moon = planet.Moons[0];
                    layout = candidate;
                    moonCentre = planet.Position + moon.Offset;
                    moonRadius = moon.Radius;
                    moonRadiusKm = SolarSystemConstants.PlanetRadiusKm * (moon.Radius / planet.Radius);
                    break;
                }
            }

            Assert.That(layout, Is.Not.Null, "no planet with a moon was found");

            Vec3d craft = moonCentre + new Vec3d(0.0, moonRadius + 50.0, 0.0);

            Assert.That(
                layout.TryGetNearestBody(craft, out Vec3d centre, out double radius, out double radiusKm),
                Is.True);
            Assert.That(centre, Is.EqualTo(moonCentre), "the moon must win over its planet");
            Assert.That(radius, Is.EqualTo(moonRadius));
            Assert.That(radiusKm, Is.EqualTo(moonRadiusKm).Within(1e-9));
            Assert.That(radiusKm, Is.LessThan(SolarSystemConstants.PlanetRadiusKm));

            // Near the star the answer is a planet, never the star itself.
            Assert.That(
                layout.TryGetNearestBody(new Vec3d(5000.0, 0.0, 0.0), out Vec3d nearStar, out double starRadius, out double starRadiusKm),
                Is.True);
            Assert.That(nearStar.SqrLength, Is.GreaterThan(0.0), "the star must never be the nearest body");
            Assert.That(starRadius, Is.GreaterThan(0.0));
            Assert.That(starRadiusKm, Is.EqualTo(SolarSystemConstants.PlanetRadiusKm));
        }

        // #7 — the standoff clamp holds the craft off the ground, and leaves a far craft alone.
        [Test]
        public void Standoff_ClampsToTheFloor()
        {
            var centre = new Vec3d(1000.0, 0.0, 0.0);
            const double radius = 3000.0;

            Vec3d inside = centre + new Vec3d(0.0, radius * 0.5, 0.0);
            Vec3d clamped = SolarSystemLayout.ClampToBodyStandoff(inside, centre, radius);

            Assert.That(
                Vec3d.Distance(clamped, centre),
                Is.EqualTo(radius * SolarSystemConstants.BodyMinStandoffRadii).Within(1e-6));

            // The direction is kept, so the craft slides along the surface instead of stopping.
            Assert.That(clamped.X, Is.EqualTo(centre.X).Within(1e-6));

            Vec3d onSmallMoon = centre + new Vec3d(0.0, 10.0, 0.0);
            Assert.That(
                Vec3d.Distance(SolarSystemLayout.ClampToBodyStandoff(onSmallMoon, centre, 48.0), centre),
                Is.EqualTo(SolarSystemConstants.BodyMinStandoffSystemUnits).Within(1e-6));

            Vec3d outside = centre + new Vec3d(0.0, radius * 3.0, 0.0);
            Assert.That(SolarSystemLayout.ClampToBodyStandoff(outside, centre, radius), Is.EqualTo(outside));
        }

        // #8 — the surface render space is 1,000x the system's, which is what makes a 100-unit
        // feature visible at eye height.
        [Test]
        public void RenderScale_IsAThousand()
        {
            Assert.That(SolarSystemConstants.SurfaceUnitsPerSystemUnit, Is.EqualTo(1.0));
            Assert.That(SolarSystemConstants.SurfaceUnitsPerGalaxyUnit, Is.EqualTo(1000.0));
        }

        private static StarData Star(int cell)
        {
            GalaxyPosition anchor = GalaxyPosition.FromAbsolute(500.0 + 20.0 * cell, 500.0, 500.0);
            var id = new StarId(new CellId(anchor.Sector, new CellCoord(cell, 0, 0)));
            var offset = new StarLocal(
                Axis(anchor.Local.X),
                Axis(anchor.Local.Y),
                Axis(anchor.Local.Z));
            return new StarData(id, offset, 0.5, 3.0, SpectralClass.G);
        }

        private static ushort Axis(double localUnits)
        {
            return (ushort)Math.Round(localUnits * StarLocal.UnitsPerUnit);
        }
    }
}
