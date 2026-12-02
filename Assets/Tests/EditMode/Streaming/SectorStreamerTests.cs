using System;
using System.Collections.Generic;
using MySky2.Core.Coordinates;
using MySky2.Core.Galaxy;
using MySky2.Core.Streaming;
using NUnit.Framework;

namespace MySky2.Core.Tests.Streaming
{
    /// <summary>Spec §9 Stage 4 tests 1-12: the sector set and its enter/leave diff.</summary>
    public sealed class SectorStreamerTests
    {
        private static SectorStreamer NewStreamer()
        {
            return new SectorStreamer(
                CoordinateConstants.DefaultGalaxySeed,
                new ConstantStarDensity(0.02));
        }

        private static GalaxyPosition At(int x, int y, int z)
        {
            return new GalaxyPosition(new SectorCoord(x, y, z), new Vec3d(500.0, 500.0, 500.0));
        }

        private static HashSet<SectorCoord> ToSet(IReadOnlyList<SectorCoord> sectors)
        {
            var set = new HashSet<SectorCoord>();
            for (int i = 0; i < sectors.Count; i++)
            {
                set.Add(sectors[i]);
            }

            return set;
        }

        // #1
        [Test]
        public void InitialUpdate_Populates1331Sectors()
        {
            var streamer = NewStreamer();
            StreamDiff diff = streamer.Update(At(0, 0, 0));

            Assert.That(streamer.ActiveCount, Is.EqualTo(1331));
            Assert.That(streamer.ActiveSectors.Count, Is.EqualTo(1331));
            Assert.That(streamer.Center, Is.EqualTo(new SectorCoord(0, 0, 0)));
            Assert.That(diff.Changed, Is.True);
            Assert.That(diff.Entered.Count, Is.EqualTo(1331));
            Assert.That(diff.Left.Count, Is.Zero);
        }

        // #2 — the empty diff must be the cached value, not a fresh struct with fresh arrays.
        [Test]
        public void StationaryUpdate_ReturnsEmpty()
        {
            var streamer = NewStreamer();
            streamer.Update(At(0, 0, 0));

            StreamDiff again = streamer.Update(At(0, 0, 0));

            Assert.That(again.Changed, Is.False);
            Assert.That(ReferenceEquals(again.Entered, StreamDiff.Empty.Entered), Is.True);
            Assert.That(ReferenceEquals(again.Left, StreamDiff.Empty.Left), Is.True);

            // Moving inside the sector without crossing a boundary is the same fast path.
            StreamDiff shifted = streamer.Update(
                new GalaxyPosition(new SectorCoord(0, 0, 0), new Vec3d(999.0, 1.0, 1.0)));
            Assert.That(shifted.Changed, Is.False);
        }

        // #3 — the budget is irrelevant to the sector set, so 0 keeps these tests off the star cache.
        [Test]
        public void StepOneSector_EnteringIsFaceSlice()
        {
            var streamer = NewStreamer();
            streamer.Update(At(0, 0, 0), 0);

            StreamDiff diff = streamer.Update(At(1, 0, 0), 0);

            Assert.That(diff.Entered.Count, Is.EqualTo(121));
            Assert.That(diff.Left.Count, Is.EqualTo(121));

            for (int i = 0; i < diff.Entered.Count; i++)
            {
                SectorCoord sector = diff.Entered[i];
                Assert.That(sector.X - streamer.Center.X, Is.EqualTo(5));
            }

            for (int i = 0; i < diff.Left.Count; i++)
            {
                SectorCoord sector = diff.Left[i];
                Assert.That(sector.X - streamer.Center.X, Is.EqualTo(-6));
            }

            Assert.That(streamer.ActiveCount, Is.EqualTo(1331));
        }

