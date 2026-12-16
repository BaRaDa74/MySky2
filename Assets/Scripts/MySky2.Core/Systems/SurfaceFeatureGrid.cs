using System;
using MySky2.Core.Coordinates;
using MySky2.Core.Galaxy;
using MySky2.Core.Geography;

namespace MySky2.Core.Systems
{
    /// <summary>
    /// One surface feature on the flat landing plane (spec: landing-spec.md §5). Its centre is in
    /// surface units on the plane, measured from the landing point, and it stands on the plane.
    /// </summary>
    public readonly struct SurfaceFeature
    {
        /// <summary>Cell that owns this feature; a place on the sphere, not on the plane.</summary>
        public readonly long CellX;

        public readonly long CellY;

        /// <summary>Surface units from the landing point, along the plane's east axis.</summary>
        public readonly double CenterX;

        /// <summary>Surface units from the landing point, along the plane's north axis.</summary>
        public readonly double CenterY;

        /// <summary>Surface units. Side of the base square.</summary>
        public readonly double Width;

        /// <summary>Surface units. Height above the plane.</summary>
        public readonly double Height;

        /// <summary>Radians. Turn of the base square about the up axis.</summary>
        public readonly double Rotation;

        public SurfaceFeature(
            long cellX,
            long cellY,
            double centerX,
            double centerY,
            double width,
            double height,
            double rotation)
        {
            CellX = cellX;
            CellY = cellY;
            CenterX = centerX;
            CenterY = centerY;
            Width = width;
            Height = height;
            Rotation = rotation;
        }
    }

    /// <summary>
    /// Where the surface features stand (spec: landing-spec.md §5). Pure data and maths: no Unity
    /// type, no mesh, no scene object.
    ///
    /// <para>
    /// The cell grid is absolute on the plane, so a rebuild always puts a feature back in the same
    /// place. A cell's identity is a hash of the sphere direction it stands for, taken from
    /// <see cref="PlanetLocalSurface"/>, so the id names a place on the body: the plane and the
    /// globe are linked by coordinates only.
    /// </para>
    ///
    /// <para>
    /// One shape per land cell and none over the sea. A body with no geography is all land, which is
    /// what a barren planet and every moon are.
    /// </para>
    /// </summary>
    public sealed class SurfaceFeatureGrid
    {
        /// <summary>Hash channel of a cell id. Separate from the layout channels, so no other value moves.</summary>
        private const ulong FeatureChannel = 0x2B;

        /// <summary>Hash channel of one shape's own numbers, mixed on top of its cell id.</summary>
        private const ulong ShapeChannel = 0x2C;

        /// <summary>Direction components per unit, 2^20: ~1e-6 rad, far finer than a cell.</summary>
        private const double DirectionQuantum = 1048576.0;

        private readonly PlanetLocalSurface local;
        private readonly double unitsPerRadian;
        private readonly ulong seed;

        /// <param name="local">The landing plane of the body; null means "no geography, all land".</param>
        /// <param name="unitsPerRadian">Surface units per radian of the sphere: the body's radius.</param>
        /// <param name="seed">A stable seed, e.g. the body's geography seed.</param>
        public SurfaceFeatureGrid(PlanetLocalSurface local, double unitsPerRadian, ulong seed)
        {
            if (!(unitsPerRadian > 0.0) || double.IsInfinity(unitsPerRadian))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(unitsPerRadian),
                    unitsPerRadian,
                    "The body radius must be finite and positive.");
            }

