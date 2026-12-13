using System;
using System.Collections.Generic;
using MySky2.Core.Approach;
using MySky2.Core.Coordinates;
using MySky2.Core.Frames;
using MySky2.Core.Galaxy;
using MySky2.Core.Systems;
using NUnit.Framework;

namespace MySky2.Core.Tests.Systems
{
    /// <summary>
    /// Stage 6.1 tests 1–13 (spec §12.1): the deterministic system layout, the star-anchored frame,
    /// the entry gate, the glide profile, the system speed model, the arrival framing and the exit
    /// volume. No GPU, no scene, no time: everything here is a pure function of data.
    /// </summary>
    public sealed class SolarSystemEntryTests
    {
        private const ulong Seed = 0x5EED5EED5EED5EEDUL;

        // #1 — the same star in the same galaxy is the same system, bit for bit.
        [Test]
        public void Layout_IsDeterministicForStar()
        {
            StarData star = Star(3);
            SolarSystemLayout first = SolarSystemLayout.Create(Seed, star);
            SolarSystemLayout second = SolarSystemLayout.Create(Seed, star);

            Assert.That(first.SystemSeed, Is.EqualTo(second.SystemSeed), "the system seed is not stable");
            Assert.That(first.Spectral, Is.EqualTo(second.Spectral));
            Assert.That(first.Yaw, Is.EqualTo(second.Yaw));
            Assert.That(second.Planets.Count, Is.EqualTo(first.Planets.Count));

            for (int i = 0; i < first.Planets.Count; i++)
            {
                SolarPlanet a = first.Planets[i];
                SolarPlanet b = second.Planets[i];

                Assert.That(b.Index, Is.EqualTo(i));
                Assert.That(b.OrbitRadius, Is.EqualTo(a.OrbitRadius), "planet " + i + " orbit radius");
                Assert.That(b.PhaseAngle, Is.EqualTo(a.PhaseAngle), "planet " + i + " phase");
                Assert.That(b.Position, Is.EqualTo(a.Position), "planet " + i + " position");
                Assert.That(b.Radius, Is.EqualTo(a.Radius), "planet " + i + " body radius");
            }
        }

        // #2 — without this, test 1 would also pass for a constant system.
        [Test]
        public void Layout_DiffersBetweenStars()
        {
            SolarSystemLayout a = SolarSystemLayout.Create(Seed, Star(3));
            SolarSystemLayout b = SolarSystemLayout.Create(Seed, Star(4));

            bool differs = a.SystemSeed != b.SystemSeed
                || a.Planets.Count != b.Planets.Count
                || a.Yaw != b.Yaw;

            for (int i = 0; i < a.Planets.Count && i < b.Planets.Count; i++)
            {
                if (a.Planets[i].Position != b.Planets[i].Position ||
                    a.Planets[i].Radius != b.Planets[i].Radius)
                {
                    differs = true;
                }
            }

            Assert.That(differs, Is.True, "two different stars produced identical systems");
        }

        // #3 — the layout is always inside the ranges the renderer and the exit volume assume.
        [Test]
        public void Layout_RangesAreValid()
        {
            for (ulong galaxySeed = 0; galaxySeed < 200; galaxySeed++)
            {
                SolarSystemLayout layout = SolarSystemLayout.Create(galaxySeed, Star(7));

                Assert.That(
                    layout.Planets.Count,
                    Is.InRange(SolarSystemConstants.PlanetCountMin, SolarSystemConstants.PlanetCountMax),
                    "planet count at seed " + galaxySeed);

                double previousOrbit = 0.0;
                for (int i = 0; i < layout.Planets.Count; i++)
                {
                    SolarPlanet planet = layout.Planets[i];

                    Assert.That(
                        planet.OrbitRadius,
                        Is.GreaterThan(previousOrbit),
                        "orbit radii must strictly increase (seed " + galaxySeed + ", planet " + i + ")");
                    Assert.That(planet.OrbitRadius, Is.GreaterThanOrEqualTo(SolarSystemConstants.OrbitRadiusFirst));
                    Assert.That(planet.OrbitRadius, Is.LessThanOrEqualTo(SolarSystemConstants.OrbitRadiusMax));

                    Assert.That(planet.Radius, Is.InRange(
                        SolarSystemConstants.PlanetRadiusMin,
                        SolarSystemConstants.PlanetRadiusMax));

                    // Planar by construction: the orbit is a circle in the system's XZ plane.
                    Assert.That(planet.Position.Y, Is.EqualTo(0.0));
                    Assert.That(
                        Math.Sqrt(planet.Position.X * planet.Position.X +
                                  planet.Position.Z * planet.Position.Z),
                        Is.EqualTo(planet.OrbitRadius).Within(1e-9));

                    // The outermost orbit must never start the craft outside the exit volume on
                    // arrival; the exit check lives in test 13.
                    previousOrbit = planet.OrbitRadius;
                }

                Assert.That(
                    layout.Planets[layout.Planets.Count - 1].OrbitRadius,
                    Is.LessThan(SolarSystemConstants.ExitRadiusXZ),
                    "the outer orbit must stay inside the exit radius");
            }
        }

