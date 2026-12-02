using System;
using System.Collections.Generic;
using MySky2.Core.Approach;
using MySky2.Core.Coordinates;
using MySky2.Core.Galaxy;
using NUnit.Framework;

namespace MySky2.Core.Tests.Approach
{
    /// <summary>
    /// Stage 6 tests: the well's radii, the speed cap derived from them, and the nearest-star search
    /// that feeds both. Every value is a pure function of the distance, so nothing needs a scene.
    /// </summary>
    public sealed class StarApproachTests
    {
        // Brake over 2,500 units, hold at 2% inside 400, arm entry inside 150. The numbers are written
        // out rather than read from ApproachTuning.Default: changing the default must not quietly
        // change what these tests assert.
        private static readonly ApproachTuning Tuning = new ApproachTuning(2500.0, 400.0, 150.0, 0.02f);

        private static readonly Vec3d Player = new Vec3d(500.0, 500.0, 500.0);

        // §6.1 - the well has no effect until the craft is inside it, and none at the boundary.
        [Test]
        public void OutsideSlowdown_SpeedIsFull()
        {
            Assert.That(Tuning.SpeedFractionAt(5000.0), Is.EqualTo(1f));
            Assert.That(Tuning.SpeedFractionAt(2500.0), Is.EqualTo(1f));
            Assert.That(Tuning.StageAt(5000.0), Is.EqualTo(ApproachStage.Cruise));
            Assert.That(Tuning.StageAt(2500.0), Is.EqualTo(ApproachStage.Cruise));
        }

        // §6.2 - inside the capture radius the craft is held, not stopped.
        [Test]
        public void AtAndInsideCapture_SpeedIsTheFloor()
        {
            Assert.That(Tuning.SpeedFractionAt(400.0), Is.EqualTo(Tuning.MinimumSpeedFraction));
            Assert.That(Tuning.SpeedFractionAt(151.0), Is.EqualTo(Tuning.MinimumSpeedFraction));
            Assert.That(Tuning.SpeedFractionAt(0.0), Is.EqualTo(Tuning.MinimumSpeedFraction));
        }

        // §6.3 - the brake is monotonic and always inside its bounds: a closer star is never faster,
        // and no distance can produce a fraction that would reverse the craft or speed it up.
        [Test]
        public void SpeedFallsMonotonicallyAndStaysInBounds()
        {
            float previous = Tuning.SpeedFractionAt(0.0);
            Assert.That(previous, Is.EqualTo(Tuning.MinimumSpeedFraction));

            for (int i = 1; i <= 3000; i += 1)
            {
                float fraction = Tuning.SpeedFractionAt(i);

                Assert.That(fraction, Is.GreaterThanOrEqualTo(previous), "speed must not rise while closing");
                Assert.That(fraction, Is.InRange(Tuning.MinimumSpeedFraction, 1f));
                Assert.That(float.IsNaN(fraction), Is.False);

                previous = fraction;
            }

            Assert.That(previous, Is.EqualTo(1f));
        }

        // §6.4 - stage boundaries. Each outer stage owns its inner boundary, so the sequence on the way
        // in is Cruise -> Approaching -> Capture -> Entry with no gaps and no double counting.
        [Test]
        public void StagesFollowTheRadii()
        {
            Assert.That(Tuning.StageAt(2499.0), Is.EqualTo(ApproachStage.Approaching));
            Assert.That(Tuning.StageAt(401.0), Is.EqualTo(ApproachStage.Approaching));
            Assert.That(Tuning.StageAt(400.0), Is.EqualTo(ApproachStage.Capture));
            Assert.That(Tuning.StageAt(151.0), Is.EqualTo(ApproachStage.Capture));
            Assert.That(Tuning.StageAt(150.0), Is.EqualTo(ApproachStage.Entry));
            Assert.That(Tuning.StageAt(0.0), Is.EqualTo(ApproachStage.Entry));
        }

        // §6.5 - a non-finite distance must not poison the speed: it reads as free flight.
        [Test]
        public void NonFiniteDistance_IsCruiseAtFullSpeed()
        {
            Assert.That(Tuning.SpeedFractionAt(double.NaN), Is.EqualTo(1f));
            Assert.That(Tuning.SpeedFractionAt(double.PositiveInfinity), Is.EqualTo(1f));
            Assert.That(Tuning.StageAt(double.NaN), Is.EqualTo(ApproachStage.Cruise));
        }

