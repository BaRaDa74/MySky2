using System.Collections.Generic;
using MySky2.Core.Geography;
using MySky2.Core.Systems;
using UnityEngine;
using UnityEngine.Rendering;

namespace MySky2.Game.SolarSystem
{
    /// <summary>
    /// The flat tile layer of a landing (spec: landing-spec.md §4, §5): the scene's <c>Tile Camera</c>
    /// draws a fixed 3x3 grid of tile objects under <c>Tile space</c>. The camera stays over the
    /// centre tile (tile4) and wraps to the opposite edge when it crosses a tile edge. The tiles
    /// never move; only the feature mesh under each tile changes, to the planet patch around the
    /// camera's logical place.
    ///
    /// <para>
    /// The camera clears depth before it draws, so the planet's geometry and the tiles never talk:
    /// nothing can cut, hide or z-fight with the other layer. They agree only by coordinates — each
    /// tile's content comes from the planet patch its grid offset stands for, and a cell's identity
    /// is a hash of the sphere direction it stands for, so a shape keeps its place on the body while
    /// the content moves from tile to tile.
    /// </para>
    ///
    /// <para>
    /// There is no ground mesh. The planet's own flat colour is the ground the player sees, and the
    /// features are the only thing this layer adds.
    /// </para>
    /// </summary>
    public sealed class SurfaceLayer : System.IDisposable
    {
        /// <summary>Layer the tiles live on. It must exist in the project's layers.</summary>
        public const string LayerName = "Surface";

        /// <summary>Last user layer, used only if the name is missing.</summary>
        private const int FallbackLayerIndex = 8;

        private const string ShaderName = "MySky2/SurfaceFeature";
        private const string TileNamePrefix = "tile";
        private const string FeaturesName = "Features";

        private static readonly int LitColourId = Shader.PropertyToID("_LitColor");
        private static readonly int UnlitColourId = Shader.PropertyToID("_UnlitColor");

        private readonly Camera surfaceCamera;
        private readonly Camera rigCamera;
        private readonly Transform tileSpace;
        private readonly int savedMask;
        private readonly int layer;
        private readonly int patchCount;
        private readonly MeshRenderer[] tileRenderers;
        private readonly Mesh[] tileMeshes;
        private readonly Material material;

        private SurfaceFeatureGrid grid;
        private long patchEast = long.MinValue;
        private long patchNorth = long.MinValue;
        private bool built;

        /// <param name="rigCamera">The main camera, whose mask this layer clears while it draws.</param>
        /// <param name="tileCamera">The scene's tile camera, owned by <see cref="TileCameraController"/>.</param>
        /// <param name="tileSpace">The fixed Tile Space rig. Its origin is the centre of tile4.</param>
        /// <param name="litColour">The landed body's own land colour, so the shapes match the ground.</param>
        public SurfaceLayer(Camera rigCamera, Camera tileCamera, Transform tileSpace, Color litColour)
        {
            this.rigCamera = rigCamera;
            this.tileSpace = tileSpace;

            layer = LayerMask.NameToLayer(LayerName);
            if (layer < 0)
            {
                layer = FallbackLayerIndex;
            }

            // The main camera must not draw the tiles: they are in the tile camera's space, not this
            // one. The mask is restored on dispose.
            savedMask = rigCamera != null ? rigCamera.cullingMask : 0;
            if (rigCamera != null)
            {
                rigCamera.cullingMask = savedMask & ~(1 << layer);
            }

            // The scene owns the tile camera through TileCameraController. Its layering, clear flags
            // and placement stay the artist's decision; this layer only turns its draw on and off.
            surfaceCamera = tileCamera;

            if (surfaceCamera != null)
            {
                // The tiles must be in the tile camera's mask, whatever else it draws, and it must
                // draw after the craft camera.
                surfaceCamera.cullingMask |= 1 << layer;
                if (rigCamera != null)
                {
                    surfaceCamera.depth = rigCamera.depth + 1f;
                }

                surfaceCamera.enabled = false;
            }
            else
            {
                Debug.LogError(
                    "[SurfaceLayer] The scene has no Tile Camera; the surface features cannot be drawn.");
            }

            Shader shader = Shader.Find(ShaderName);
            if (shader == null)
            {
                Debug.LogError(
                    "[SurfaceLayer] Shader '" + ShaderName + "' was not found; the surface features cannot be drawn.");
            }
            else
            {
                material = new Material(shader)
                {
                    name = "MySky2 Surface Feature (runtime)",
                    hideFlags = HideFlags.DontSave,
                };

                if (material.HasProperty(LitColourId))
                {
                    material.SetColor(LitColourId, litColour);
                }

                if (material.HasProperty(UnlitColourId))
                {
                    material.SetColor(UnlitColourId, litColour * 0.25f);
                }
            }

            patchCount = SolarSystemConstants.SurfaceWindowPatches * SolarSystemConstants.SurfaceWindowPatches;
            if (patchCount < 1)
            {
                patchCount = 1;
            }

            tileRenderers = new MeshRenderer[patchCount];
            tileMeshes = new Mesh[patchCount];

            if (this.tileSpace != null)
            {
                EnsureTiles();
            }
        }