        // #4 — the frame is 1,000:1 and still exposes the Planet frame for the F3 debug key.
        [Test]
        public void SystemFrame_ScalesBy1000()
        {
            StarData star = Star(2);
            SolarSystemLayout layout;
            FrameGraph graph = SolarSystemFrame.Create(Seed, star, out layout);

            CoordinateFrame system = graph.Get(FrameKind.StarSystem);
            Assert.That(system.ChildUnitsPerParentUnit, Is.EqualTo(1000.0));
            Assert.That(system.Parent, Is.EqualTo(FrameKind.Galaxy));
            Assert.That(system.OriginInParent, Is.EqualTo(star.Position.ToAbsoluteUnits()));

            Vec3d starAbsolute = star.Position.ToAbsoluteUnits();
            Vec3d entryInSystem = graph.Convert(
                FrameKind.Galaxy,
                FrameKind.StarSystem,
                starAbsolute + new Vec3d(25.0, 0.0, 0.0));

            Assert.That(entryInSystem.Length, Is.EqualTo(25000.0).Within(1e-9), "25 galaxy units must be 25,000 system units");
            Assert.That(entryInSystem.Y, Is.EqualTo(0.0).Within(1e-9));

            Assert.That(graph.Contains(FrameKind.Planet), Is.True, "F3 needs the Planet frame registered");
            Assert.That(graph.Get(FrameKind.Planet).Parent, Is.EqualTo(FrameKind.StarSystem));
            Assert.That(graph.Get(FrameKind.Planet).OriginInParent, Is.EqualTo(layout.Planets[0].Position));
            Assert.That(graph.Get(FrameKind.Planet).ChildUnitsPerParentUnit, Is.EqualTo(1000.0));
        }

        // #5 — entry and exit are position-preserving at both ends of the visit.
        [Test]
        public void EntryAndExit_RoundTripWithinTolerance()
        {
            StarData star = Star(1);
            SolarSystemLayout layout;
            FrameGraph graph = SolarSystemFrame.Create(Seed, star, out layout);

            Vec3d starAbsolute = star.Position.ToAbsoluteUnits();
            Vec3d bearing = new Vec3d(0.3, 0.5, -0.8).Normalized;

            foreach (double galaxyDistance in new[] { 25.0, 500.0 })
            {
                Vec3d galaxyPoint = starAbsolute + bearing * galaxyDistance;

                Vec3d inSystem = graph.Convert(FrameKind.Galaxy, FrameKind.StarSystem, galaxyPoint);
                Vec3d back = graph.Convert(FrameKind.StarSystem, FrameKind.Galaxy, inSystem);

                double error = Vec3d.Distance(galaxyPoint, back);
                double scale = Math.Max(1.0, galaxyPoint.Length);

                Assert.That(
                    error,
                    Is.LessThanOrEqualTo(1e-9 * scale),
                    "round trip at " + galaxyDistance + " galaxy units drifted by " + error);

                Assert.That(
                    inSystem.Length,
                    Is.EqualTo(galaxyDistance * 1000.0).Within(1e-9 * galaxyDistance * 1000.0),
                    "the 1,000:1 frame must scale the arrival distance exactly");
            }
        }

        // #6 — the star sits at the origin and the arrival bearing is unchanged: no teleport.
        [Test]
        public void FrameRotation_PreservesStarDirection()
        {
            StarData star = Star(5);
            SolarSystemLayout layout;
            FrameGraph graph = SolarSystemFrame.Create(Seed, star, out layout);

            Vec3d starAbsolute = star.Position.ToAbsoluteUnits();
            Vec3d galaxyDirection = new Vec3d(-0.42, 0.16, 0.89).Normalized;

            Vec3d atStar = graph.Convert(FrameKind.Galaxy, FrameKind.StarSystem, starAbsolute);
            Assert.That(atStar.Length, Is.LessThanOrEqualTo(1e-9), "the star must be the system origin");

            Vec3d inSystem = graph.Convert(
                FrameKind.Galaxy,
                FrameKind.StarSystem,
                starAbsolute + galaxyDirection * 25.0);

            Vec3d systemDirection = inSystem.Normalized;
            Vec3d backInGalaxy = graph.RotationToGalaxy(FrameKind.StarSystem).Rotate(systemDirection);

            Assert.That(
                Vec3d.Distance(galaxyDirection, backInGalaxy),
                Is.LessThanOrEqualTo(1e-9),
                "the bearing to the star changed across the frame conversion");

            // The frame's yaw is the layout's yaw, not an arbitrary constant: a second build of the
            // same layout rotates identically.
            Assert.That(
                graph.Get(FrameKind.StarSystem).RotationInParent,
                Is.EqualTo(Quatd.FromYaw(layout.Yaw)));
        }

        // #7 — the gate opens at the entry radius and not one centimetre outside it.
        [Test]
        public void EntryGate_RequiresEntryStage()
        {
            StarData star = Star(0);

            Assert.That(
                EntryGate.IsSatisfied(FrameKind.Galaxy, ApproachAt(star, 25.0), 0.0),
                Is.True,
                "25.0 u facing the star must arm entry");

            Assert.That(
                EntryGate.IsSatisfied(FrameKind.Galaxy, ApproachAt(star, 25.1), 0.0),
                Is.False,
                "25.1 u is outside the entry radius");

            Assert.That(
                EntryGate.IsSatisfied(FrameKind.Galaxy, StarApproach.None, 0.0),
                Is.False,
                "no star in range must not arm entry");

            Assert.That(
                EntryGate.IsSatisfied(FrameKind.StarSystem, ApproachAt(star, 25.0), 0.0),
                Is.False,
                "entry only fires from galaxy space");
        }

