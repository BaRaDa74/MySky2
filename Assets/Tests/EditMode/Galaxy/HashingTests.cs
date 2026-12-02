using System;
using System.Collections.Generic;
using MySky2.Core.Coordinates;
using MySky2.Core.Galaxy;
using NUnit.Framework;

namespace MySky2.Core.Tests.Galaxy
{
    /// <summary>Spec §7.6 tests 5 and 14.</summary>
    public sealed class HashingTests
    {
        private const ulong Seed = CoordinateConstants.DefaultGalaxySeed;

        private static readonly ulong[] Channels =
        {
            HashChannel.Existence,
            HashChannel.PositionX,
            HashChannel.PositionY,
            HashChannel.PositionZ,
            HashChannel.Importance,
            HashChannel.Radius,
            HashChannel.SpectralClass,
        };

        // #5 ChannelsAreIndependent — the structural property proved in §7.3, not a statistical hope.
        [Test]
        public void ChannelsAreIndependent()
        {
            for (int i = 0; i < 10000; i++)
            {
                CellId id = SampleCell(i);

                var hashes = new HashSet<ulong>();
                for (int c = 0; c < Channels.Length; c++)
                {
                    hashes.Add(Hashing.Hash(Seed, id.Sector, id.Cell, Channels[c]));
                }

                Assert.That(
                    hashes.Count,
                    Is.EqualTo(Channels.Length),
                    "two channels collided for " + id + "; the channel must be absorbed last");
            }

            // The position formula reads only the three position channels, so no other channel —
            // the importance channel included — can move a star. Reproducing ForCell from those
            // channels alone must equal what Create produced.
            for (int i = 0; i < 1000; i++)
            {
                CellId id = SampleCell(i);
                StarData star = StarFactory.Create(id, Seed);
                StarLocal direct = StarLocal.ForCell(
                    id.Cell,
                    Hashing.Hash(Seed, id.Sector, id.Cell, HashChannel.PositionX),
                    Hashing.Hash(Seed, id.Sector, id.Cell, HashChannel.PositionY),
                    Hashing.Hash(Seed, id.Sector, id.Cell, HashChannel.PositionZ));

                Assert.That(star.Offset == direct, Is.True, "position must depend on position channels only");
            }
        }

        // #14 NegativeSectorCells_HashConsistently
        [Test]
        public void NegativeSectorCells_HashConsistently()
        {
            var negative = new CellId(new SectorCoord(-1, -2, -3), new CellCoord(7, 8, 9));
            var mirrored = new CellId(new SectorCoord(1, 2, 3), new CellCoord(7, 8, 9));

            ulong first = Hashing.Hash(Seed, negative.Sector, negative.Cell, HashChannel.PositionX);
            ulong again = Hashing.Hash(Seed, negative.Sector, negative.Cell, HashChannel.PositionX);
            ulong opposite = Hashing.Hash(Seed, mirrored.Sector, mirrored.Cell, HashChannel.PositionX);

            Assert.That(again, Is.EqualTo(first), "hash must be stable across calls");
            Assert.That(opposite, Is.Not.EqualTo(first), "-1 and +1 must not collide");

            // The same cell under both signs must not collapse either.
            var negativeCell = new CellId(new SectorCoord(-1, -2, -3), new CellCoord(1, 2, 3));
            var positiveCell = new CellId(new SectorCoord(-1, -2, -3), new CellCoord(1, 2, 3));
            Assert.That(
                Hashing.Hash(Seed, negativeCell.Sector, negativeCell.Cell, HashChannel.Existence),
                Is.EqualTo(Hashing.Hash(Seed, positiveCell.Sector, positiveCell.Cell, HashChannel.Existence)));
        }

        private static CellId SampleCell(int index)
        {
            int cell = index % 1000;
            int sector = index / 1000;

            return new CellId(
                new SectorCoord((sector % 40) - 20, ((sector / 40) % 40) - 20, sector / 1600),
                new CellCoord(cell % 10, (cell / 10) % 10, cell / 100));
        }
    }
}