            this.local = local;
            this.unitsPerRadian = unitsPerRadian;
            this.seed = seed;
        }

        /// <summary>Cells in one patch's side: 10 for a 500-unit patch of 50-unit cells.</summary>
        public static int CellsPerPatch
        {
            get
            {
                double cells = SolarSystemConstants.SurfacePatchSize / SolarSystemConstants.SurfaceCellSize;
                return cells < 1.0 ? 1 : (int)cells;
            }
        }

        /// <summary>The cell index that holds a plane coordinate, flooring toward negative infinity.</summary>
        public static long CellIndexAt(double planeUnits)
        {
            return (long)Math.Floor(planeUnits / SolarSystemConstants.SurfaceCellSize);
        }

        /// <summary>The patch index that holds a plane coordinate, flooring toward negative infinity.</summary>
        public static long PatchIndexAt(double planeUnits)
        {
            return (long)Math.Floor(planeUnits / SolarSystemConstants.SurfacePatchSize);
        }

        /// <summary>
        /// The centred patch index that holds a plane coordinate: patch Q is centred on Q times the
        /// patch size and covers half a patch to each side. Patch 0 is centred on the landing point,
        /// so tile4 at the origin holds patch 0.
        /// </summary>
        public static long CentredPatchIndexAt(double planeUnits)
        {
            double size = SolarSystemConstants.SurfacePatchSize;
            return (long)Math.Floor((planeUnits + size * 0.5) / size);
        }

        /// <summary>Wraps a plane coordinate into the tile square centred on zero: [-half, +half).</summary>
        public static double WrapToTile(double planeUnits)
        {
            return planeUnits - CentredPatchIndexAt(planeUnits) * SolarSystemConstants.SurfacePatchSize;
        }

        /// <summary>
        /// First cell index of a centred patch. Patch Q covers Q times the patch size plus or minus
        /// half a patch, so on the 50-unit cell grid it starts at cell 10Q - 5.
        /// </summary>
        public static long FirstCellOfCentredPatch(long patchIndex)
        {
            double centre = patchIndex * SolarSystemConstants.SurfacePatchSize;
            return CellIndexAt(centre - SolarSystemConstants.SurfacePatchSize * 0.5);
        }

        /// <summary>True when the cell's centre is land, so it owns a feature.</summary>
        public bool IsLandAtCell(long cellX, long cellY)
        {
            if (local == null || !local.IsValid)
            {
                return true;
            }

            double centreX = (cellX + 0.5) * SolarSystemConstants.SurfaceCellSize;
            double centreY = (cellY + 0.5) * SolarSystemConstants.SurfaceCellSize;
            return local.IsLandAt(centreX / unitsPerRadian, centreY / unitsPerRadian);
        }

        /// <summary>
        /// The feature of one cell, or false when the cell is sea. The same cell always gives the
        /// same feature, so a rebuilt patch cannot move the shapes.
        /// </summary>
        public bool TryFeatureFor(long cellX, long cellY, out SurfaceFeature feature)
        {
            feature = default(SurfaceFeature);

            if (!IsLandAtCell(cellX, cellY))
            {
                return false;
            }

            double size = SolarSystemConstants.SurfaceCellSize;
            double centreX = (cellX + 0.5) * size;
            double centreY = (cellY + 0.5) * size;

            ulong h = CellHash(cellX, cellY, centreX, centreY);

            // Jitter, but never past the cell: a shape may not lean on its neighbour.
            double offsetX = (Roll(h, 0) - 0.5) * size * 0.5;
            double offsetY = (Roll(h, 1) - 0.5) * size * 0.5;
            double width = SolarSystemConstants.SurfaceFeatureMinWidth +
                           Roll(h, 2) * (SolarSystemConstants.SurfaceFeatureMaxWidth -
                                         SolarSystemConstants.SurfaceFeatureMinWidth);
            double height = SolarSystemConstants.SurfaceFeatureMinHeight +
                            Roll(h, 3) * (SolarSystemConstants.SurfaceFeatureMaxHeight -
                                          SolarSystemConstants.SurfaceFeatureMinHeight);
            double rotation = Roll(h, 4) * Math.PI * 2.0;

            feature = new SurfaceFeature(
                cellX,
                cellY,
                centreX + offsetX,
                centreY + offsetY,
                width,
                height,
                rotation);

            return true;
        }

        /// <summary>
        /// The cell id: a hash of the sphere direction the cell's centre stands for, mixed with the
        /// cell index so two directions that round together still differ.
        /// </summary>
        private ulong CellHash(long cellX, long cellY, double centreX, double centreY)
        {
            long qx = 0;
            long qy = 0;
            long qz = 0;

            if (local != null && local.IsValid)
            {
                Vec3d direction = local.DirectionAt(centreX / unitsPerRadian, centreY / unitsPerRadian);
                qx = (long)Math.Round(direction.X * DirectionQuantum);
                qy = (long)Math.Round(direction.Y * DirectionQuantum);
                qz = (long)Math.Round(direction.Z * DirectionQuantum);
            }

            unchecked
            {
                ulong h = HashMix.Mix64(seed + FeatureChannel * 0x9E3779B97F4A7C15UL);
                h = HashMix.Mix64(h ^ (ulong)cellX);
                h = HashMix.Mix64(h ^ ((ulong)cellY * 0xD6E8FEB86659FD93UL));
                h = HashMix.Mix64(h ^ (ulong)qx);
                h = HashMix.Mix64(h ^ ((ulong)qy * 0xBF58476D1CE4E5B9UL));
                h = HashMix.Mix64(h ^ (ulong)qz);
                return h;
            }
        }

        /// <summary>One number in <c>[0, 1)</c> of a feature, keyed by its own channel.</summary>
        private static double Roll(ulong cellHash, ulong index)
        {
            unchecked
            {
                return HashToUnit.FromHash(
                    HashMix.Mix64(cellHash + ShapeChannel * 0x9E3779B97F4A7C15UL + index * 0x94D049BB133111EBUL));
            }
        }
    }
}