        // #8 — the 30° cone, including the case where the star is behind the craft.
        [Test]
        public void EntryGate_RequiresFacing()
        {
            StarData star = Star(0);
            StarApproach approach = ApproachAt(star, 25.0);
            Vec3d forward = new Vec3d(0.0, 0.0, 1.0);

            Assert.That(EntryGate.FacingAngleDegrees(forward, AtAngle(0.0)), Is.EqualTo(0.0).Within(1e-9));
            Assert.That(EntryGate.FacingAngleDegrees(forward, AtAngle(29.9)), Is.EqualTo(29.9).Within(1e-9));
            Assert.That(EntryGate.FacingAngleDegrees(forward, AtAngle(30.1)), Is.EqualTo(30.1).Within(1e-9));
            Assert.That(EntryGate.FacingAngleDegrees(forward, AtAngle(180.0)), Is.EqualTo(180.0).Within(1e-9));

            Assert.That(
                EntryGate.IsSatisfied(FrameKind.Galaxy, approach, EntryGate.FacingAngleDegrees(forward, AtAngle(29.9))),
                Is.True);
            Assert.That(
                EntryGate.IsSatisfied(FrameKind.Galaxy, approach, EntryGate.FacingAngleDegrees(forward, AtAngle(30.1))),
                Is.False);
            Assert.That(
                EntryGate.IsSatisfied(FrameKind.Galaxy, approach, EntryGate.FacingAngleDegrees(forward, AtAngle(180.0))),
                Is.False,
                "a star behind the craft must not capture it");

            // A zero-length direction cannot arm entry, and NaN never passes the gate.
            Assert.That(EntryGate.FacingAngleDegrees(Vec3d.Zero, forward), Is.EqualTo(180.0));
            Assert.That(EntryGate.IsSatisfied(FrameKind.Galaxy, approach, double.NaN), Is.False);
        }

        // #9 — the glide covers exactly 25,000 -> 20,000 in 2.5 s, easing at both ends.
        [Test]
        public void Glide_EndpointsAndDuration()
        {
            GlideProfile glide = GlideProfile.Standard;

            Assert.That(glide.Duration, Is.EqualTo(2.5));
            Assert.That(glide.DistanceAt(0.0), Is.EqualTo(25000.0).Within(1e-9));
            Assert.That(glide.DistanceAt(2.5), Is.EqualTo(20000.0).Within(1e-9));
            Assert.That(glide.DistanceAt(10.0), Is.EqualTo(20000.0).Within(1e-9), "past the end must not overshoot");

            // Smoothstep's midpoint is the average of the endpoints.
            Assert.That(glide.DistanceAt(1.25), Is.EqualTo(22500.0).Within(1e-9));

            // The average speed is the spec's 2,000 u/s.
            Assert.That(
                (glide.EntryDistance - glide.Standoff) / glide.Duration,
                Is.EqualTo(SolarSystemConstants.GlideAverageSpeed).Within(1e-9));

            double previous = glide.DistanceAt(0.0);
            for (int step = 1; step <= 100; step++)
            {
                double distance = glide.DistanceAt(step * 0.025);
                Assert.That(distance, Is.LessThanOrEqualTo(previous), "the glide must close monotonically");
                Assert.That(distance, Is.InRange(20000.0, 25000.0));
                previous = distance;
            }

            // Position follows the stored radial, so the craft stays on the arrival bearing.
            Vec3d radial = new Vec3d(1.0, 0.0, 0.0);
            Assert.That(glide.PositionAt(radial, 2.5).X, Is.EqualTo(20000.0).Within(1e-9));
            Assert.That(glide.PositionAt(radial, 2.5).Y, Is.EqualTo(0.0).Within(1e-9));
        }

        // #10 — entry fired inside the standoff pushes out to it over the same 2.5 s.
        [Test]
        public void Glide_InsideStandoffMovesOutward()
        {
            GlideProfile glide = GlideProfile.FromDistance(18000.0);

            Assert.That(glide.EntryDistance, Is.EqualTo(18000.0));
            Assert.That(glide.DistanceAt(0.0), Is.EqualTo(18000.0).Within(1e-9));
            Assert.That(glide.DistanceAt(2.5), Is.EqualTo(20000.0).Within(1e-9));

            double previous = glide.DistanceAt(0.0);
            for (int step = 1; step <= 50; step++)
            {
                double distance = glide.DistanceAt(step * 0.05);
                Assert.That(distance, Is.GreaterThanOrEqualTo(previous), "the outward glide must be monotonic");
                previous = distance;
            }

            // A non-finite measured distance falls back to the designed profile instead of throwing
            // mid-glide.
            Assert.That(GlideProfile.FromDistance(double.NaN).EntryDistance, Is.EqualTo(25000.0));
        }

        // #11 — the wheel number is unchanged; one wheel unit is 100 system units per second.
        [Test]
        public void SystemSpeed_IsOneTenthOfFrameFeel()
        {
            Assert.That(
                SolarSystemLayout.SystemUnitsPerSecond(100.0),
                Is.EqualTo(10000.0).Within(1e-6),
                "wheel 100 must mean 10,000 u/s inside a system");

            Assert.That(
                SolarSystemLayout.SystemUnitsPerSecond(100.0),
                Is.EqualTo(100.0 * SolarSystemConstants.StarSystemUnitsPerGalaxyUnit *
                             SolarSystemConstants.SystemSpeedFactor).Within(1e-6));

            Assert.That(
                SolarSystemLayout.SystemUnitsPerSecond(1.0),
                Is.EqualTo(100.0).Within(1e-9),
                "the slowest wheel setting is still a usable 100 u/s in the frame");
        }

