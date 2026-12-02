using System;
using System.Collections.Generic;
using MySky2.Core.Coordinates;
using MySky2.Core.Galaxy;
using MySky2.Game.Starfield;
using UnityEngine;

namespace MySky2.Game.Rig
{
    /// <summary>
    /// Scene-view gizmos for the coordinate proof (§11.4). Gizmos render in the Scene view only, never
    /// in a build, and no GameObject is created for anything drawn here — including the stars, which
    /// are StarData values from a cached field rather than scene objects.
    ///
    /// Star markers are drawn in every mode except Off, and only for stars inside the view sphere, so
    /// "every marker sits inside the 5,000-unit sphere" and "the dead cube corners hold nothing" are
    /// both visible at a glance.
    /// </summary>
    public sealed class SectorGizmos : MonoBehaviour
    {
        private static readonly Color CurrentSectorColor = new Color(1f, 1f, 1f, 0.9f);
        private static readonly Color NeighbourColor = new Color(0.7f, 0.75f, 0.8f, 0.18f);
        private static readonly Color StreamingBoundColor = new Color(0.55f, 0.6f, 0.7f, 0.12f);
        private static readonly Color CellColor = new Color(0.8f, 0.82f, 0.85f, 0.16f);
        private static readonly Color SphereColor = new Color(1f, 0.85f, 0.35f, 0.55f);

        private static Mesh starMarker;

        [SerializeField] private GalaxyDebugDriver driver;
        [SerializeField] private GizmoMode mode = GizmoMode.CellGrid;

        public GizmoMode Mode { get { return mode; } }

        public void CycleMode()
        {
            mode = (GizmoMode)(((int)mode + 1) % 4);
        }

        private void OnDrawGizmos()
        {
            if (driver == null)
            {
                driver = FindFirstObjectByType<GalaxyDebugDriver>();
            }

            if (driver == null || mode == GizmoMode.Off)
            {
                return;
            }

            SectorCoord sector = driver.Position.Sector;
            DrawStreamingBound(sector);
            DrawStars();

            if (mode == GizmoMode.CellGrid || mode == GizmoMode.CellGridAndViewSphere)
            {
                DrawSectorCube(sector, CurrentSectorColor);
                DrawNeighbourRing(sector);
                DrawCellLattice(sector);
            }

            if (mode == GizmoMode.ViewSphere || mode == GizmoMode.CellGridAndViewSphere)
            {
                DrawViewSphere();
            }
        }

        /// <summary>The 11 x 11 x 11 data bound as one cube: the whole streamed neighbourhood.</summary>
        private void DrawStreamingBound(SectorCoord sector)
        {
            double size = CoordinateConstants.SectorSize;
            double extent = (2 * CoordinateConstants.SectorRadius + 1) * size;
            Vec3d origin = sector.OriginInAbsoluteUnits;

            Gizmos.color = StreamingBoundColor;
            DrawWireCube(new Vec3d(
                origin.X + extent * 0.5,
                origin.Y + extent * 0.5,
                origin.Z + extent * 0.5), extent);
        }

        private void DrawSectorCube(SectorCoord sector, Color color)
        {
            double size = CoordinateConstants.SectorSize;
            Vec3d origin = sector.OriginInAbsoluteUnits;

            Gizmos.color = color;
            DrawWireCube(new Vec3d(
                origin.X + size * 0.5,
                origin.Y + size * 0.5,
                origin.Z + size * 0.5), size);
        }

