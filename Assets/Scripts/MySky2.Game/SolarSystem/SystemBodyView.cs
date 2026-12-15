using System.Collections.Generic;
using MySky2.Core.Coordinates;
using MySky2.Core.Galaxy;
using MySky2.Core.Geography;
using MySky2.Core.Systems;
using MySky2.Game.Starfield;
using UnityEngine;
using UnityEngine.Rendering;

namespace MySky2.Game.SolarSystem
{
    /// <summary>
    /// The bodies the system visit draws (spec §9.1, §9.3): the star itself, the galaxy-space proxy
    /// that replaces its VFX point before entry, and the 3–5 planets with their moons (spec §6.3,
    /// §6.4).
    ///
    /// <para>
    /// The star and the proxy share Unity's built-in sphere mesh and one material, so they are
    /// guaranteed to be the same body at the same radius — the proxy is 3.5 galaxy units, which is
    /// exactly the system star's 3,500 units at 1,000:1. That is what makes the proxy → system
    /// handoff and the exit back to the proxy size-continuous.
    /// </para>
    ///
    /// <para>
    /// The planets and their moons share Unity's built-in sphere mesh and get one material each,
    /// because their colour is the planet index (spec §6.3). Their moons reuse the parent planet's
    /// material. Every body is a direct child of the root: no body is parented to another body, so no
    /// transform scale can stack, and the distance scale only ever changes a body's own local scale.
    /// </para>
    /// </summary>
    public sealed class SystemBodyView : System.IDisposable
    {
        private const string ShaderName = "MySky2/VectorUnlit";

        /// <summary>Simplified solid material for the planets and their moons: two colours, lit and unlit by the star.</summary>
        private const string BodyShaderName = "MySky2/BodySolid";

        /// <summary>
        /// Unity's built-in sphere, one unit across. The procedural geosphere this used to draw had no
        /// triangles, so for now the star is the built-in mesh and only its colour is ours.
        /// </summary>
        private const string SphereMeshName = "Sphere.fbx";

        /// <summary>Radius of the built-in sphere: Unity's own mesh is 1 unit across, not 1 unit in radius.</summary>
        private const float SphereMeshRadius = 0.5f;

        /// <summary>Radius of the geosphere that carries a planet's land and sea: a unit sphere.</summary>
        private const float GeosphereMeshRadius = 1f;

        /// <summary>Brightness of the unlit side, as a fraction of the lit colour.</summary>
        private const float UnlitShade = 0.25f;

        private static readonly int BaseColourId = Shader.PropertyToID("_BaseColor");

        private static readonly int LitColourId = Shader.PropertyToID("_LitColor");

        private static readonly int UnlitColourId = Shader.PropertyToID("_UnlitColor");

        private static readonly int StarPositionId = Shader.PropertyToID("_StarPosition");

        private readonly GameObject root;
        private readonly Mesh mesh;
        private readonly Material material;
        private readonly Shader bodyShader;

        /// <summary>
        /// Converts an absolute galaxy point to the render space the bodies are drawn in. Kept so
        /// <see cref="PlaceBodies"/> can re-derive every position when the render origin or scale
        /// changes, which is what a landing does.
        /// </summary>
        private System.Func<Vec3d, Vector3> toRenderSpace;

        /// <summary>
        /// Render units per system unit: 0.001 (galaxy units) in the system space, 1 on the
        /// surface. Every drawn radius is this times the body's true radius.
        /// </summary>
        private double renderUnitsPerSystemUnit = SolarSystemConstants.GalaxyUnitsPerSystemUnit;
        private readonly MeshRenderer starRenderer;
        private readonly MeshRenderer proxyRenderer;

        /// <summary>One entry per planet, in layout order; index is the planet index.</summary>
        private readonly List<Body> planets = new List<Body>();

        /// <summary>Every moon of every planet; <see cref="Body.PlanetIndex"/> points into the planets.</summary>
        private readonly List<Body> moons = new List<Body>();

        /// <summary>The material a moon reuses: the planet's solid colour, or its land colour.</summary>
        private readonly List<Material> planetMaterials = new List<Material>();

        /// <summary>The sea material of each Earth-like planet; kept for disposal only.</summary>
        private readonly List<Material> extraMaterials = new List<Material>();

        /// <summary>One drawn body: where it sits, how big it truly is, and its last drawn scale.</summary>
        private sealed class Body
        {
            public MeshRenderer Renderer;