        // #12 — the constants really do frame the star at 30% of a 60-degree view.
        [Test]
        public void StarAngularSize_AtStandoffIsThirtyPercent()
        {
            double fraction = SolarSystemLayout.StarScreenFraction(60.0);

            Assert.That(
                fraction,
                Is.EqualTo(SolarSystemConstants.StarTargetScreenFraction).Within(0.005),
                "the star must cover about 30% of viewport height on arrival");

            double standoff = SolarSystemLayout.StandoffForScreenFraction(
                SolarSystemConstants.StarTargetScreenFraction,
                60.0);

            Assert.That(
                standoff,
                Is.EqualTo(SolarSystemConstants.StandoffSystem).Within(50.0),
                "the 3,500-unit star and the 20,000-unit standoff are not the same framing");

            // Angular diameter for the HUD/spec table: about 19.9 degrees.
            double diameterDegrees =
                2.0 * Math.Atan(SolarSystemConstants.StarVisualRadius / SolarSystemConstants.StandoffSystem) *
                (180.0 / Math.PI);
            Assert.That(diameterDegrees, Is.EqualTo(19.86).Within(0.05));

            Assert.That(SolarSystemLayout.StarScreenFraction(0.0), Is.EqualTo(0.0));
        }

        // #13 — the exit ellipsoid, and the proof that entry can never land outside it.
        [Test]
        public void ExitVolume_BoundaryAndEntrySafety()
        {
            Assert.That(
                SolarSystemLayout.IsOutsideExitVolume(new Vec3d(499999.0, 0.0, 0.0)),
                Is.False);
            Assert.That(
                SolarSystemLayout.IsOutsideExitVolume(new Vec3d(0.0, 49999.0, 0.0)),
                Is.False);
            Assert.That(
                SolarSystemLayout.IsOutsideExitVolume(new Vec3d(500001.0, 0.0, 0.0)),
                Is.True);
            Assert.That(
                SolarSystemLayout.IsOutsideExitVolume(new Vec3d(0.0, 50001.0, 0.0)),
                Is.True);

            // The surface itself counts as outside, so the boundary is unambiguous.
            Assert.That(
                SolarSystemLayout.IsOutsideExitVolume(new Vec3d(500000.0, 0.0, 0.0)),
                Is.True);
            Assert.That(
                SolarSystemLayout.IsOutsideExitVolume(new Vec3d(0.0, 50000.0, 0.0)),
                Is.True);

            // Entry is safe: at 25,000 units no direction is outside the ellipsoid, including
            // straight up the plane normal, which is the worst case (25,000 / 50,000 = 0.5).
            for (int i = 0; i < 512; i++)
            {
                Vec3d direction = SpherePoint(i);
                Vec3d entryPoint = direction * SolarSystemConstants.EntryDistanceSystem;

                Assert.That(
                    SolarSystemLayout.IsOutsideExitVolume(entryPoint),
                    Is.False,
                    "entry at 25,000 units left the system along " + direction);
            }

            Assert.That(
                SolarSystemLayout.IsOutsideExitVolume(new Vec3d(0.0, 25000.0, 0.0)),
                Is.False,
                "a polar approach must survive the glide");

            // The star clamp holds the craft outside the body without changing its bearing.
            Vec3d clamped = SolarSystemLayout.ClampToMinStarDistance(new Vec3d(100.0, 0.0, 0.0));
            Assert.That(clamped.Length, Is.EqualTo(SolarSystemConstants.MinStarDistance).Within(1e-9));
            Assert.That(clamped.X, Is.EqualTo(SolarSystemConstants.MinStarDistance).Within(1e-9));

            Vec3d outside = new Vec3d(0.0, 0.0, 9000.0);
            Assert.That(SolarSystemLayout.ClampToMinStarDistance(outside), Is.EqualTo(outside));
        }

        // #14 — moons are part of the deterministic system, not a per-session choice.
        [Test]
        public void Moons_AreDeterministicForStar()
        {
            StarData star = Star(3);
            SolarSystemLayout first = SolarSystemLayout.Create(Seed, star);
            SolarSystemLayout second = SolarSystemLayout.Create(Seed, star);

            for (int i = 0; i < first.Planets.Count; i++)
            {
                IReadOnlyList<SolarMoon> a = first.Planets[i].Moons;
                IReadOnlyList<SolarMoon> b = second.Planets[i].Moons;

                Assert.That(b.Count, Is.EqualTo(a.Count), "moon count of planet " + i);

                for (int m = 0; m < a.Count; m++)
                {
                    Assert.That(b[m].Index, Is.EqualTo(m));
                    Assert.That(b[m].OrbitRadius, Is.EqualTo(a[m].OrbitRadius), "planet " + i + " moon " + m + " orbit");
                    Assert.That(b[m].PhaseAngle, Is.EqualTo(a[m].PhaseAngle), "planet " + i + " moon " + m + " phase");
                    Assert.That(b[m].Offset, Is.EqualTo(a[m].Offset), "planet " + i + " moon " + m + " offset");
                    Assert.That(b[m].Radius, Is.EqualTo(a[m].Radius), "planet " + i + " moon " + m + " radius");
                }
            }
        }

