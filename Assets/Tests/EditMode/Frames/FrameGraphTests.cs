using System;
using MySky2.Core.Coordinates;
using MySky2.Core.Frames;
using NUnit.Framework;

namespace MySky2.Core.Tests.Frames
{
    /// <summary>Spec §10 Stage 5 tests 1-10: frame conversions, orientation and reversibility.</summary>
    public sealed class FrameGraphTests
    {
        private const double RelTolerance = 1e-9;

        private static FrameGraph NewGraph(out Vec3d starPosition, out Vec3d planetOrigin)
        {
            starPosition = new Vec3d(-12345.5, 6789.25, 1000.0);
            planetOrigin = new Vec3d(850.0, -120.0, 640.0);

            var graph = new FrameGraph();
            graph.Register(CoordinateFrame.Galaxy);
            graph.Register(new CoordinateFrame(
                FrameKind.StarSystem,
                FrameKind.Galaxy,
                starPosition,
                Quatd.FromYaw(0.37),
                1.0));
            graph.Register(new CoordinateFrame(
                FrameKind.Planet,
                FrameKind.StarSystem,
                planetOrigin,
                Quatd.FromAxisAngle(new Vec3d(0.2, 1.0, 0.3).Normalized, 0.41),
                TestSystem.SystemUnitsPerPlanetUnit));

            return graph;
        }

        private static void AssertClose(in Vec3d expected, in Vec3d actual, double scale, string message)
        {
            double tolerance = RelTolerance * Math.Max(1.0, scale);
            double distance = Vec3d.Distance(expected, actual);
            Assert.That(
                distance,
                Is.LessThanOrEqualTo(tolerance),
                message + ": expected " + expected + ", got " + actual + " (distance " + distance + ")");
        }

        private static double MaxAbs(in Vec3d v)
        {
            return Math.Max(Math.Abs(v.X), Math.Max(Math.Abs(v.Y), Math.Abs(v.Z)));
        }

        // #1
        [Test]
        public void GalaxyToStarSystem_PreservesPosition()
        {
            var graph = NewGraph(out Vec3d star, out _);
            var position = new Vec3d(star.X + 1234.5, star.Y - 678.25, star.Z + 42.0);

            Vec3d inSystem = graph.Convert(FrameKind.Galaxy, FrameKind.StarSystem, position);
            Vec3d back = graph.Convert(FrameKind.StarSystem, FrameKind.Galaxy, inSystem);

            AssertClose(position, back, MaxAbs(position), "galaxy -> system -> galaxy");

            // The system origin is the star, so the offset length must survive the 1:1 frame unchanged.
            Assert.That(
                Vec3d.Distance(inSystem, Vec3d.Zero),
                Is.EqualTo(Vec3d.Distance(position, star)).Within(1e-9),
                "the 1:1 system frame must not rescale the offset");
        }

        // #2
        [Test]
        public void GalaxyToStarSystemToGalaxy_RoundTrip()
        {
            var graph = NewGraph(out _, out _);
            var random = new Random(20261129);

            for (int i = 0; i < 1000; i++)
            {
                var position = new Vec3d(
                    (random.NextDouble() * 2.0 - 1.0) * 1e7,
                    (random.NextDouble() * 2.0 - 1.0) * 1e7,
                    (random.NextDouble() * 2.0 - 1.0) * 1e7);

                Vec3d inSystem = graph.Convert(FrameKind.Galaxy, FrameKind.StarSystem, position);
                Vec3d back = graph.Convert(FrameKind.StarSystem, FrameKind.Galaxy, inSystem);

                AssertClose(position, back, MaxAbs(position), "round trip " + i);
            }
        }

