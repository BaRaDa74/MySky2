using System;
using MySky2.Core.Coordinates;
using MySky2.Core.Geography;
using MySky2.Core.Systems;
using NUnit.Framework;

namespace MySky2.Core.Tests.Systems
{
    /// <summary>
    /// Where the surface features stand (spec: landing-spec.md §5): an absolute cell grid on the
    /// flat plane, land only, and the same shape for the same cell every time.
    /// </summary>
    public sealed class SurfaceFeatureGridTests
    {
        private const double BodyRadius = 3000.0;

        private static readonly PlanetGeographySettings Settings = PlanetGeographySettings.FromSeed(0x5EED5EED5EED5EEDUL);

        // #1 — the cell and patch indices floor toward negative infinity, so no cell is half-shared.
        [Test]
        public void CellAndPatchIndices_FloorTowardNegativeInfinity()
        {
            Assert.That(SurfaceFeatureGrid.CellIndexAt(0.0), Is.EqualTo(0L));
            Assert.That(SurfaceFeatureGrid.CellIndexAt(49.9), Is.EqualTo(0L));
            Assert.That(SurfaceFeatureGrid.CellIndexAt(50.0), Is.EqualTo(1L));
            Assert.That(SurfaceFeatureGrid.CellIndexAt(-0.1), Is.EqualTo(-1L));

            Assert.That(SurfaceFeatureGrid.PatchIndexAt(0.0), Is.EqualTo(0L));
            Assert.That(SurfaceFeatureGrid.PatchIndexAt(499.9), Is.EqualTo(0L));
            Assert.That(SurfaceFeatureGrid.PatchIndexAt(500.0), Is.EqualTo(1L));
            Assert.That(SurfaceFeatureGrid.PatchIndexAt(-1.0), Is.EqualTo(-1L));

            Assert.That(SurfaceFeatureGrid.CellsPerPatch, Is.EqualTo(10));
        }

        // #1b — centred patches put patch 0 on the landing point and wrap a tile into [-250, +250).
        [Test]
        public void CentredPatches_TileThePlaneAroundTile4()
        {
            Assert.That(SurfaceFeatureGrid.CentredPatchIndexAt(0.0), Is.EqualTo(0L));
            Assert.That(SurfaceFeatureGrid.CentredPatchIndexAt(249.9), Is.EqualTo(0L));
            Assert.That(SurfaceFeatureGrid.CentredPatchIndexAt(-250.0), Is.EqualTo(0L));
            Assert.That(SurfaceFeatureGrid.CentredPatchIndexAt(250.0), Is.EqualTo(1L));
            Assert.That(SurfaceFeatureGrid.CentredPatchIndexAt(-250.1), Is.EqualTo(-1L));

            Assert.That(SurfaceFeatureGrid.WrapToTile(0.0), Is.EqualTo(0.0).Within(1e-12));
            Assert.That(SurfaceFeatureGrid.WrapToTile(125.0), Is.EqualTo(125.0).Within(1e-12));
            Assert.That(SurfaceFeatureGrid.WrapToTile(-250.0), Is.EqualTo(-250.0).Within(1e-12));
            Assert.That(SurfaceFeatureGrid.WrapToTile(250.0), Is.EqualTo(-250.0).Within(1e-12));
            Assert.That(SurfaceFeatureGrid.WrapToTile(500.0), Is.EqualTo(0.0).Within(1e-12));
            Assert.That(SurfaceFeatureGrid.WrapToTile(-375.0), Is.EqualTo(125.0).Within(1e-12));

            Assert.That(SurfaceFeatureGrid.FirstCellOfCentredPatch(0), Is.EqualTo(-5L));
            Assert.That(SurfaceFeatureGrid.FirstCellOfCentredPatch(1), Is.EqualTo(5L));
            Assert.That(SurfaceFeatureGrid.FirstCellOfCentredPatch(-1), Is.EqualTo(-15L));

            // A centred patch holds 10 whole cells, on the same absolute cell grid.
            long first = SurfaceFeatureGrid.FirstCellOfCentredPatch(2);
            Assert.That(first, Is.EqualTo(15L));
            Assert.That(SurfaceFeatureGrid.CellIndexAt(2 * 500.0 - 250.0), Is.EqualTo(first));
            Assert.That(SurfaceFeatureGrid.CellIndexAt(2 * 500.0 + 250.0) - first,
                Is.EqualTo(SurfaceFeatureGrid.CellsPerPatch));
        }