        // #15 — every moon is 4–10 planet radii out, 0.04–0.14 of the planet across, and in the plane.
        [Test]
        public void Moons_RangesAreValid()
        {
            for (ulong galaxySeed = 0; galaxySeed < 200; galaxySeed++)
            {
                SolarSystemLayout layout = SolarSystemLayout.Create(galaxySeed, Star(7));

                for (int i = 0; i < layout.Planets.Count; i++)
                {
                    SolarPlanet planet = layout.Planets[i];
                    IReadOnlyList<SolarMoon> moons = planet.Moons;

                    Assert.That(
                        moons.Count,
                        Is.InRange(SolarSystemConstants.MoonCountMin, SolarSystemConstants.MoonCountMax),
                        "moon count of planet " + i + " at seed " + galaxySeed);

                    for (int m = 0; m < moons.Count; m++)
                    {
                        SolarMoon moon = moons[m];

                        Assert.That(moon.Index, Is.EqualTo(m));
                        Assert.That(
                            moon.OrbitRadius,
                            Is.GreaterThanOrEqualTo(SolarSystemConstants.MoonOrbitMinRadii * planet.Radius),
                            "planet " + i + " moon " + m + " orbit is inside the planet");
                        Assert.That(
                            moon.OrbitRadius,
                            Is.LessThanOrEqualTo(SolarSystemConstants.MoonOrbitMaxRadii * planet.Radius));
                        Assert.That(
                            moon.Radius,
                            Is.GreaterThanOrEqualTo(SolarSystemConstants.MoonRadiusMinFraction * planet.Radius));
                        Assert.That(
                            moon.Radius,
                            Is.LessThanOrEqualTo(SolarSystemConstants.MoonRadiusMaxFraction * planet.Radius));

                        // Planar by construction, and the offset is the orbit itself.
                        Assert.That(moon.Offset.Y, Is.EqualTo(0.0));
                        Assert.That(moon.Offset.Length, Is.EqualTo(moon.OrbitRadius).Within(1e-9));
                        Assert.That(
                            moon.Offset.X,
                            Is.EqualTo(moon.OrbitRadius * Math.Cos(moon.PhaseAngle)).Within(1e-6));
                    }
                }
            }
        }

        // #16 — the outermost planet is at 450,000 and a moon adds at most 40,000, so no moon can
        // start a visit outside the exit volume.
        [Test]
        public void Moons_StayInsideExitVolume()
        {
            for (ulong galaxySeed = 0; galaxySeed < 200; galaxySeed++)
            {
                SolarSystemLayout layout = SolarSystemLayout.Create(galaxySeed, Star(9));

                for (int i = 0; i < layout.Planets.Count; i++)
                {
                    SolarPlanet planet = layout.Planets[i];

                    for (int m = 0; m < planet.Moons.Count; m++)
                    {
                        Vec3d position = planet.Position + planet.Moons[m].Offset;

                        Assert.That(
                            SolarSystemLayout.IsOutsideExitVolume(position),
                            Is.False,
                            "planet " + i + " moon " + m + " is outside the exit volume at seed " + galaxySeed);
                    }
                }
            }
        }

        // #17 — the distance scale: true size near the body, then it shrinks with the distance and
        // stops at a floor ten times smaller than the old 4x enlargement.
        [Test]
        public void VisualScale_IsTrueNearAndSmallestFar()
        {
            const double radius = 3000.0;
            double near = SolarSystemConstants.BodyNearRadii * radius;
            double floor = SolarSystemConstants.BodyFarVisualScale;

            // The floor is the old cap divided by ten: 4 -> 0.4.
            Assert.That(floor, Is.EqualTo(0.4).Within(1e-12));

            Assert.That(BodyVisualScale.Factor(radius, 0.0), Is.EqualTo(1.0));
            Assert.That(BodyVisualScale.Factor(radius, near * 0.5), Is.EqualTo(1.0));
            Assert.That(BodyVisualScale.Factor(radius, near), Is.EqualTo(1.0));

            // Twice the near distance is half the true size, so the drawn angle falls with distance.
            Assert.That(BodyVisualScale.Factor(radius, near * 2.0), Is.EqualTo(0.5).Within(1e-9));
            Assert.That(BodyVisualScale.Factor(radius, near / floor), Is.EqualTo(floor).Within(1e-9));
            Assert.That(BodyVisualScale.Factor(radius, near * 1000.0), Is.EqualTo(floor));
            Assert.That(BodyVisualScale.Factor(radius, double.PositiveInfinity), Is.EqualTo(floor));

            double previous = 1.0;
            for (int step = 0; step <= 200; step++)
            {
                double distance = near * 2.0 * step / 200.0;
                double factor = BodyVisualScale.Factor(radius, distance);

                Assert.That(factor, Is.LessThanOrEqualTo(previous), "the factor went up at " + distance);
                Assert.That(factor, Is.InRange(floor, 1.0));
                previous = factor;
            }

            Assert.That(BodyVisualScale.VisualRadius(radius, near * 2.0), Is.EqualTo(radius * 0.5).Within(1e-6));
            Assert.That(BodyVisualScale.VisualRadius(radius, 1e9), Is.EqualTo(radius * floor).Within(1e-6));

            // A body with no radius cannot be scaled and must not divide by zero.
            Assert.That(BodyVisualScale.Factor(0.0, 1e6), Is.EqualTo(1.0));
        }

