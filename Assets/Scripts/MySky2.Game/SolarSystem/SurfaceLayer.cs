using System.Collections.Generic;
using MySky2.Core.Coordinates;
using MySky2.Core.Geography;
using MySky2.Core.Systems;
using UnityEngine;
using UnityEngine.Rendering;

namespace MySky2.Game.SolarSystem
{
    /// <summary>
    /// The flat tile layer of a landing (spec: landing-spec.md §4, §5): the scene's <c>Tile Camera</c>
    /// draws a 3x3 window of feature patches. The camera moves over the tiles; the tiles never move.
    /// If the scene has no tile camera, one is made here with the same settings.
    ///
    /// <para>
    /// The camera clears depth before it draws, so the planet's geometry and the tiles never talk:
    /// nothing can cut, hide or z-fight with the other layer. They agree only by coordinates — the
    /// window is placed on the landing plane and every cell's identity comes from the sphere
    /// direction it stands for, so a shape stays where it is while the window moves.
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

        /// <summary>The camera the scene already has for this space, by name.</summary>
        public const string TileCameraName = "Tile Camera";

        /// <summary>Last user layer, used only if the name is missing.</summary>
        private const int FallbackLayerIndex = 8;

        /// <summary>Surface units. Near clip of the surface camera; the craft never comes closer than the eye height.</summary>
        private const float CameraNearClip = 0.3f;

        private const string ShaderName = "MySky2/SurfaceFeature";

        private static readonly int LitColourId = Shader.PropertyToID("_LitColor");
        private static readonly int UnlitColourId = Shader.PropertyToID("_UnlitColor");

        private readonly Camera surfaceCamera;
        private readonly Camera rigCamera;
        private readonly GameObject tileCameraObject;
        private readonly bool ownsCamera;
        private readonly int savedMask;
        private readonly int layer;
        private readonly int patchCount;
        private readonly GameObject root;
        private readonly MeshRenderer[] patchRenderers;
        private readonly Mesh[] patchMeshes;
        private readonly Material material;

        private SurfaceFeatureGrid grid;
        private long patchX = long.MinValue;
        private long patchZ = long.MinValue;
        private bool built;