        /// <summary>
        /// Starts the layer on a landing. <paramref name="local"/> is the landing plane, and
        /// <paramref name="unitsPerRadian"/> is the body's radius, which turns the plane into sphere
        /// coordinates. The tile rig stays where it is in the scene.
        /// </summary>
        public void Show(
            PlanetLocalSurface local,
            double unitsPerRadian,
            ulong seed)
        {
            if (tileSpace != null)
            {
                // The tile plane is flat under world up: the rig's position is free, its rotation is not.
                tileSpace.rotation = Quaternion.identity;
            }

            if (surfaceCamera != null)
            {
                surfaceCamera.enabled = true;
            }

            grid = new SurfaceFeatureGrid(local, unitsPerRadian, seed);
            built = false;
            patchEast = long.MinValue;
            patchNorth = long.MinValue;

            for (int i = 0; i < tileMeshes.Length; i++)
            {
                if (tileMeshes[i] != null)
                {
                    tileMeshes[i].Clear();
                }
            }
        }

        public void Hide()
        {
            if (surfaceCamera != null)
            {
                surfaceCamera.enabled = false;
            }

            built = false;
        }

        /// <summary>
        /// Follows the logical player place over the tiles, which never move. The local position is
        /// the player in the surface frame: +X is east, +Y is up and +Z is south. The tile camera
        /// transform is placed by <see cref="TileCameraController"/>; this layer only updates the
        /// tile content when the logical place enters a new planet patch.
        /// </summary>
        public void Update(Vector3 localPosition)
        {
            if (tileSpace == null)
            {
                return;
            }

            double planeEast = localPosition.x;
            double planeNorth = -localPosition.z;

            long nextEast = SurfaceFeatureGrid.CentredPatchIndexAt(planeEast);
            long nextNorth = SurfaceFeatureGrid.CentredPatchIndexAt(planeNorth);

            if (built && nextEast == patchEast && nextNorth == patchNorth)
            {
                return;
            }

            patchEast = nextEast;
            patchNorth = nextNorth;
            built = true;
            RebuildTiles();
        }

        public void Dispose()
        {
            if (rigCamera != null)
            {
                rigCamera.cullingMask = savedMask;
            }

            // The scene camera stays in the scene: only its draw is turned off.
            if (surfaceCamera != null)
            {
                surfaceCamera.enabled = false;
            }

            for (int i = 0; i < tileMeshes.Length; i++)
            {
                if (tileRenderers[i] != null)
                {
                    MeshFilter filter = tileRenderers[i].GetComponent<MeshFilter>();
                    if (filter != null)
                    {
                        filter.sharedMesh = null;
                    }
                }

                if (tileMeshes[i] != null)
                {
                    tileMeshes[i].Clear();
                    Object.Destroy(tileMeshes[i]);
                    tileMeshes[i] = null;
                }
            }

            if (material != null)
            {
                Object.Destroy(material);
            }
        }