            public MeshFilter Filter;

            /// <summary>Runtime mesh of an Earth-like planet's entry level; null for a barren body.</summary>
            public Mesh SurfaceMesh;

            /// <summary>Runtime mesh of the finer coastal level; built once, on approach.</summary>
            public Mesh CloseMesh;

            /// <summary>True once the close mesh has been attempted, so a failure is not retried every frame.</summary>
            public bool CloseMeshTried;

            public PlanetGeography Geography;

            public int CloseLevel;

            public PlanetSurface Surface;

            /// <summary>Radius of this body's current mesh: 0.5 for the built-in sphere, 1 for the geosphere.</summary>
            public float MeshRadius = SphereMeshRadius;

            /// <summary>Render space, and fixed for the visit: the orbit point of a planet.</summary>
            public Vector3 Position;

            /// <summary>System units from the planet's centre. Moons only; zero for a planet.</summary>
            public Vec3d SystemOffset;

            /// <summary>System units from the star: the body's place, in the units the layout uses.</summary>
            public Vec3d SystemPosition;

            /// <summary>System units. The body's true radius, which the drawn size is derived from.</summary>
            public double SystemRadius;

            /// <summary>Render units. True radius of the body; the built-in sphere is half a unit across.</summary>
            public float TrueRadius;

            /// <summary>Last distance-scale factor applied; 1 until the first placement.</summary>
            public float Scale = 1f;

            /// <summary>Distance-scale rule for this body: where true size ends, and its far floor.</summary>
            public double NearRadii = SolarSystemConstants.BodyNearRadii;

            public double FarScale = SolarSystemConstants.BodyFarVisualScale;

            /// <summary>Speed-limit rule for this body: where the brake starts, and the orbit band.</summary>
            public double BrakeRadii = SolarSystemConstants.BodyBrakeRadii;

            public double OrbitRadii = SolarSystemConstants.BodyOrbitRadii;

            /// <summary>Index into <see cref="planets"/> for a moon; -1 for a planet.</summary>
            public int PlanetIndex = -1;

            public Body(MeshRenderer renderer, Vector3 position, float trueRadius, int planetIndex)
            {
                Renderer = renderer;
                Position = position;
                TrueRadius = trueRadius;
                PlanetIndex = planetIndex;
            }
        }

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

