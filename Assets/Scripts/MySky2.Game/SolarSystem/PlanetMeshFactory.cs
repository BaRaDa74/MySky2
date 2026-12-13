using MySky2.Core.Geography;
using UnityEngine;
using UnityEngine.Rendering;

namespace MySky2.Game.SolarSystem
{
    /// <summary>
    /// Turns the Core coastline mesh into a Unity mesh (spec: planet-geography-spec.md §6). The
    /// Core side owns every position; this file only copies them and makes submesh 0 land and
    /// submesh 1 sea, so the two materials never mix.
    /// </summary>
    public static class PlanetMeshFactory
    {
        /// <summary>
        /// Builds the mesh for <paramref name="surface"/>. It is created at run time with
        /// <see cref="HideFlags.DontSave"/>, so the owner must destroy it.
        /// </summary>
        public static Mesh Create(PlanetSurfaceMesh surface, string name)
        {
            if (surface == null || surface.Vertices.Length == 0)
            {
                return null;
            }

            var vertices = new Vector3[surface.Vertices.Length];
            var normals = new Vector3[surface.Vertices.Length];

            for (int i = 0; i < surface.Vertices.Length; i++)
            {
                MySky2.Core.Coordinates.Vec3d point = surface.Vertices[i];
                var vector = new Vector3((float)point.X, (float)point.Y, (float)point.Z);
                vertices[i] = vector;

                // The sphere is the unit sphere, so the surface normal is the position itself.
                normals[i] = vector;
            }

            var mesh = new Mesh
            {
                name = name,
                hideFlags = HideFlags.DontSave,
                indexFormat = IndexFormat.UInt32,
            };

            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);

            mesh.subMeshCount = 2;
            mesh.SetTriangles(surface.LandTriangles, 0);
            mesh.SetTriangles(surface.SeaTriangles, 1);

            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