        /// <summary>
        /// Finds or creates the nine tile objects under Tile Space, puts them in the 3x3 grid
        /// dictated by the patch size, and gives each a Feature mesh child. tile4 is the centre.
        /// </summary>
        private void EnsureTiles()
        {
            int side = SolarSystemConstants.SurfaceWindowPatches;
            int centre = side / 2;
            float size = (float)SolarSystemConstants.SurfacePatchSize;

            for (int i = 0; i < patchCount; i++)
            {
                Transform tile = FindTile(tileSpace, i);
                if (tile == null)
                {
                    tile = new GameObject(TileNamePrefix + i).transform;
                    tile.SetParent(tileSpace, false);
                }

                tile.gameObject.layer = layer;
                int col = i % side;
                int row = i / side;
                tile.localPosition = new Vector3((col - centre) * size, 0f, (row - centre) * size);
                tile.localRotation = Quaternion.identity;
                tile.localScale = Vector3.one;

                Transform features = tile.Find(FeaturesName);
                if (features == null)
                {
                    features = new GameObject(FeaturesName).transform;
                    features.SetParent(tile, false);
                }

                features.gameObject.layer = layer;
                features.localPosition = Vector3.zero;
                features.localRotation = Quaternion.identity;
                features.localScale = Vector3.one;

                MeshFilter filter = features.GetComponent<MeshFilter>();
                if (filter == null)
                {
                    filter = features.gameObject.AddComponent<MeshFilter>();
                }

                MeshRenderer renderer = features.GetComponent<MeshRenderer>();
                if (renderer == null)
                {
                    renderer = features.gameObject.AddComponent<MeshRenderer>();
                }

                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

                Mesh mesh = new Mesh { name = "MySky2 Surface Tile " + i, hideFlags = HideFlags.DontSave };
                filter.sharedMesh = mesh;
                tileRenderers[i] = renderer;
                tileMeshes[i] = mesh;
            }
        }

        /// <summary>
        /// Finds the tile child for an index, accepting names like <c>tile4</c>, <c>Tile4</c> or
        /// <c>Tile 4</c>, so scene objects the artist named by hand are reused, not duplicated.
        /// </summary>
        private static Transform FindTile(Transform space, int index)
        {
            string wanted = TileNamePrefix + index;
            for (int i = 0; i < space.childCount; i++)
            {
                Transform child = space.GetChild(i);
                string key = child.name
                    .Replace(" ", string.Empty)
                    .Replace("_", string.Empty)
                    .ToLowerInvariant();
                if (key == wanted)
                {
                    return child;
                }
            }

            return null;
        }

        /// <summary>
        /// Rebuilds all nine tile meshes around the centre patch. A tile at grid offset (dx, dz)
        /// from tile4 shows the planet patch whose east index is patchEast + dx and north index is
        /// patchNorth - dz, because the tile grid's +Z is south.
        /// </summary>
        private void RebuildTiles()
        {
            int side = SolarSystemConstants.SurfaceWindowPatches;
            int centre = side / 2;
            int slot = 0;

            for (int row = 0; row < side && slot < patchCount; row++)
            {
                for (int col = 0; col < side && slot < patchCount; col++)
                {
                    long tileEast = patchEast + (col - centre);
                    long tileNorth = patchNorth - (row - centre);
                    BuildTile(slot, tileEast, tileNorth);
                    slot++;
                }
            }
        }

