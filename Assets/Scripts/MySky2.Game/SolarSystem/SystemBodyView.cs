using System.Collections.Generic;
using MySky2.Core.Coordinates;
using MySky2.Core.Galaxy;
using MySky2.Core.Systems;
using MySky2.Game.Starfield;
using UnityEngine;
using UnityEngine.Rendering;

namespace MySky2.Game.SolarSystem
{
    /// <summary>
    /// The bodies the system visit draws (spec §9.1, §9.3): the star itself, the galaxy-space proxy
    /// that replaces its VFX point before entry, and the 3–5 static wireframe planets.
    ///
    /// <para>
    /// The star and the proxy share Unity's built-in sphere mesh and one material, so they are
    /// guaranteed to be the same body at the same radius — the proxy is 3.5 galaxy units, which is
    /// exactly the system star's 3,500 units at 1,000:1. That is what makes the proxy → system
    /// handoff and the exit back to the proxy size-continuous.
    /// </para>
    ///
    /// <para>
    /// The planets share one unit-radius wire globe mesh and get one material each, because their
    /// colour is the planet index (spec §6.3). They are built only when a visit actually starts, not
    /// in the galaxy: the layout is a pure function of the star, but nothing outside a system needs
    /// its planets.
    /// </para>
    ///
    /// <para>
    /// The objects are created at runtime under one root rather than authored in the scene: there is
    /// nothing per-star to author, the meshes are Unity's built-in sphere and one line globe, and one
    /// root is trivial to hide.
    /// </para>
    /// </summary>
    public sealed class SystemBodyView : System.IDisposable
    {
        private const string ShaderName = "MySky2/VectorUnlit";

        /// <summary>
        /// Unity's built-in sphere, one unit across. The procedural geosphere this used to draw had no
        /// triangles, so for now the star is the built-in mesh and only its colour is ours.
        /// </summary>
        private const string SphereMeshName = "Sphere.fbx";

        /// <summary>Radius of the built-in sphere: Unity's own mesh is 1 unit across, not 1 unit in radius.</summary>
        private const float SphereMeshRadius = 0.5f;

        private static readonly int BaseColourId = Shader.PropertyToID("_BaseColor");

        private readonly GameObject root;
        private readonly Mesh mesh;
        private readonly Material material;
        private readonly MeshRenderer starRenderer;
        private readonly MeshRenderer proxyRenderer;

        private readonly List<MeshRenderer> planetRenderers = new List<MeshRenderer>();
        private readonly List<Material> planetMaterials = new List<Material>();
        private Mesh wireGlobe;

        public SystemBodyView(SpectralClass spectral)
        {
            root = new GameObject("SolarSystemRoot");

            Shader shader = Shader.Find(ShaderName);
            if (shader == null)
            {
                Debug.LogError(
                    "[SystemBodyView] Shader '" + ShaderName + "' was not found; the star cannot be drawn.",
                    root);
            }

            mesh = Resources.GetBuiltinResource<Mesh>(SphereMeshName);
            if (mesh == null)
            {
                Debug.LogError(
                    "[SystemBodyView] Built-in mesh '" + SphereMeshName + "' was not found; the star cannot be drawn.",
                    root);
            }

            if (shader != null)
            {
                material = new Material(shader)
                {
                    name = "MySky2 Vector (runtime)",
                    hideFlags = HideFlags.DontSave,
                };

                // The built-in sphere carries no per-face vertex colours, so the spectral colour is the
                // material's now; the shader multiplies it with the (white) vertex colour.
                if (material.HasProperty(BaseColourId))
                {
                    material.SetColor(BaseColourId, SpectralPalette.Linear(spectral));
                }
            }

            starRenderer = CreateBody("System Star", mesh, material);
            proxyRenderer = CreateBody("Star Proxy", mesh, material);

            SetStarVisible(false);
            SetProxyVisible(false);
        }

        /// <summary>
        /// True when the star can be drawn: the shader was found and so was the built-in sphere. The
        /// controller should not expect a visible body otherwise.
        /// </summary>
        public bool IsRenderable { get { return material != null && mesh != null; } }

        /// <summary>
        /// Places the system star. Both arguments are render space: <paramref name="renderPosition"/> is
        /// camera-relative, and <paramref name="radius"/> is in galaxy units like every other render
        /// coordinate — 3.5 for the 3,500-unit star, not 3,500.
        /// </summary>
        public void PlaceStar(Vector3 renderPosition, float radius)
        {
            Place(starRenderer, renderPosition, radius / SphereMeshRadius);
        }