        /// <param name="rigCamera">The flying camera whose pose the layer copies and whose mask it clears.</param>
        /// <param name="litColour">The landed body's own land colour, so the shapes match the ground.</param>
        public SurfaceLayer(Camera rigCamera, Color litColour)
        {
            this.rigCamera = rigCamera;

            layer = LayerMask.NameToLayer(LayerName);
            if (layer < 0)
            {
                layer = FallbackLayerIndex;
            }

            // The main camera must not draw the tiles: they are in the surface camera's space, not
            // this one. The mask is restored on dispose.
            savedMask = rigCamera != null ? rigCamera.cullingMask : 0;
            if (rigCamera != null)
            {
                rigCamera.cullingMask = savedMask & ~(1 << layer);
            }

            root = new GameObject("Surface Layer Root");
            root.layer = layer;
            root.SetActive(false);

            // The scene owns this camera. It is only created when the scene has none, so the layering,
            // clear flags and the placement of the view stay the artist's decision.
            surfaceCamera = FindTileCamera();
            ownsCamera = surfaceCamera == null;

            if (ownsCamera)
            {
                var cameraObject = new GameObject("Surface Camera");
                cameraObject.transform.SetParent(root.transform, false);
                surfaceCamera = cameraObject.AddComponent<Camera>();
                surfaceCamera.clearFlags = CameraClearFlags.Depth;
                surfaceCamera.cullingMask = 1 << layer;
                surfaceCamera.nearClipPlane = CameraNearClip;
                surfaceCamera.farClipPlane = (float)SolarSystemConstants.SurfaceCameraFarClip;
                surfaceCamera.depth = rigCamera != null ? rigCamera.depth + 1f : 0f;
                surfaceCamera.fieldOfView = rigCamera != null ? rigCamera.fieldOfView : 60f;
                surfaceCamera.allowHDR = false;
            }
            else
            {
                // The tiles must be in the scene camera's mask, whatever else it draws, and it must
                // draw after the craft camera.
                surfaceCamera.cullingMask |= 1 << layer;
                if (rigCamera != null)
                {
                    surfaceCamera.depth = rigCamera.depth + 1f;
                }
            }

            tileCameraObject = ownsCamera ? null : surfaceCamera.gameObject;
            surfaceCamera.enabled = false;

            Shader shader = Shader.Find(ShaderName);
            if (shader == null)
            {
                Debug.LogError(
                    "[SurfaceLayer] Shader '" + ShaderName + "' was not found; the surface features cannot be drawn.",
                    root);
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

            patchRenderers = new MeshRenderer[patchCount];
            patchMeshes = new Mesh[patchCount];

            for (int i = 0; i < patchCount; i++)
            {
                var patch = new GameObject("Surface Patch " + i);
                patch.transform.SetParent(root.transform, false);
                patch.layer = layer;
                patch.AddComponent<MeshFilter>();
                MeshRenderer renderer = patch.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

                patchMeshes[i] = new Mesh { name = "MySky2 Surface Patch " + i, hideFlags = HideFlags.DontSave };
                patchRenderers[i] = renderer;
                patchRenderers[i].GetComponent<MeshFilter>().sharedMesh = patchMeshes[i];
            }
        }

        /// <summary>
        /// Starts the layer on a landing. <paramref name="originRender"/> is the landing point in
        /// render space, <paramref name="rotation"/> is the surface frame in world axes, and
        /// <paramref name="unitsPerRadian"/> is the body's radius, which turns the plane into sphere
        /// coordinates.
        /// </summary>
        public void Show(
            Vector3 originRender,
            Quaternion rotation,
            PlanetLocalSurface local,
            double unitsPerRadian,
            ulong seed)
        {
            root.transform.position = originRender;
            root.transform.rotation = rotation;
            root.SetActive(true);

            if (tileCameraObject != null && !tileCameraObject.activeSelf)
            {
                tileCameraObject.SetActive(true);
            }

            surfaceCamera.enabled = true;

            grid = new SurfaceFeatureGrid(local, unitsPerRadian, seed);
            built = false;
            patchX = long.MinValue;
            patchZ = long.MinValue;

            for (int i = 0; i < patchMeshes.Length; i++)
            {
                patchMeshes[i].Clear();
            }
        }

        public void Hide()
        {
            if (surfaceCamera != null)
            {
                surfaceCamera.enabled = false;
            }

            if (root != null)
            {
                root.SetActive(false);
            }

            built = false;
        }

        /// <summary>
        /// Follows the craft: the tile camera moves over the tiles, which never move. The local
        /// position is the craft in the surface frame, where +X is east, +Y is up and +Z is south.
        ///
        /// <para>
        /// The tile camera is not reoriented with the main camera. Its up is always Unity world up,
        /// and its forward is its own local forward, so it never rolls.
        /// </para>
        /// </summary>
        public void Update(Vector3 cameraPosition, Quaternion cameraRotation, Vector3 localPosition)
        {
            if (root == null || !root.activeSelf)
            {
                return;
            }

            if (surfaceCamera != null)
            {
                surfaceCamera.transform.SetPositionAndRotation(cameraPosition, cameraRotation);

                if (ownsCamera && rigCamera != null)
                {
                    surfaceCamera.fieldOfView = rigCamera.fieldOfView;
                }
            }

            double planeX = localPosition.x;
            double planeY = -localPosition.z;

            long nextX = SurfaceFeatureGrid.PatchIndexAt(planeX);
            long nextZ = SurfaceFeatureGrid.PatchIndexAt(planeY);

            if (built && nextX == patchX && nextZ == patchZ)
            {
                return;
            }

            patchX = nextX;
            patchZ = nextZ;
            built = true;
            RebuildWindow();
        }

        public void Dispose()
        {
            if (rigCamera != null)
            {
                rigCamera.cullingMask = savedMask;
            }

            // The scene camera stays in the scene: only its draw is turned off.
            if (!ownsCamera && surfaceCamera != null)
            {
                surfaceCamera.enabled = false;
            }

            for (int i = 0; i < patchMeshes.Length; i++)
            {
                if (patchMeshes[i] != null)
                {
                    Object.Destroy(patchMeshes[i]);
                }
            }

            if (material != null)
            {
                Object.Destroy(material);
            }

            if (root != null)
            {
                Object.Destroy(root);
            }
        }

        /// <summary>The scene's tile camera, or null when the scene has none.</summary>
        public static Camera FindTileCamera()
        {
            Camera[] cameras = Object.FindObjectsByType<Camera>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);

            for (int i = 0; i < cameras.Length; i++)
            {
                if (cameras[i] != null && cameras[i].name == TileCameraName)
                {
                    return cameras[i];
                }
            }

            return null;
        }

        /// <summary>Rebuilds all 9 patches of the window around the craft's patch.</summary>
        private void RebuildWindow()
        {
            int side = SolarSystemConstants.SurfaceWindowPatches;
            int half = side / 2;
            int slot = 0;

            for (int dz = -half; dz <= half && slot < patchMeshes.Length; dz++)
            {
                for (int dx = -half; dx <= half && slot < patchMeshes.Length; dx++)
                {
                    BuildPatch(slot, patchX + dx, patchZ + dz);
                    slot++;
                }
            }
        }

        /// <summary>Fills one patch mesh with the features of its cells, in plane coordinates.</summary>
        private void BuildPatch(int slot, long patchXIndex, long patchZIndex)
        {
            var vertices = new List<Vector3>(256);
            var normals = new List<Vector3>(256);
            var triangles = new List<int>(384);

            int cells = SurfaceFeatureGrid.CellsPerPatch;
            long firstX = patchXIndex * cells;
            long firstZ = patchZIndex * cells;

            for (int cz = 0; cz < cells; cz++)
            {
                for (int cx = 0; cx < cells; cx++)
                {
                    SurfaceFeature feature;
                    if (grid != null && grid.TryFeatureFor(firstX + cx, firstZ + cz, out feature))
                    {
                        AddShape(vertices, normals, triangles, feature);
                    }
                }
            }

            Mesh mesh = patchMeshes[slot];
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