        // #18 — the two rules together: the moon's offset is drawn at the planet's factor, so the moon
        // keeps its 4–10 planet radii of room and stays outside the planet's drawn sphere.
        [Test]
        public void VisualScale_KeepsMoonsOutsideTheDrawnPlanet()
        {
            for (ulong galaxySeed = 0; galaxySeed < 50; galaxySeed++)
            {
                SolarSystemLayout layout = SolarSystemLayout.Create(galaxySeed, Star(5));

                for (int i = 0; i < layout.Planets.Count; i++)
                {
                    SolarPlanet planet = layout.Planets[i];

                    for (int m = 0; m < planet.Moons.Count; m++)
                    {
                        SolarMoon moon = planet.Moons[m];

                        // At range the planet is at its floor, which is where it takes the least room.
                        double factor = BodyVisualScale.Factor(planet.Radius, 100000.0);
                        double drawnPlanetRadius = planet.Radius * factor;
                        double drawnOffset = moon.OrbitRadius * factor;
                        double drawnMoonRadius = BodyVisualScale.MoonVisualRadius(moon.Radius, 100000.0);

                        Assert.That(
                            drawnOffset,
                            Is.GreaterThan(drawnPlanetRadius + drawnMoonRadius),
                            "planet " + i + " moon " + m + " overlaps its grown planet at seed " + galaxySeed);
                    }
                }
            }
        }

        // #19 — a moon stays a small fraction of its planet. Far away it is drawn at half its true
        // ratio; only a craft close to the moon sees it at true size.
        [Test]
        public void VisualScale_KeepsMoonsSmallUntilClose()
        {
            const double far = 200000.0;
            double moonFloor = SolarSystemConstants.MoonFarVisualScale;

            for (ulong galaxySeed = 0; galaxySeed < 50; galaxySeed++)
            {
                SolarSystemLayout layout = SolarSystemLayout.Create(galaxySeed, Star(6));

                for (int i = 0; i < layout.Planets.Count; i++)
                {
                    SolarPlanet planet = layout.Planets[i];

                    for (int m = 0; m < planet.Moons.Count; m++)
                    {
                        SolarMoon moon = planet.Moons[m];
                        double trueRatio = moon.Radius / planet.Radius;

                        // Far from the whole system both bodies are at their floors, so the drawn ratio
                        // is exactly half the true one: a moon, not a second planet.
                        Assert.That(
                            BodyVisualScale.Factor(planet.Radius, far),
                            Is.EqualTo(SolarSystemConstants.BodyFarVisualScale));
                        Assert.That(BodyVisualScale.MoonFactor(moon.Radius, far), Is.EqualTo(moonFloor));
                        Assert.That(
                            BodyVisualScale.MoonVisualRadius(moon.Radius, far) / BodyVisualScale.VisualRadius(planet.Radius, far),
                            Is.EqualTo(trueRatio * 0.5).Within(1e-12),
                            "planet " + i + " moon " + m + " is too large at range, seed " + galaxySeed);

                        // Right beside the moon it is drawn at true size, which is still its true
                        // fraction of the planet.
                        Assert.That(
                            BodyVisualScale.MoonVisualRadius(moon.Radius, 4.0 * moon.Radius),
                            Is.EqualTo(moon.Radius).Within(1e-9));

                        // At every distance a moon is at most true size and never below its floor.
                        foreach (double radii in new[] { 2.0, 8.0, 16.0, 32.0, 64.0, 1000.0 })
                        {
                            double distance = radii * moon.Radius;
                            double moonFactor = BodyVisualScale.MoonFactor(moon.Radius, distance);

                            Assert.That(moonFactor, Is.InRange(moonFloor, 1.0));
                        }

                        // Readable as a moon and not as a planet: far away it is half the true ratio.
                        Assert.That(trueRatio * 0.5, Is.LessThan(trueRatio));
                    }
                }
            }
        }