        // #4 — the diff is the true set difference, Entered = target - current, so a diagonal step
        // enters both new faces: 11x11 (x face) + 10x11 (y face, minus the corner it shares with the
        // first) = 231. The spec's table says 11, which counts only the new far *edge*; that number
        // would let a caller miss 220 genuinely new sectors, so the edge is asserted as a subset here.
        [Test]
        public void DiagonalStep_EnteringIsEdgeSlice()
        {
            var streamer = NewStreamer();
            streamer.Update(At(0, 0, 0), 0);

            StreamDiff diff = streamer.Update(At(1, 1, 0), 0);

            Assert.That(diff.Entered.Count, Is.EqualTo(231));
            Assert.That(diff.Left.Count, Is.EqualTo(231));

            int onFarEdge = 0;
            for (int i = 0; i < diff.Entered.Count; i++)
            {
                SectorCoord sector = diff.Entered[i];
                int dx = sector.X - streamer.Center.X;
                int dy = sector.Y - streamer.Center.Y;
                Assert.That(dx == 5 || dy == 5, Is.True, sector + " is not on a new face");
                if (dx == 5 && dy == 5)
                {
                    onFarEdge++;
                }
            }

            Assert.That(onFarEdge, Is.EqualTo(11), "the new far edge is 11 sectors long");

            for (int i = 0; i < diff.Left.Count; i++)
            {
                SectorCoord sector = diff.Left[i];
                int dx = sector.X - streamer.Center.X;
                int dy = sector.Y - streamer.Center.Y;
                Assert.That(dx == -6 || dy == -6, Is.True, sector + " is not on an old face");
            }
        }

        // #5 — same correction as #4: 121 + 110 + 100 = 331 sectors enter, and the far corner is one
        // of them. The spec's table says 1, which is only that corner.
        [Test]
        public void CornerStep_EnteringIsSingle()
        {
            var streamer = NewStreamer();
            streamer.Update(At(0, 0, 0), 0);

            StreamDiff diff = streamer.Update(At(1, 1, 1), 0);

            Assert.That(diff.Entered.Count, Is.EqualTo(331));
            Assert.That(diff.Left.Count, Is.EqualTo(331));

            var entered = ToSet(diff.Entered);
            var left = ToSet(diff.Left);

            Assert.That(entered.Contains(new SectorCoord(6, 6, 6)), Is.True, "the new corner must enter");
            Assert.That(left.Contains(new SectorCoord(-5, -5, -5)), Is.True, "the old corner must leave");

            foreach (SectorCoord sector in entered)
            {
                Assert.That(sector.ChebyshevDistanceTo(streamer.Center), Is.EqualTo(5));
            }
        }

        // #6
        [Test]
        public void TeleportFar_ProcessesOneDiffOnly()
        {
            var streamer = NewStreamer();
            streamer.Update(At(0, 0, 0), 0);

            StreamDiff diff = streamer.Update(At(1000, 0, 0), 0);

            Assert.That(streamer.ActiveCount, Is.EqualTo(1331));
            Assert.That(streamer.Center, Is.EqualTo(new SectorCoord(1000, 0, 0)));
            Assert.That(diff.Entered.Count, Is.EqualTo(1331));
            Assert.That(diff.Left.Count, Is.EqualTo(1331));

            HashSet<SectorCoord> entered = ToSet(diff.Entered);
            HashSet<SectorCoord> left = ToSet(diff.Left);
            Assert.That(entered.Overlaps(left), Is.False);
        }

        // #7 — a jump that clears the cube costs the same as one that clears ten cubes.
        [Test]
        public void Teleport_DoesNotEnumerateIntermediates()
        {
            var near = NewStreamer();
            near.Update(At(0, 0, 0), 0);
            StreamDiff nearDiff = near.Update(At(20, 0, 0), 0);

            var far = NewStreamer();
            far.Update(At(0, 0, 0), 0);
            StreamDiff farDiff = far.Update(At(1000, 0, 0), 0);

            Assert.That(nearDiff.Entered.Count, Is.EqualTo(farDiff.Entered.Count));
            Assert.That(nearDiff.Left.Count, Is.EqualTo(farDiff.Left.Count));
            Assert.That(near.ActiveCount, Is.EqualTo(far.ActiveCount));
            Assert.That(nearDiff.Entered.Count, Is.EqualTo(1331));
        }