        /// <summary>
        /// Places the galaxy-space proxy at the nearest star's render position. The radius is render
        /// space too: the same 3.5 units, which is what makes the proxy and the star continuous.
        /// </summary>
        public void PlaceProxy(Vector3 renderPosition, float radius)
        {
            Place(proxyRenderer, renderPosition, radius / SphereMeshRadius);
        }

        /// <summary>
        /// Builds the planets of the visited system, once, on the actual entry. Each is a line globe
        /// of the layout's radius and colour; the positions are static, so there is nothing to update
        /// per frame — the layout has no orbital motion (spec §6.3).
        ///
        /// <para>
        /// Both arguments are render space again: <paramref name="toRenderSpace"/> takes an absolute
        /// galaxy point and returns the camera-relative float space the bodies are drawn in, and the
        /// radii convert from system units at 1,000:1, so a 3,000-unit planet is 3 render units.
        /// </para>
        /// </summary>
        public void CreatePlanets(SolarSystemLayout layout, System.Func<Vec3d, Vector3> toRenderSpace)
        {
            ClearPlanets();

            if (layout == null || toRenderSpace == null || material == null)
            {
                return;
            }

            if (wireGlobe == null)
            {
                wireGlobe = VectorMeshFactory.WireGlobe(
                    SolarSystemConstants.PlanetMeridians,
                    SolarSystemConstants.PlanetParallels);
            }

            for (int i = 0; i < layout.Planets.Count; i++)
            {
                SolarPlanet planet = layout.Planets[i];

                // One material per planet: the colour is the planet index, and a line mesh with no
                // vertex colours reads the material's _BaseColor alone.
                var planetMaterial = new Material(material.shader)
                {
                    name = "MySky2 Planet " + planet.Index + " (runtime)",
                    hideFlags = HideFlags.DontSave,
                };

                if (planetMaterial.HasProperty(BaseColourId))
                {
                    planetMaterial.SetColor(BaseColourId, PlanetPalette.Linear(planet.Index));
                }

                MeshRenderer renderer = CreateBody("Planet " + planet.Index, wireGlobe, planetMaterial);
                Place(
                    renderer,
                    toRenderSpace(planet.Position),
                    (float)(planet.Radius * SolarSystemConstants.GalaxyUnitsPerSystemUnit));

                planetRenderers.Add(renderer);
                planetMaterials.Add(planetMaterial);
            }
        }

        public void SetStarVisible(bool visible)
        {
            if (starRenderer != null)
            {
                starRenderer.enabled = visible;
            }
        }

        public void SetProxyVisible(bool visible)
        {
            if (proxyRenderer != null)
            {
                proxyRenderer.enabled = visible;
            }
        }

        /// <summary>Hides or shows the planets; the exit hides them, the entry builds them.</summary>
        public void SetPlanetsVisible(bool visible)
        {
            for (int i = 0; i < planetRenderers.Count; i++)
            {
                if (planetRenderers[i] != null)
                {
                    planetRenderers[i].enabled = visible;
                }
            }
        }

        public void Dispose()
        {
            ClearPlanets();

            if (root != null)
            {
                Object.Destroy(root);
            }

            if (wireGlobe != null)
            {
                Object.Destroy(wireGlobe);
            }

            // Unity's sphere is a built-in asset shared with everything else in the project, so it is
            // not ours to destroy; only the material this view created is.
            if (material != null)
            {
                Object.Destroy(material);
            }
        }

        private static void Place(MeshRenderer renderer, Vector3 position, float scale)
        {
            if (renderer == null)
            {
                return;
            }

            Transform transform = renderer.transform;
            transform.position = position;

            // The caller's scale is render space; the built-in sphere is 1 unit across, so a radius of
            // 3.5 galaxy units is a scale of 7, while the unit wire globe needs the radius itself.
            transform.localScale = Vector3.one * scale;
        }

        /// <summary>Destroys the planet bodies and their materials; the globe mesh outlives them.</summary>
        private void ClearPlanets()
        {
            for (int i = 0; i < planetRenderers.Count; i++)
            {
                if (planetRenderers[i] != null)
                {
                    Object.Destroy(planetRenderers[i].gameObject);
                }
            }

            for (int i = 0; i < planetMaterials.Count; i++)
            {
                if (planetMaterials[i] != null)
                {
                    Object.Destroy(planetMaterials[i]);
                }
            }

            planetRenderers.Clear();
            planetMaterials.Clear();
        }

        private MeshRenderer CreateBody(string name, Mesh bodyMesh, Material bodyMaterial)
        {
            var body = new GameObject(name);
            body.transform.SetParent(root.transform, false);
            body.transform.localRotation = Quaternion.identity;

            body.AddComponent<MeshFilter>().sharedMesh = bodyMesh;

            MeshRenderer renderer = body.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = bodyMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return renderer;
        }
    }
}