        // §6.6 - a mis-ordered tuning is rejected at construction rather than silently closing the
        // entry stage or producing a brake that never engages.
        [Test]
        public void TuningRejectsMisOrderedRadii()
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new ApproachTuning(2500.0, 400.0, 500.0, 0.02f));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new ApproachTuning(400.0, 2500.0, 150.0, 0.02f));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new ApproachTuning(2500.0, 400.0, 0.0, 0.02f));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new ApproachTuning(2500.0, 400.0, 150.0, 0f));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new ApproachTuning(2500.0, 400.0, 150.0, 1.5f));
        }

        // §6.7 - nothing in range is free flight, and it is explicitly not default(StarApproach).
        [Test]
        public void NoStars_IsFreeFlight()
        {
            StarApproach empty = StarApproachEvaluator.Evaluate(Player, new List<StarData>(), Tuning);
            Assert.That(empty.HasStar, Is.False);
            Assert.That(empty.SpeedFraction, Is.EqualTo(1f));
            Assert.That(empty.EntryReady, Is.False);

            StarApproach missing = StarApproachEvaluator.Evaluate(Player, null, Tuning);
            Assert.That(missing.HasStar, Is.False);
            Assert.That(missing.SpeedFraction, Is.EqualTo(1f));
        }

        // §6.8 - the nearest star wins even when it is not the first one examined, and the result
        // carries its identity: that id is what a generator would build.
        [Test]
        public void NearestStarIsChosenAndIdentified()
        {
            StarData far = Star(0, 500.0, 500.0, 3000.0);   // 2,500 away: cruise
            StarData middle = Star(1, 500.0, 500.0, 1000.0); // 500 away: approaching
            StarData near = Star(2, 500.0, 500.0, 900.0);    // 400 away: capture

            var stars = new List<StarData> { far, middle, near };
            StarApproach approach = StarApproachEvaluator.Evaluate(Player, stars, Tuning);

            Assert.That(approach.HasStar, Is.True);
            Assert.That(approach.Star, Is.EqualTo(near.Id));
            Assert.That(approach.Distance, Is.EqualTo(400.0).Within(1e-9));
            Assert.That(approach.Stage, Is.EqualTo(ApproachStage.Capture));
            Assert.That(approach.SpeedFraction, Is.EqualTo(Tuning.MinimumSpeedFraction));
        }

        // §6.9 - the early exit inside the entry radius must not hide a star that is already there.
        [Test]
        public void InsideEntryRadius_EntryIsReady()
        {
            var stars = new List<StarData>
            {
                Star(0, 500.0, 500.0, 560.0),   // 60 away: entry
                Star(1, 500.0, 500.0, 800.0),   // 300 away: capture, farther
            };

            StarApproach approach = StarApproachEvaluator.Evaluate(Player, stars, Tuning);

            Assert.That(approach.Stage, Is.EqualTo(ApproachStage.Entry));
            Assert.That(approach.EntryReady, Is.True);
            Assert.That(approach.Distance, Is.EqualTo(60.0).Within(1e-9));
        }

        /// <summary>
        /// One star on the 1/16-unit lattice at an absolute point, which may be sectors away from the
        /// origin. <paramref name="cell"/> keeps the identity distinct. Every test point is a multiple
        /// of 0.0625 units, so the position survives the lattice exactly and the expected distances
        /// can be compared to the last bit.
        /// </summary>
        private static StarData Star(int cell, double x, double y, double z)
        {
            GalaxyPosition position = GalaxyPosition.FromAbsolute(x, y, z);
            var id = new StarId(new CellId(position.Sector, new CellCoord(cell, 0, 0)));
            var offset = new StarLocal(
                Axis(position.Local.X),
                Axis(position.Local.Y),
                Axis(position.Local.Z));
            return new StarData(id, offset, 0.5, 1.0, SpectralClass.G);
        }

        private static ushort Axis(double localUnits)
        {
            return (ushort)Math.Round(localUnits * StarLocal.UnitsPerUnit);
        }
    }
}
