using System.Collections.Generic;
using UnityEngine;

namespace MySky2.Game.SolarSystem
{
    /// <summary>
    /// Procedural retro-vector geometry (spec §9.1, §6.3). The planets are line globes: there is no
    /// texture, no lighting and no shadow in the system, so a globe is its own geometry and its own
    /// silhouette.
    ///
    /// <para>
    /// The star's geosphere used to be built here too, but it came out with no triangles, so the star
    /// is Unity's built-in sphere for now and this class only builds the planets' lines. When the
    /// geosphere returns it belongs here, with its facet colours baked per face.
    /// </para>
    /// </summary>
    public static class VectorMeshFactory
    {
        /// <summary>
        /// A unit-radius UV wire globe: <paramref name="meridians"/> half-circles from pole to pole
        /// and <paramref name="parallels"/> rings of latitude in between. Line topology, so one mesh
        /// serves every planet because the caller scales it to the planet's radius.
        /// </summary>
        /// <remarks>
        /// The segment counts are twice the crossing count — <c>2 x parallels</c> along a meridian and
        /// <c>2 x meridians</c> around a ring — so the polylines read as circles at 12 x 6 rather
        /// than as polygons. That is still 12 x 12 + 6 x 24 line segments per globe, which is
        /// nothing, and it is the whole cost of a planet.
        /// </remarks>
        public static Mesh WireGlobe(int meridians, int parallels)
        {
            if (meridians < 3 || parallels < 1)
            {
                throw new System.ArgumentOutOfRangeException(
                    nameof(meridians),
                    "A wire globe needs at least 3 meridians and 1 parallel.");
            }

            var vertices = new List<Vector3>(meridians * (2 * parallels + 1) + parallels * 2 * meridians);
            var indices = new List<int>(vertices.Capacity * 2);

            // Meridians: one half-circle per longitude, pole to pole. A half-circle spans pi along
            // theta and sits at a fixed phi, so the two ends are the poles, which every meridian
            // shares — the mesh is lines, so the shared points only cost duplicated vertices.
            int meridianSteps = 2 * parallels;
            for (int meridian = 0; meridian < meridians; meridian++)
            {
                float phi = 2f * Mathf.PI * meridian / meridians;
                int start = vertices.Count;

                for (int step = 0; step <= meridianSteps; step++)
                {
                    float theta = Mathf.PI * step / meridianSteps;
                    vertices.Add(Point(theta, phi));

                    if (step > 0)
                    {
                        indices.Add(start + step - 1);
                        indices.Add(start + step);
                    }
                }
            }

            // Parallels: rings of latitude between the poles. The poles themselves are left out: a
            // ring there collapses to a point and would only draw as a dot.
            int parallelSteps = 2 * meridians;
            for (int parallel = 1; parallel <= parallels; parallel++)
            {
                float theta = Mathf.PI * parallel / (parallels + 1);
                int start = vertices.Count;

                for (int step = 0; step < parallelSteps; step++)
                {
                    float phi = 2f * Mathf.PI * step / parallelSteps;
                    vertices.Add(Point(theta, phi));
                }

                for (int step = 0; step < parallelSteps; step++)
                {
                    indices.Add(start + step);
                    indices.Add(start + (step + 1) % parallelSteps);
                }
            }

            var mesh = new Mesh
            {
                name = "MySky2 Wire Globe",
                hideFlags = HideFlags.DontSave,
            };

            mesh.SetVertices(vertices);
            mesh.SetIndices(indices.ToArray(), MeshTopology.Lines, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Unit direction on the sphere: +Y at theta 0, +X at phi 0.</summary>
        private static Vector3 Point(float theta, float phi)
        {
            float sinTheta = Mathf.Sin(theta);
            return new Vector3(sinTheta * Mathf.Cos(phi), Mathf.Cos(theta), sinTheta * Mathf.Sin(phi));
        }
    }
}