            Shader bodyShader = Shader.Find(BodyShaderName);
            if (bodyShader == null)
            {
                Debug.LogError(
                    "[SystemBodyView] Shader '" + BodyShaderName + "' was not found; the planets cannot be drawn.",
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

            this.bodyShader = bodyShader;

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
        /// Builds the planets and their moons of the visited system, once, on the actual entry. A
        /// barren planet is one solid two-tone sphere; an Earth-like planet is a geosphere whose land
        /// and sea come from <see cref="PlanetGeography"/>, built from the planet's own seed. The
        /// positions are the static orrery's, so only the drawn scale and a moon's drawn offset change
        /// per frame — see <see cref="PlaceBodies"/>.
        ///
        /// <para>
        /// Both space arguments are render space again: <paramref name="toRenderSpace"/> takes an
        /// absolute galaxy point and returns the camera-relative float space the bodies are drawn in,
        /// and the radii convert from system units at 1,000:1, so a 3,000-unit planet is 3 render units.
        /// </para>
        /// </summary>
        public void CreateBodies(
            SolarSystemLayout layout,
            System.Func<Vec3d, Vector3> toRenderSpace,
            PlanetGeographyOptions options)
        {
            ClearBodies();

            if (layout == null || toRenderSpace == null || material == null || bodyShader == null)
            {
                return;
            }

            this.toRenderSpace = toRenderSpace;

            if (options == null)
            {
                options = new PlanetGeographyOptions();
            }

            float unitsPerSystemUnit = (float)SolarSystemConstants.GalaxyUnitsPerSystemUnit;

            for (int i = 0; i < layout.Planets.Count; i++)
            {
                SolarPlanet planet = layout.Planets[i];

                Mesh bodyMesh = mesh;
                float meshRadius = SphereMeshRadius;
                PlanetSurfaceMesh surface = null;
                PlanetSurface surfaceType = planet.Surface;
                PlanetGeography geography = null;

                Material planetMaterial;
                Material seaMaterial = null;

                if (surfaceType == PlanetSurface.EarthLike)
                {
                    // The planet's identity seed, never a value invented here: the same star always
                    // shows the same coast, and the surface rule cannot move it.
                    geography = PlanetGeography.Create(options.ToSettings(planet.GeographySeed));

                    surface = PlanetSurfaceMeshBuilder.Build(geography, options.EntryLevel);
                    bodyMesh = PlanetMeshFactory.Create(
                        surface,
                        "MySky2 Planet " + planet.Index + " Surface (runtime)");

                    if (bodyMesh != null)
                    {
                        meshRadius = GeosphereMeshRadius;
                    }
                    else
                    {
                        bodyMesh = mesh;
                        surfaceType = PlanetSurface.Barren;
                        geography = null;
                    }

                    planetMaterial = CreateSurfaceMaterial(
                        "MySky2 Planet " + planet.Index + " Land (runtime)",
                        PlanetPalette.EarthLandLinear(planet.Index));

                    seaMaterial = CreateSurfaceMaterial(
                        "MySky2 Planet " + planet.Index + " Sea (runtime)",
                        PlanetPalette.EarthSeaLinear(planet.Index));
                }
                else
                {
                    planetMaterial = CreateSurfaceMaterial(
                        "MySky2 Planet " + planet.Index + " (runtime)",
                        PlanetPalette.Linear(planet.Index));
                }

                MeshRenderer renderer = CreateBody("Planet " + planet.Index, bodyMesh, planetMaterial);

                if (seaMaterial != null)
                {
                    renderer.sharedMaterials = new[] { planetMaterial, seaMaterial };
                    extraMaterials.Add(seaMaterial);
                }

                var body = new Body(
                    renderer,
                    toRenderSpace(planet.Position),
                    (float)(planet.Radius * unitsPerSystemUnit),
                    -1)
                {
                    Filter = renderer.GetComponent<MeshFilter>(),
                    SurfaceMesh = surfaceType == PlanetSurface.EarthLike ? bodyMesh : null,
                    CloseLevel = options.CloseLevel,
                    MeshRadius = meshRadius,
                    Surface = surfaceType,
                    Geography = geography,
                    SystemPosition = planet.Position,
                    SystemRadius = planet.Radius,
                };

                Place(body, body.Position);

                planets.Add(body);
                planetMaterials.Add(planetMaterial);
            }

            // Moons after the planets, so a moon can point at its planet's entry and material.
            for (int i = 0; i < planets.Count; i++)
            {
                IReadOnlyList<SolarMoon> planetMoons = layout.Planets[i].Moons;

                for (int m = 0; m < planetMoons.Count; m++)
                {
                    SolarMoon moon = planetMoons[m];

                    MeshRenderer renderer = CreateBody(
                        "Planet " + i + " Moon " + moon.Index,
                        mesh,
                        planetMaterials[i]);

                    var body = new Body(
                        renderer,
                        planets[i].Position,
                        (float)(moon.Radius * unitsPerSystemUnit),
                        i)
                    {
                        // A moon stays small until the craft is near the moon itself.
                        NearRadii = SolarSystemConstants.MoonNearRadii,
                        FarScale = SolarSystemConstants.MoonFarVisualScale,
                        BrakeRadii = SolarSystemConstants.MoonBrakeRadii,
                        OrbitRadii = SolarSystemConstants.MoonOrbitRadii,
                        SystemPosition = planets[i].SystemPosition,
                        SystemOffset = moon.Offset,
                        SystemRadius = moon.Radius,
                    };

                    Place(body, body.Position);
                    moons.Add(body);
                }
            }
        }

        /// <summary>
        /// Speed fraction the nearest body allows this frame, in <c>[0, 1]</c>; 1 when no body limits
        /// the craft. Set by <see cref="PlaceBodies"/>.
        /// </summary>
        public double SpeedFraction { get; private set; } = 1.0;

        /// <summary>
        /// Draws the distance scale (spec §6.5) once per frame, after the camera has moved. A body's
        /// drawn radius is its true radius times <see cref="BodyVisualScale.Factor(System.Double,System.Double,System.Double,System.Double)"/>
        /// with that body's own rule, measured to that body: a moon uses the distance to the moon,
        /// never to its planet. A moon holds true size over a longer run and stops at half the
        /// planet's floor, so a moon is drawn at half its true fraction of the planet unless the craft
        /// is close to it.
        ///
        /// <para>
        /// A moon's offset is drawn at its planet's factor. The planet's factor can only shrink, never
        /// grow, so the moon keeps at least 4 x 0.4 = 1.6 planet radii of room and can never end up
        /// inside the planet. The moon's own factor then changes only its size, not its distance from
        /// the planet.
        /// </para>
        /// </summary>
        public void PlaceBodies(Vector3 cameraRenderPosition, Vector3 moveDirection)
        {
            // The star is the only light in the system; tell every body shader where it is.
            if (starRenderer != null)
            {
                Shader.SetGlobalVector(StarPositionId, starRenderer.transform.position);
            }

            double cap = 1.0;

            for (int i = 0; i < planets.Count; i++)
            {
                Body planet = planets[i];

                // Re-derived every frame: a landing changes the render origin and the render scale,
                // and that must move and resize the bodies without rebuilding any mesh.
                if (toRenderSpace != null)
                {
                    planet.Position = toRenderSpace(planet.SystemPosition);
                }

                planet.TrueRadius = (float)(planet.SystemRadius * renderUnitsPerSystemUnit);

                float distance = Vector3.Distance(cameraRenderPosition, planet.Position);

                RefineCoast(planet, distance);

                planet.Scale = ScaleFor(planet, distance);
                Place(planet, planet.Position);

                double planetCap = FractionFor(planet, distance, planet.Position, cameraRenderPosition, moveDirection);
                if (planetCap < cap)
                {
                    cap = planetCap;
                }
            }

            for (int m = 0; m < moons.Count; m++)
            {
                Body moon = moons[m];
                Body planet = planets[moon.PlanetIndex];

                Vec3d orbitPoint = planet.SystemPosition + moon.SystemOffset * planet.Scale;
                Vector3 position = toRenderSpace != null ? toRenderSpace(orbitPoint) : planet.Position;

                moon.Position = position;
                moon.TrueRadius = (float)(moon.SystemRadius * renderUnitsPerSystemUnit);

                float distance = Vector3.Distance(cameraRenderPosition, position);

                moon.Scale = ScaleFor(moon, distance);
                Place(moon, position);

                double moonCap = FractionFor(moon, distance, position, cameraRenderPosition, moveDirection);
                if (moonCap < cap)
                {
                    cap = moonCap;
                }
            }

            SpeedFraction = cap;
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

        /// <summary>
        /// Render units per system unit. The system space draws at galaxy units (0.001), the surface
        /// space at one surface unit per system unit (1). Every drawn radius follows on the next
        /// <see cref="PlaceBodies"/>, so nothing is rebuilt.
        /// </summary>
        public void SetUnitsPerSystemUnit(double unitsPerSystemUnit)
        {
            if (!(unitsPerSystemUnit > 0.0) || double.IsInfinity(unitsPerSystemUnit))
            {
                return;
            }

            renderUnitsPerSystemUnit = unitsPerSystemUnit;
        }

        /// <summary>The geography of one planet, or null for a barren body. The surface space samples it.</summary>
        public PlanetGeography GeographyOf(int planetIndex)
        {
            if (planetIndex < 0 || planetIndex >= planets.Count)
            {
                return null;
            }

            return planets[planetIndex].Geography;
        }

        /// <summary>Hides or shows the planets and their moons; the exit hides them, the entry builds them.</summary>
        public void SetBodiesVisible(bool visible)
        {
            for (int i = 0; i < planets.Count; i++)
            {
                if (planets[i].Renderer != null)
                {
                    planets[i].Renderer.enabled = visible;
                }
            }

            for (int i = 0; i < moons.Count; i++)
            {
                if (moons[i].Renderer != null)
                {
                    moons[i].Renderer.enabled = visible;
                }
            }
        }

        public void Dispose()
        {
            ClearBodies();

            if (root != null)
            {
                Object.Destroy(root);
            }

            // Unity's sphere is a built-in asset shared with everything else in the project, so it is
            // not ours to destroy; only the material this view created is.
            if (material != null)
            {
                Object.Destroy(material);
            }
        }

        private static float ScaleFor(Body body, float distance)
        {
            return (float)BodyVisualScale.Factor(
                body.TrueRadius, distance, body.NearRadii, body.FarScale);
        }

        /// <summary>
        /// The speed fraction one body sets (spec §8.1), or 1 when it sets none. A body only slows
        /// the craft when the craft's move direction points at it or across it: a craft that flies
        /// away keeps the wheel's speed, so the orbit band is never a trap.
        /// </summary>
        private static double FractionFor(
            Body body,
            float distance,
            Vector3 position,
            Vector3 cameraRenderPosition,
            Vector3 moveDirection)
        {
            if (Vector3.Dot(moveDirection, position - cameraRenderPosition) < 0f)
            {
                return 1.0;
            }

            return BodySpeedLimit.Fraction(
                distance,
                body.TrueRadius,
                body.BrakeRadii,
                body.OrbitRadii);
        }

        /// <summary>Puts a body at a render position and draws it at its true radius times its factor.</summary>
        private static void Place(Body body, Vector3 position)
        {
            if (body.Renderer == null)
            {
                return;
            }

            Transform transform = body.Renderer.transform;
            transform.position = position;

            // The mesh radius is 0.5 for the built-in sphere and 1 for the geosphere; scale by the
            // true radius times the distance factor, divided by that radius.
            float meshRadius = body.MeshRadius > 0f ? body.MeshRadius : SphereMeshRadius;
            transform.localScale = Vector3.one * (body.TrueRadius * body.Scale / meshRadius);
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

        /// <summary>
        /// Builds the finer coast mesh once, when the craft first comes inside the close radius
        /// (spec: planet-geography-spec.md §6). It re-samples the same geography at its own vertices,
        /// so the coast moves toward the true line instead of being a smoothed copy.
        /// </summary>
        private static void RefineCoast(Body planet, float distance)
        {
            if (planet.Surface != PlanetSurface.EarthLike || planet.CloseMeshTried ||
                planet.Geography == null || planet.Filter == null)
            {
                return;
            }

            if (!(distance < planet.TrueRadius * SolarSystemConstants.PlanetCloseMeshRadii))
            {
                return;
            }

            planet.CloseMeshTried = true;

            PlanetSurfaceMesh surface = PlanetSurfaceMeshBuilder.Build(planet.Geography, planet.CloseLevel);
            Mesh closeMesh = PlanetMeshFactory.Create(
                surface,
                "MySky2 Planet Coast (runtime)");

            if (closeMesh == null)
            {
                return;
            }

            planet.CloseMesh = closeMesh;
            planet.Filter.sharedMesh = closeMesh;
            planet.MeshRadius = GeosphereMeshRadius;
        }

        /// <summary>A two-tone material from the body shader: the star lights the lit side.</summary>
        private Material CreateSurfaceMaterial(string name, Color lit)
        {
            var surfaceMaterial = new Material(bodyShader)
            {
                name = name,
                hideFlags = HideFlags.DontSave,
            };

            if (surfaceMaterial.HasProperty(LitColourId))
            {
                surfaceMaterial.SetColor(LitColourId, lit);
            }

            if (surfaceMaterial.HasProperty(UnlitColourId))
            {
                surfaceMaterial.SetColor(UnlitColourId, lit * UnlitShade);
            }

            return surfaceMaterial;
        }

        /// <summary>Destroys the planet and moon bodies and their materials.</summary>
        private void ClearBodies()
        {
            for (int i = 0; i < planets.Count; i++)
            {
                if (planets[i].SurfaceMesh != null)
                {
                    Object.Destroy(planets[i].SurfaceMesh);
                }

                if (planets[i].CloseMesh != null)
                {
                    Object.Destroy(planets[i].CloseMesh);
                }

                if (planets[i].Renderer != null)
                {
                    Object.Destroy(planets[i].Renderer.gameObject);
                }
            }

            for (int i = 0; i < moons.Count; i++)
            {
                if (moons[i].Renderer != null)
                {
                    Object.Destroy(moons[i].Renderer.gameObject);
                }
            }

            for (int i = 0; i < planetMaterials.Count; i++)
            {
                if (planetMaterials[i] != null)
                {
                    Object.Destroy(planetMaterials[i]);
                }
            }

            for (int i = 0; i < extraMaterials.Count; i++)
            {
                if (extraMaterials[i] != null)
                {
                    Object.Destroy(extraMaterials[i]);
                }
            }

            planets.Clear();
            moons.Clear();
            planetMaterials.Clear();
            extraMaterials.Clear();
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