        // #3 — the player's physical facing must survive the transition.
        [Test]
        public void Orientation_PreservedAcrossTransition()
        {
            var graph = NewGraph(out _, out _);
            var service = new FrameTransitionService(graph);
            var orientation = Quatd.FromYaw(0.9) * Quatd.FromAxisAngle(new Vec3d(1.0, 0.0, 0.0), 0.3);

            var galaxy = new PlayerState(FrameKind.Galaxy, Vec3d.Zero, orientation);
            Assert.That(service.TryTransition(galaxy, FrameKind.StarSystem, out PlayerState system), Is.True);

            Vec3d expected = orientation.Rotate(new Vec3d(0.0, 0.0, 1.0));
            Vec3d actual = graph.RotationToGalaxy(FrameKind.StarSystem)
                .Rotate(system.Orientation.Rotate(new Vec3d(0.0, 0.0, 1.0)));

            AssertClose(expected, actual, 1.0, "the forward vector changed across the transition");
        }

        // #4
        [Test]
        public void NestedRoundTrip_GalaxySystemPlanet()
        {
            var graph = NewGraph(out _, out _);
            var random = new Random(5150);

            for (int i = 0; i < 200; i++)
            {
                var position = new Vec3d(
                    (random.NextDouble() * 2.0 - 1.0) * 1e6,
                    (random.NextDouble() * 2.0 - 1.0) * 1e6,
                    (random.NextDouble() * 2.0 - 1.0) * 1e6);

                Vec3d inGalaxy = graph.Convert(FrameKind.Planet, FrameKind.Galaxy, position);
                Vec3d back = graph.Convert(FrameKind.Galaxy, FrameKind.Planet, inGalaxy);

                AssertClose(position, back, MaxAbs(position), "planet -> galaxy -> planet " + i);
            }
        }

        // #5
        [Test]
        public void ScaleAppliedCorrectly()
        {
            var graph = NewGraph(out _, out Vec3d planetOrigin);
            CoordinateFrame planet = graph.Get(FrameKind.Planet);

            Vec3d inSystem = graph.Convert(
                FrameKind.Planet,
                FrameKind.StarSystem,
                new Vec3d(TestSystem.SystemUnitsPerPlanetUnit, 0.0, 0.0));

            Vec3d offset = inSystem - planetOrigin;
            Assert.That(offset.Length, Is.EqualTo(1.0).Within(1e-12), "1000 planet units must be 1 system unit");
            AssertClose(
                planet.RotationInParent.Rotate(new Vec3d(1.0, 0.0, 0.0)),
                offset,
                1.0,
                "the scaled direction must carry the frame rotation");

            Vec3d systemPoint = planetOrigin + planet.RotationInParent.Rotate(new Vec3d(1.0, 0.0, 0.0));
            Vec3d backInPlanet = graph.Convert(FrameKind.StarSystem, FrameKind.Planet, systemPoint);

            AssertClose(
                new Vec3d(TestSystem.SystemUnitsPerPlanetUnit, 0.0, 0.0),
                backInPlanet,
                TestSystem.SystemUnitsPerPlanetUnit,
                "1 system unit must be 1000 planet units");
        }

        // #6 — §10.1: a 90° yaw maps +X onto +Z.
        [Test]
        public void RotationAppliedCorrectly()
        {
            Quatd yaw = Quatd.FromYaw(Math.PI * 0.5);
            AssertClose(new Vec3d(0.0, 0.0, 1.0), yaw.Rotate(new Vec3d(1.0, 0.0, 0.0)), 1.0, "yaw 90°");

            var graph = new FrameGraph();
            graph.Register(CoordinateFrame.Galaxy);
            graph.Register(new CoordinateFrame(
                FrameKind.StarSystem,
                FrameKind.Galaxy,
                Vec3d.Zero,
                yaw,
                1.0));

            Vec3d inGalaxy = graph.Convert(
                FrameKind.StarSystem,
                FrameKind.Galaxy,
                new Vec3d(1000.0, 0.0, 0.0));

            AssertClose(new Vec3d(0.0, 0.0, 1000.0), inGalaxy, 1000.0, "frame rotation");
        }