        // #8
        [Test]
        public void EnteredAndLeft_AreDisjoint()
        {
            var random = new Random(424242);
            var streamer = NewStreamer();
            GalaxyPosition player = At(0, 0, 0);
            streamer.Update(player, 0);

            for (int move = 0; move < 100; move++)
            {
                int x = player.Sector.X + random.Next(-1, 2);
                int y = player.Sector.Y + random.Next(-1, 2);
                int z = player.Sector.Z + random.Next(-1, 2);
                if (x == player.Sector.X && y == player.Sector.Y && z == player.Sector.Z)
                {
                    continue;
                }

                player = At(x, y, z);
                StreamDiff diff = streamer.Update(player, 0);

                HashSet<SectorCoord> entered = ToSet(diff.Entered);
                HashSet<SectorCoord> left = ToSet(diff.Left);
                HashSet<SectorCoord> active = new HashSet<SectorCoord>(streamer.ActiveSectors);

                Assert.That(entered.Overlaps(left), Is.False, "entered and left overlap");
                Assert.That(active.Overlaps(left), Is.False, "a sector that left is still active");
                Assert.That(entered.IsSubsetOf(active), Is.True, "an entered sector is not active");
                Assert.That(diff.Changed, Is.EqualTo(entered.Count > 0 || left.Count > 0));
            }
        }

        // #9
        [Test]
        public void Neighbourhood_MatchesFormula()
        {
            var streamer = NewStreamer();
            streamer.Update(At(3, -2, 7), 0);

            var counts = new int[streamer.Radius + 1];
            foreach (SectorCoord sector in streamer.ActiveSectors)
            {
                int ring = sector.ChebyshevDistanceTo(streamer.Center);
                Assert.That(
                    ring,
                    Is.LessThanOrEqualTo(streamer.Radius),
                    sector + " is outside the cube");
                counts[ring]++;
            }

            int total = 0;
            for (int ring = 0; ring <= streamer.Radius; ring++)
            {
                int inner = 2 * ring - 1;
                int expected = (2 * ring + 1) * (2 * ring + 1) * (2 * ring + 1)
                    - (inner > 0 ? inner * inner * inner : 0);
                Assert.That(counts[ring], Is.EqualTo(expected), "ring " + ring);
                total += counts[ring];
            }

            Assert.That(total, Is.EqualTo(1331));
        }

        // #10
        [Test]
        public void NegativeSectors_StreamCorrectly()
        {
            var streamer = NewStreamer();
            streamer.Update(At(2, 0, 0), 0);

            var path = new[]
            {
                new SectorCoord(1, 0, 0),
                new SectorCoord(0, 0, 0),
                new SectorCoord(-1, 0, 0),
                new SectorCoord(-2, 0, 0),
                new SectorCoord(-2, -1, -1),
            };

            for (int i = 0; i < path.Length; i++)
            {
                StreamDiff diff = streamer.Update(At(path[i].X, path[i].Y, path[i].Z), 0);

                Assert.That(streamer.Center, Is.EqualTo(path[i]));
                Assert.That(streamer.ActiveCount, Is.EqualTo(1331));
                Assert.That(ToSet(diff.Entered).Overlaps(ToSet(diff.Left)), Is.False);

                foreach (SectorCoord sector in streamer.ActiveSectors)
                {
                    Assert.That(sector.ChebyshevDistanceTo(path[i]), Is.LessThanOrEqualTo(5));
                }
            }
        }

        // #11
        [Test]
        public void Update_IsIdempotent()
        {
            var streamer = NewStreamer();
            GalaxyPosition player = At(-4, 9, 2);

            StreamDiff first = streamer.Update(player, 0);
            StreamDiff second = streamer.Update(player, 0);

            Assert.That(first.Changed, Is.True);
            Assert.That(second.Changed, Is.False);
            Assert.That(streamer.ActiveCount, Is.EqualTo(1331));
            Assert.That(streamer.Stars.LastAdded, Is.EqualTo(0));
        }

        // #12 — 10,000 crossings must never leak or duplicate a sector record. The population budget is
        // 0 because this test is about the cube, not about generating stars.
        [Test]
        public void LargePath_StaysWithinBounds()
        {
            var random = new Random(987654);
            var streamer = NewStreamer();
            var position = At(0, 0, 0);
            streamer.Update(position, 0);

            for (int step = 0; step < 10000; step++)
            {
                position = At(
                    position.Sector.X + random.Next(-1, 2),
                    position.Sector.Y + random.Next(-1, 2),
                    position.Sector.Z + random.Next(-1, 2));

                streamer.Update(position, 0);

                Assert.That(streamer.ActiveCount, Is.EqualTo(1331), "step " + step);
            }

            Assert.That(streamer.Center, Is.EqualTo(position.Sector));
        }
    }
}