        // #20 — a planet sets no speed limit outside the band where it starts to slow, and it holds
        // the craft at the orbit radius with a fraction of the wheel's speed.
        [Test]
        public void BodySpeed_IsFullOutsideTheBrakeAndHoldsAtOrbit()
        {
            const double radius = 3000.0;
            double brake = SolarSystemConstants.BodyBrakeRadii * radius;
            double orbit = SolarSystemConstants.BodyOrbitRadii * radius;

            Assert.That(
                SolarSystemConstants.BodyBrakeRadii,
                Is.EqualTo(SolarSystemConstants.BodyNearRadii * SolarSystemConstants.BodyBrakeMultiple).Within(1e-12),
                "the brake must start a fixed multiple of the near radius out");
            Assert.That(
                BodyVisualScale.Factor(radius, brake * 1.001),
                Is.InRange(SolarSystemConstants.BodyFarVisualScale, 1.0),
                "the brake sits inside the shrinking band, not at the floor");
            Assert.That(
                brake,
                Is.LessThan(SolarSystemConstants.BodyNearRadii / SolarSystemConstants.BodyFarVisualScale * radius),
                "the brake starts closer than where the drawn size reaches its floor");

            Assert.That(BodySpeedLimit.Fraction(brake * 1.001, radius), Is.EqualTo(1.0));
            Assert.That(BodySpeedLimit.Fraction(brake * 10.0, radius), Is.EqualTo(1.0));
            // At the hold radius the fraction is the hold speed, not zero.
            Assert.That(
                BodySpeedLimit.Fraction(orbit, radius),
                Is.EqualTo(SolarSystemConstants.BodyOrbitSpeedFraction).Within(1e-9));
            Assert.That(
                BodySpeedLimit.Fraction(orbit * 0.999, radius),
                Is.EqualTo(SolarSystemConstants.BodyOrbitSpeedFraction).Within(1e-9));
            Assert.That(
                BodySpeedLimit.Fraction(orbit * 0.5, radius),
                Is.EqualTo(SolarSystemConstants.BodyOrbitSpeedFraction).Within(1e-9));

            // Halfway through the band the fraction is the hold speed plus the part of the band left.
            double mid = (brake + orbit) * 0.5;
            double floor = SolarSystemConstants.BodyOrbitSpeedFraction;
            Assert.That(
                BodySpeedLimit.Fraction(mid, radius),
                Is.EqualTo(floor + (1.0 - floor) * (mid - orbit) / (brake - orbit)).Within(1e-9));

            // Closer is never faster, and the fraction stays in [0, 1]: it can only slow the craft.
            double previous = 1.0;
            for (int step = 0; step <= 200; step++)
            {
                double distance = brake * 2.0 + (orbit - brake * 2.0) * (step / 200.0);
                double fraction = BodySpeedLimit.Fraction(distance, radius);

                Assert.That(fraction, Is.LessThanOrEqualTo(previous), "the fraction went up at " + distance);
                Assert.That(fraction, Is.InRange(SolarSystemConstants.BodyOrbitSpeedFraction, 1.0));
                previous = fraction;
            }

            // No radius and no distance means no limit, and nothing throws.
            Assert.That(BodySpeedLimit.Fraction(1e6, 0.0), Is.EqualTo(1.0));
            Assert.That(BodySpeedLimit.Fraction(double.NaN, radius), Is.EqualTo(1.0));
            Assert.That(
                BodySpeedLimit.Fraction(0.0, radius),
                Is.EqualTo(SolarSystemConstants.BodyOrbitSpeedFraction).Within(1e-9));
        }

        // #21 — the moon band is the same multiple of its near radius, and in system units it is
        // closer than the planet's: a moon is smaller, so the craft gets closer before it slows.
        [Test]
        public void BodySpeed_MoonBrakesLaterAndTighter()
        {
            Assert.That(SolarSystemConstants.BodyBrakeRadii, Is.EqualTo(9.6).Within(1e-12));
            Assert.That(SolarSystemConstants.MoonBrakeRadii, Is.EqualTo(19.2).Within(1e-12));
            Assert.That(
                SolarSystemConstants.MoonBrakeRadii,
                Is.EqualTo(SolarSystemConstants.MoonNearRadii * SolarSystemConstants.BodyBrakeMultiple).Within(1e-12));
            Assert.That(SolarSystemConstants.BodyOrbitRadii, Is.GreaterThan(1.0), "the orbit band must be outside the body");
            Assert.That(SolarSystemConstants.MoonOrbitRadii, Is.GreaterThan(1.0));

            for (ulong galaxySeed = 0; galaxySeed < 50; galaxySeed++)
            {
                SolarSystemLayout layout = SolarSystemLayout.Create(galaxySeed, Star(8));

                for (int i = 0; i < layout.Planets.Count; i++)
                {
                    SolarPlanet planet = layout.Planets[i];

                    for (int m = 0; m < planet.Moons.Count; m++)
                    {
                        SolarMoon moon = planet.Moons[m];
                        double orbit = SolarSystemConstants.MoonOrbitRadii * moon.Radius;
                        double brake = SolarSystemConstants.MoonBrakeRadii * moon.Radius;

                        // In system units the moon brakes closer than its planet does: it is smaller,
                        // so the craft gets closer before the speed falls.
                        Assert.That(
                            brake,
                            Is.LessThan(SolarSystemConstants.BodyBrakeRadii * planet.Radius),
                            "planet " + i + " moon " + m + " brakes farther out than its planet, seed " + galaxySeed);
                        Assert.That(
                            orbit,
                            Is.LessThan(SolarSystemConstants.BodyOrbitRadii * planet.Radius),
                            "planet " + i + " moon " + m + " is held farther out than its planet, seed " + galaxySeed);

                        // At a hair outside the band the moon sets no fraction at all; a hair inside it
                        // sets a small one, so the band never starts with a jolt.
                        Assert.That(
                            BodySpeedLimit.MoonFraction(brake * 1.001, moon.Radius),
                            Is.EqualTo(1.0),
                            "planet " + i + " moon " + m + " brakes outside its band, seed " + galaxySeed);
                        Assert.That(BodySpeedLimit.MoonFraction(brake * 0.999, moon.Radius), Is.InRange(0.0, 1.0));
                        Assert.That(
                            BodySpeedLimit.MoonFraction(orbit * 0.999, moon.Radius),
                            Is.EqualTo(SolarSystemConstants.BodyOrbitSpeedFraction).Within(1e-9));
                        Assert.That(
                            BodySpeedLimit.MoonFraction(orbit * 2.0, moon.Radius),
                            Is.GreaterThan(0.0),
                            "planet " + i + " moon " + m + " holds the craft too far out");

                        // The band opens well outside the hold radius, and the distance that decides it
                        // is the one to the moon, not to its planet.
                        Assert.That(brake, Is.GreaterThan(orbit));
                        Assert.That(
                            BodySpeedLimit.MoonFraction(10.0 * moon.Radius, moon.Radius),
                            Is.LessThan(BodySpeedLimit.MoonFraction(15.0 * moon.Radius, moon.Radius)),
                            "planet " + i + " moon " + m + " brakes slower farther out");
                    }
                }
            }
        }