        /// <summary>
        /// Fills one tile mesh with the features of its planet patch. The vertices are in tile-local
        /// space, so the tile object never moves: shape position = feature plane position minus the
        /// patch centre.
        /// </summary>
        private void BuildTile(int slot, long tileEast, long tileNorth)
        {
            Mesh mesh = tileMeshes[slot];
            if (mesh == null)
            {
                return;
            }

            var vertices = new List<Vector3>(256);
            var normals = new List<Vector3>(256);
            var triangles = new List<int>(384);

            int cells = SurfaceFeatureGrid.CellsPerPatch;
            long firstCellX = SurfaceFeatureGrid.FirstCellOfCentredPatch(tileEast);
            long firstCellZ = SurfaceFeatureGrid.FirstCellOfCentredPatch(tileNorth);
            double centreEast = tileEast * SolarSystemConstants.SurfacePatchSize;
            double centreNorth = tileNorth * SolarSystemConstants.SurfacePatchSize;

            for (int cz = 0; cz < cells; cz++)
            {
                for (int cx = 0; cx < cells; cx++)
                {
                    SurfaceFeature feature;
                    if (grid != null && grid.TryFeatureFor(firstCellX + cx, firstCellZ + cz, out feature))
                    {
                        var localFeature = new SurfaceFeature(
                            feature.CellX,
                            feature.CellY,
                            feature.CenterX - centreEast,
                            feature.CenterY - centreNorth,
                            feature.Width,
                            feature.Height,
                            feature.Rotation);
                        AddShape(vertices, normals, triangles, localFeature);
                    }
                }
            }

            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
        }

        /// <summary>
        /// A four-sided cone on the plane: a square base turned by the feature's own angle and an
        /// apex above the centre. Both windings of every side are emitted, so the culling mode can
        /// never leave a shape invisible; the depth test keeps the near faces.
        /// </summary>
        private static void AddShape(
            List<Vector3> vertices,
            List<Vector3> normals,
            List<int> triangles,
            in SurfaceFeature feature)
        {
            float half = (float)(feature.Width * 0.5);
            float height = (float)feature.Height;
            float cos = Mathf.Cos((float)feature.Rotation);
            float sin = Mathf.Sin((float)feature.Rotation);

            // The plane's north is the surface frame's -Z, so a plane point (x, y) is local (x, 0, -y).
            float centreX = (float)feature.CenterX;
            float centreZ = -(float)feature.CenterY;

            var corners = new Vector3[4];
            corners[0] = new Vector3(-half, 0f, -half);
            corners[1] = new Vector3(half, 0f, -half);
            corners[2] = new Vector3(half, 0f, half);
            corners[3] = new Vector3(-half, 0f, half);

            for (int i = 0; i < 4; i++)
            {
                Vector3 p = corners[i];
                corners[i] = new Vector3(
                    centreX + p.x * cos - p.z * sin,
                    0f,
                    centreZ + p.x * sin + p.z * cos);
            }

            var apex = new Vector3(centreX, height, centreZ);

            for (int i = 0; i < 4; i++)
            {
                Vector3 a = corners[i];
                Vector3 b = corners[(i + 1) % 4];
                var outward = new Vector3((a.x + b.x) * 0.5f - centreX, 0f, (a.z + b.z) * 0.5f - centreZ);

                Vector3 normal = Vector3.Cross(b - a, apex - a);
                if (normal.sqrMagnitude < 1e-6f)
                {
                    continue;
                }

                normal.Normalize();
                if (Vector3.Dot(normal, outward) < 0f)
                {
                    normal = -normal;
                }

                AddTriangle(vertices, normals, triangles, a, b, apex, normal);
                AddTriangle(vertices, normals, triangles, b, a, apex, normal);
            }
        }

        private static void AddTriangle(
            List<Vector3> vertices,
            List<Vector3> normals,
            List<int> triangles,
            Vector3 a,
            Vector3 b,
            Vector3 c,
            Vector3 normal)
        {
            int index = vertices.Count;
            vertices.Add(a);
            normals.Add(normal);
            vertices.Add(b);
            normals.Add(normal);
            vertices.Add(c);
            normals.Add(normal);
            triangles.Add(index);
            triangles.Add(index + 1);
            triangles.Add(index + 2);
        }
    }
}