        // #7
        [Test]
        public void InverseFrame_UsesInverseRotation()
        {
            var graph = NewGraph(out _, out Vec3d planetOrigin);
            var random = new Random(777);

            for (int i = 0; i < 100; i++)
            {
                var position = new Vec3d(
                    (random.NextDouble() * 2.0 - 1.0) * 5000.0,
                    (random.NextDouble() * 2.0 - 1.0) * 5000.0,
                    (random.NextDouble() * 2.0 - 1.0) * 5000.0);

                Vec3d parent = graph.ConvertToParent(FrameKind.Planet, position);
                Vec3d back = graph.ConvertFromParent(FrameKind.Planet, parent);

                AssertClose(position, back, MaxAbs(position), "from parent -> to parent " + i);
            }

            CoordinateFrame planet = graph.Get(FrameKind.Planet);
            Vec3d scaled = graph.ConvertToParent(FrameKind.Planet, new Vec3d(1000.0, 0.0, 0.0)) - planetOrigin;
            Vec3d rotatedAxis = planet.RotationInParent.Rotate(new Vec3d(1.0, 0.0, 0.0));

            AssertClose(rotatedAxis, scaled, 1.0, "the frame's rotation was not applied");
            Assert.That(rotatedAxis.X, Is.LessThan(0.999), "the test frame's rotation must not be trivial");
        }

        // #8
        [Test]
        public void Transition_DoesNotDependOnHistory()
        {
            var graph = NewGraph(out Vec3d star, out _);
            var service = new FrameTransitionService(graph);
            var start = new PlayerState(
                FrameKind.Galaxy,
                new Vec3d(star.X + 100.0, star.Y + 200.0, star.Z - 300.0),
                Quatd.FromYaw(0.4));

            Assert.That(service.TryTransition(start, FrameKind.Planet, out PlayerState direct), Is.True);
            Assert.That(service.TryTransition(start, FrameKind.StarSystem, out PlayerState system), Is.True);
            Assert.That(service.TryTransition(system, FrameKind.Planet, out PlayerState via), Is.True);

            Assert.That(direct.Frame, Is.EqualTo(FrameKind.Planet));
            AssertClose(
                direct.LocalPosition,
                via.LocalPosition,
                MaxAbs(direct.LocalPosition),
                "the planet position depends on the path taken");

            AssertClose(
                direct.Orientation.Rotate(new Vec3d(0.0, 0.0, 1.0)),
                via.Orientation.Rotate(new Vec3d(0.0, 0.0, 1.0)),
                1.0,
                "the planet orientation depends on the path taken");
        }

        // #9
        [Test]
        public void Quatd_Normalization()
        {
            Quatd step = Quatd.FromYaw(0.3);
            Quatd accumulated = Quatd.Identity;

            for (int i = 0; i < 1000; i++)
            {
                accumulated = step * accumulated;
            }

            Assert.That(accumulated.Length, Is.EqualTo(1.0).Within(1e-12), "1000 multiplies drifted off the unit sphere");
            Assert.That(accumulated.Normalized.Length, Is.EqualTo(1.0).Within(1e-15));
        }

        // #10
        [Test]
        public void UnknownFrame_IsRejected()
        {
            var graph = NewGraph(out Vec3d star, out _);
            var service = new FrameTransitionService(graph);
            var state = new PlayerState(
                FrameKind.Galaxy,
                new Vec3d(star.X + 5.0, star.Y, star.Z),
                Quatd.FromYaw(0.25));

            Assert.That(service.TryTransition(state, (FrameKind)99, out PlayerState result), Is.False);
            Assert.That(result.Frame, Is.EqualTo(state.Frame));
            Assert.That(result.LocalPosition, Is.EqualTo(state.LocalPosition));
            Assert.That(result.Orientation, Is.EqualTo(state.Orientation));
        }
    }
}