        // #22 — at the orbit band the craft still moves, at the hold speed. Impact with the body is
        // not tested here; surface landing covers it.
        [Test]
        public void BodySpeed_KeepsMovingAtTheOrbitBand()
        {
            const double radius = 3000.0;
            double orbit = SolarSystemConstants.BodyOrbitRadii * radius;

            Assert.That(
                BodySpeedLimit.Fraction(orbit, radius),
                Is.EqualTo(SolarSystemConstants.BodyOrbitSpeedFraction).Within(1e-9),
                "the craft must keep moving at the orbit band");

            // The hold speed is above zero, so the craft covers less distance but does not stop.
            Assert.That(SolarSystemConstants.BodyOrbitSpeedFraction, Is.GreaterThan(0.0));

            // The orbit band is outside the drawn body: at 2 radii the planet is drawn at true size.
            Assert.That(BodyVisualScale.VisualRadius(radius, orbit), Is.EqualTo(radius).Within(1e-9));
        }

        // #23 — every planet has a surface type and a geography seed, every system shows at least
        // one Earth-like planet, and the seed is a pure function of the system seed and the index.
        // A change to the surface rule therefore cannot regenerate a coastline.
        [Test]
        public void Layout_PlanetsHaveASurfaceAndAStableGeographySeed()
        {
            for (ulong galaxySeed = 0; galaxySeed < 200; galaxySeed++)
            {
                SolarSystemLayout layout = SolarSystemLayout.Create(galaxySeed, Star(7));
                bool anyEarthLike = false;

                for (int i = 0; i < layout.Planets.Count; i++)
                {
                    SolarPlanet planet = layout.Planets[i];

                    Assert.That(
                        planet.Surface == PlanetSurface.Barren || planet.Surface == PlanetSurface.EarthLike,
                        "planet " + i + " has an unknown surface");

                    Assert.That(
                        planet.GeographySeed,
                        Is.EqualTo(SolarSystemLayout.GeographySeedFor(layout.SystemSeed, i)),
                        "planet " + i + " seed is not a function of the system seed and the index alone");

                    if (planet.Surface == PlanetSurface.EarthLike)
                    {
                        anyEarthLike = true;
                    }
                }

                Assert.That(anyEarthLike, Is.True, "seed " + galaxySeed + " has no Earth-like planet");
            }
        }

        // #24 — the seeds differ between stars and between the planets of one star, so no two
        // planets share a coastline.
        [Test]
        public void Layout_GeographySeedsVary()
        {
            SolarSystemLayout first = SolarSystemLayout.Create(Seed, Star(3));
            SolarSystemLayout second = SolarSystemLayout.Create(Seed, Star(4));

            var seeds = new HashSet<ulong>();
            for (int i = 0; i < first.Planets.Count; i++)
            {
                ulong seed = first.Planets[i].GeographySeed;
                Assert.That(seed, Is.Not.EqualTo(0UL));
                Assert.That(seeds.Add(seed), Is.True, "planet " + i + " shares its geography seed");
            }

            int shared = Math.Min(first.Planets.Count, second.Planets.Count);
            for (int i = 0; i < shared; i++)
            {
                Assert.That(
                    first.Planets[i].GeographySeed,
                    Is.Not.EqualTo(second.Planets[i].GeographySeed),
                    "two stars gave planet " + i + " the same geography seed");
            }
        }

        /// <summary>
        /// One star on the 1/16-unit lattice. <paramref name="cell"/> changes both the identity and the
        /// position, so two of these are genuinely different stars rather than relabelled copies.
        /// </summary>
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

        private static StarApproach ApproachAt(in StarData star, double distance)
        {
            ApproachStage stage = distance <= 25.0 ? ApproachStage.Entry : ApproachStage.Capture;
            return new StarApproach(star.Id, distance, stage, 0.15f);
        }

        /// <summary>A unit direction in the XZ plane at <paramref name="degrees"/> from +Z.</summary>
        private static Vec3d AtAngle(double degrees)
        {
            double radians = degrees * (Math.PI / 180.0);
            return new Vec3d(Math.Sin(radians), 0.0, Math.Cos(radians));
        }

        /// <summary>A deterministic, near-uniform spread of unit directions (Fibonacci sphere).</summary>
        private static Vec3d SpherePoint(int index)
        {
            double golden = Math.PI * (3.0 - Math.Sqrt(5.0));
            double y = 1.0 - 2.0 * (index + 0.5) / 512.0;
            double radius = Math.Sqrt(Math.Max(0.0, 1.0 - y * y));
            double theta = golden * index;
            return new Vec3d(Math.Cos(theta) * radius, y, Math.Sin(theta) * radius).Normalized;
        }
    }
}
