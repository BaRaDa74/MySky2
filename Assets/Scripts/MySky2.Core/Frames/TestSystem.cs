using System;
using System.Collections.Generic;
using MySky2.Core.Coordinates;
using MySky2.Core.Galaxy;

namespace MySky2.Core.Frames
{
    /// <summary>
    /// The prototype's one star system (§10.1): a deterministic handful of planets derived from the
    /// galaxy seed, wrapped in a registered <see cref="FrameGraph"/>. Nothing here is astronomical — it
    /// exists so the planet frame has a real parent chain to convert through.
    ///
    /// <para>
    /// Every value is a pure function of <c>(seed, channel, index)</c>, so two systems created with the
    /// same seed are bit-identical and no RNG state exists anywhere.
    /// </para>
    /// </summary>
    public sealed class TestSystem
    {
        public const int MinPlanets = 3;
        public const int MaxPlanets = 6;

        /// <summary>One star-system unit is this many planet units: the finer planet resolution.</summary>
        public const double SystemUnitsPerPlanetUnit = 1000.0;

        private const ulong PlanetCountChannel = 0x11;
        private const ulong OrbitChannel = 0x12;
        private const ulong PhaseChannel = 0x13;
        private const ulong HeightChannel = 0x14;
        private const ulong RadiusChannel = 0x15;
        private const ulong YawChannel = 0x16;
        private const ulong TiltAxisChannel = 0x17;
        private const ulong TiltAngleChannel = 0x18;

        private readonly TestPlanet[] planets;

        private TestSystem(in Vec3d starPositionInGalaxy, TestPlanet[] planets, FrameGraph frames)
        {
            StarPositionInGalaxy = starPositionInGalaxy;
            this.planets = planets;
            Frames = frames;
        }

        public Vec3d StarPositionInGalaxy { get; }

        public IReadOnlyList<TestPlanet> Planets { get { return planets; } }

        /// <summary>Galaxy, StarSystem and Planet, with the Planet frame anchored on the first planet.</summary>
        public FrameGraph Frames { get; }

        public static TestSystem Create(ulong seed, in Vec3d starPositionInGalaxy)
        {
            int count = MinPlanets + (int)(Unit(seed, PlanetCountChannel, 0) * (MaxPlanets - MinPlanets + 1));
            count = Math.Min(count, MaxPlanets);

            var planets = new TestPlanet[count];
            for (int i = 0; i < count; i++)
            {
                double orbit = 1200.0 + i * 1400.0 + Unit(seed, OrbitChannel, i) * 400.0;
                double phase = Unit(seed, PhaseChannel, i) * 2.0 * Math.PI;
                double height = (Unit(seed, HeightChannel, i) - 0.5) * 300.0;
                double radius = 400.0 + Unit(seed, RadiusChannel, i) * 900.0;

                planets[i] = new TestPlanet(
                    i,
                    orbit,
                    new Vec3d(orbit * Math.Cos(phase), height, orbit * Math.Sin(phase)),
                    radius);
            }

            var frames = new FrameGraph();
            frames.Register(CoordinateFrame.Galaxy);
            frames.Register(new CoordinateFrame(
                FrameKind.StarSystem,
                FrameKind.Galaxy,
                starPositionInGalaxy,
                Quatd.FromYaw(Unit(seed, YawChannel, 0) * 2.0 * Math.PI),
                1.0));

            var axis = new Vec3d(
                Unit(seed, TiltAxisChannel, 0) * 2.0 - 1.0,
                Unit(seed, TiltAxisChannel, 1) * 2.0 - 1.0,
                Unit(seed, TiltAxisChannel, 2) * 2.0 - 1.0);
            if (axis.SqrLength == 0.0)
            {
                axis = new Vec3d(0.0, 1.0, 0.0);
            }

            frames.Register(new CoordinateFrame(
                FrameKind.Planet,
                FrameKind.StarSystem,
                planets[0].PositionInSystem,
                Quatd.FromAxisAngle(axis.Normalized, 0.2 + Unit(seed, TiltAngleChannel, 0) * 0.8),
                SystemUnitsPerPlanetUnit));

            return new TestSystem(starPositionInGalaxy, planets, frames);
        }

        /// <summary>One hash channel to [0, 1); no state, no ambience, stable for a fixed seed.</summary>
        private static double Unit(ulong seed, ulong channel, int index)
        {
            unchecked
            {
                ulong h = HashMix.Mix64(
                    seed + channel * 0x9E3779B97F4A7C15UL + (ulong)index * 0xD6E8FEB86659FD93UL);
                return HashToUnit.FromHash(h);
            }
        }
    }
}