        private void DrawNeighbourRing(SectorCoord sector)
        {
            Gizmos.color = NeighbourColor;
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        if (dx == 0 && dy == 0 && dz == 0)
                        {
                            continue;
                        }

                        SectorCoord neighbour;
                        if (TryOffset(sector, dx, dy, dz, out neighbour))
                        {
                            DrawSectorCube(neighbour, NeighbourColor);
                        }
                    }
                }
            }
        }

        /// <summary>The 10 x 10 x 10 cell lattice of the current sector: 3 x 11 x 11 = 363 lines.</summary>
        private void DrawCellLattice(SectorCoord sector)
        {
            double size = CoordinateConstants.SectorSize;
            double step = CoordinateConstants.CellSize;
            int cells = CoordinateConstants.CellsPerSectorAxis;
            Vec3d origin = sector.OriginInAbsoluteUnits;

            Gizmos.color = CellColor;
            for (int i = 0; i <= cells; i++)
            {
                double a = i * step;
                for (int j = 0; j <= cells; j++)
                {
                    double b = j * step;

                    DrawLine(
                        new Vec3d(origin.X, origin.Y + a, origin.Z + b),
                        new Vec3d(origin.X + size, origin.Y + a, origin.Z + b));
                    DrawLine(
                        new Vec3d(origin.X + a, origin.Y, origin.Z + b),
                        new Vec3d(origin.X + a, origin.Y + size, origin.Z + b));
                    DrawLine(
                        new Vec3d(origin.X + a, origin.Y + b, origin.Z),
                        new Vec3d(origin.X + a, origin.Y + b, origin.Z + size));
                }
            }
        }

        /// <summary>
        /// Octahedral markers for the stars inside the view sphere (§11.4), sized by importance and
        /// coloured by spectral class. Only visible stars are drawn: a marker outside the 5,000-unit
        /// sphere would be a population bug, and drawing the rest would hide that.
        /// </summary>
        private void DrawStars()
        {
            SectorStarCache stars = driver.Streamer.Stars;

            // Updated here as well as in LateUpdate: the Scene view also draws outside Play mode,
            // where no frame runs, and each repaint still fills a few more sectors.
            driver.Streamer.Update(driver.Position, GalaxyDebugDriver.StarSectorsPerRefresh);

            IReadOnlyList<StarData> visible = stars.Visible;
            Mesh marker = StarMarker;

            for (int i = 0; i < visible.Count; i++)
            {
                StarData star = visible[i];
                // Shared with the pixel starfield, so Scene view and Game view always agree (§8.2).
                Gizmos.color = SpectralPalette.Display(star.Spectral);

                // World units, because gizmo markers scale with the scene: 10-50 units reads as a few
                // pixels at the 5,000-unit rim and stays small next to the camera.
                float size = 10f + (float)star.Importance * 40f;
                Gizmos.DrawMesh(
                    marker,
                    driver.ToRenderSpace(star.Position.ToAbsoluteUnits()),
                    Quaternion.identity,
                    new Vector3(size, size, size));
            }
        }

        private static Mesh StarMarker
        {
            get
            {
                if (starMarker == null)
                {
                    starMarker = BuildOctahedron();
                }

                return starMarker;
            }
        }

        /// <summary>Unit-radius octahedron: 6 vertices, 8 triangles, built once.</summary>
        private static Mesh BuildOctahedron()
        {
            var mesh = new Mesh();
            mesh.name = "MySky2StarMarker";
            mesh.hideFlags = HideFlags.HideAndDontSave;
            mesh.vertices = new[]
            {
                new Vector3(0f, 1f, 0f),
                new Vector3(1f, 0f, 0f),
                new Vector3(0f, 0f, 1f),
                new Vector3(-1f, 0f, 0f),
                new Vector3(0f, 0f, -1f),
                new Vector3(0f, -1f, 0f),
            };
            mesh.triangles = new[]
            {
                0, 1, 2,
                0, 2, 3,
                0, 3, 4,
                0, 4, 1,
                5, 2, 1,
                5, 3, 2,
                5, 4, 3,
                5, 1, 4,
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void DrawViewSphere()
        {
            Vec3d player = driver.Position.ToAbsoluteUnits();
            Gizmos.color = SphereColor;
            Gizmos.DrawWireSphere(
                driver.ToRenderSpace(player),
                (float)CoordinateConstants.ViewDistance);
        }

        private void DrawWireCube(Vec3d centerInAbsoluteUnits, double edgeUnits)
        {
            float edge = (float)edgeUnits;
            Gizmos.DrawWireCube(driver.ToRenderSpace(centerInAbsoluteUnits), new Vector3(edge, edge, edge));
        }

        private void DrawLine(Vec3d fromInAbsoluteUnits, Vec3d toInAbsoluteUnits)
        {
            Gizmos.DrawLine(
                driver.ToRenderSpace(fromInAbsoluteUnits),
                driver.ToRenderSpace(toInAbsoluteUnits));
        }

        private static bool TryOffset(SectorCoord sector, int dx, int dy, int dz, out SectorCoord result)
        {
            try
            {
                result = sector.Offset(dx, dy, dz);
                return true;
            }
            catch (OverflowException)
            {
                // Only reachable when warped to an int extreme; the gizmo is skipped, nothing else.
                result = sector;
                return false;
            }
        }
    }
}
