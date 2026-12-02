using System;
using System.Collections.Generic;
using MySky2.Core.Coordinates;
using MySky2.Core.Galaxy;
using NUnit.Framework;

namespace MySky2.Core.Tests.Galaxy
{
    /// <summary>Spec §7.6 test 12, including the CellId surface StarId compares.</summary>
    public sealed class StarIdTests
    {
        // #12 StarId_EqualityAndHashing
        [Test]
        public void StarId_EqualityAndHashing()
        {
            var sector = new SectorCoord(3, -4, 5);
            var cell = new CellCoord(6, 7, 8);

            var id = new StarId(new CellId(sector, cell));
            var same = new StarId(new CellId(new SectorCoord(3, -4, 5), new CellCoord(6, 7, 8)));
            var otherCell = new StarId(new CellId(sector, new CellCoord(6, 7, 9)));
            var otherSector = new StarId(new CellId(new SectorCoord(3, -4, 6), cell));

            Assert.That(id == same, Is.True);
            Assert.That(id != same, Is.False);
            Assert.That(id == otherCell, Is.False);
            Assert.That(id == otherSector, Is.False);

            Assert.That(id.Equals(same), Is.True);
            Assert.That(id.Equals((object)same), Is.True);
            Assert.That(id.Equals((object)otherCell), Is.False);
            Assert.That(id.Equals(null), Is.False);
            Assert.That(id.GetHashCode(), Is.EqualTo(same.GetHashCode()));
            Assert.That(id.GetHashCode(), Is.Not.EqualTo(otherCell.GetHashCode()));

            // No boxing on a Dictionary lookup: the type must implement IEquatable<StarId> itself.
            Assert.That(typeof(IEquatable<StarId>).IsAssignableFrom(typeof(StarId)), Is.True);
            Assert.That(typeof(IEquatable<CellId>).IsAssignableFrom(typeof(CellId)), Is.True);

            var map = new Dictionary<StarId, int>();
            map[id] = 42;
            for (int i = 0; i < 100; i++)
            {
                map[new StarId(new CellId(new SectorCoord(i, 0, 0), new CellCoord(i % 10, 0, 0)))] = i;
            }

            Assert.That(map.Count, Is.EqualTo(101), "value-equal ids must collapse to one key");
            Assert.That(map[same], Is.EqualTo(42), "an equal but distinct instance must find the entry");

            // CellId carries the same surface, and StarId compares exactly it.
            var cellId = new CellId(sector, cell);
            var sameCellId = new CellId(new SectorCoord(3, -4, 5), new CellCoord(6, 7, 8));
            var differentCellId = new CellId(new SectorCoord(3, -4, 5), new CellCoord(6, 7, 9));

            Assert.That(cellId == sameCellId, Is.True);
            Assert.That(cellId != differentCellId, Is.True);
            Assert.That(cellId.Equals((object)sameCellId), Is.True);
            Assert.That(cellId.Equals(null), Is.False);
            Assert.That(cellId.GetHashCode(), Is.EqualTo(sameCellId.GetHashCode()));
        }
    }
}