        // #2 — the same cell is the same feature, and two cells are not the same feature.
        [Test]
        public void OneCell_GivesOneStableFeature()
        {
            PlanetGeography geography = PlanetGeography.Create(Settings);
            var local = new PlanetLocalSurface(geography, new Vec3d(0.0, 0.0, 1.0), 0.1);
            var grid = new SurfaceFeatureGrid(local, BodyRadius, 7UL);

            long cellX = FindLandCell(grid);
            Assert.That(grid.TryFeatureFor(cellX, 0, out SurfaceFeature first), Is.True);
            Assert.That(grid.TryFeatureFor(cellX, 0, out SurfaceFeature second), Is.True);

            Assert.That(second.CenterX, Is.EqualTo(first.CenterX));
            Assert.That(second.CenterY, Is.EqualTo(first.CenterY));
            Assert.That(second.Width, Is.EqualTo(first.Width));
            Assert.That(second.Height, Is.EqualTo(first.Height));
            Assert.That(second.Rotation, Is.EqualTo(first.Rotation));

            Assert.That(first.Width, Is.InRange(
                SolarSystemConstants.SurfaceFeatureMinWidth,
                SolarSystemConstants.SurfaceFeatureMaxWidth));
            Assert.That(first.Height, Is.InRange(
                SolarSystemConstants.SurfaceFeatureMinHeight,
                SolarSystemConstants.SurfaceFeatureMaxHeight));
            Assert.That(first.CenterX, Is.EqualTo((cellX + 0.5) * SolarSystemConstants.SurfaceCellSize).Within(
                SolarSystemConstants.SurfaceCellSize * 0.25 + 1e-9));

            Assert.That(grid.TryFeatureFor(cellX + 1, 0, out SurfaceFeature neighbour), Is.True);
            Assert.That(
                neighbour.CenterX == first.CenterX && neighbour.CenterY == first.CenterY,
                Is.False,
                "neighbouring cells must not put their shapes on top of each other");
        }

        // #3 — a sea cell has no feature, and a land cell has one. The test finds a real land
        // direction and a real sea direction on this geography, so it cannot pass on a constant.
        [Test]
        public void SeaCells_HaveNoFeature()
        {
            PlanetGeography geography = PlanetGeography.Create(Settings);

            SurfaceFeatureGrid landGrid = FindGrid(geography, true);
            SurfaceFeatureGrid seaGrid = FindGrid(geography, false);

            Assert.That(landGrid.TryFeatureFor(0, 0, out _), Is.True, "a land cell must have a feature");
            Assert.That(seaGrid.TryFeatureFor(0, 0, out _), Is.False, "a sea cell must have none");
        }

        // #4 — a body with no geography is all land: barren planets and every moon.
        [Test]
        public void NoGeography_IsAllLand()
        {
            var grid = new SurfaceFeatureGrid(null, BodyRadius, 3UL);

            for (long cell = -3; cell <= 3; cell++)
            {
                Assert.That(grid.IsLandAtCell(cell, cell), Is.True);
                Assert.That(grid.TryFeatureFor(cell, cell, out _), Is.True);
            }
        }

        /// <summary>The first cell whose right neighbour is also land, so both have a feature.</summary>
        private static long FindLandCell(SurfaceFeatureGrid grid)
        {
            for (long cell = 0; cell < 64; cell++)
            {
                if (grid.IsLandAtCell(cell, 0) && grid.IsLandAtCell(cell + 1, 0))
                {
                    return cell;
                }
            }

            Assert.Fail("no two neighbouring land cells found near the landing point");
            return 0L;
        }

        /// <summary>
        /// A landing point whose centre cell is land (or sea), found by walking a Fibonacci spread.
        /// Testing the cell, not just the direction, keeps the test about the grid and not about a
        /// coastline that happens to cross the cell.
        /// </summary>
        private static SurfaceFeatureGrid FindGrid(PlanetGeography geography, bool land)
        {
            double golden = Math.PI * (3.0 - Math.Sqrt(5.0));

            for (int i = 0; i < 512; i++)
            {
                double y = 1.0 - 2.0 * (i + 0.5) / 512.0;
                double radius = Math.Sqrt(Math.Max(0.0, 1.0 - y * y));
                double theta = golden * i;
                var direction = new Vec3d(Math.Cos(theta) * radius, y, Math.Sin(theta) * radius).Normalized;

                var grid = new SurfaceFeatureGrid(
                    new PlanetLocalSurface(geography, direction, 0.1),
                    BodyRadius,
                    0UL);

                if (grid.IsLandAtCell(0, 0) == land)
                {
                    return grid;
                }
            }

            Assert.Fail("no " + (land ? "land" : "sea") + " cell found");
            return null;
        }
    }
}
