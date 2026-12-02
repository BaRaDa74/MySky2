using System;
using System.Collections.Generic;
using MySky2.Core.Coordinates;
using MySky2.Core.Frames;
using MySky2.Core.Galaxy;
using MySky2.Core.Systems;
using MySky2.Game.Rig;
using UnityEngine;
using UnityEngine.VFX;

namespace MySky2.Game.Starfield
{
    /// <summary>
    /// Phase 1 starfield renderer (spec §7): every star the population gates have generated becomes a
    /// pixel on a camera-locked quad at 999 units, accumulated additively in a compute shader.
    ///
    /// <para>
    /// The layer exists so progressive generation can finally be seen. Stars arrive in order of
    /// importance and are brightest where they arrive first, so "bright stars from far away, dim ones
    /// only up close" is a property you can watch rather than a line in a test.
    /// </para>
    ///
    /// <para>
    /// Nothing here is ordered. Contributions are added into a fixed-point buffer, so any write order
    /// produces the same frame. Screen culling is a GPU comparison, not a CPU pass.
    /// </para>
    ///
    /// <para>
    /// This component sits on the Main Camera and takes its first child as the quad (decision D7). It
    /// positions, orients and scales that quad, and raises the far clip if it would cut the sky. The
    /// Layer's near-star buffer is filled and bound, but the VFX graph itself is authored separately
    /// (Phase 2, spec §9).
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class StarFieldRenderer : MonoBehaviour
    {
        private const string ClearKernelName = "Clear";
        private const string SplatKernelName = "Splat";
        private const string ResolveKernelName = "Resolve";
        private const string QuadShaderName = "MySky2/StarFieldQuad";

        /// <summary>The exposed GraphicsBuffer parameter on Assets/CloseStarsVFX.vfx. Case-sensitive.</summary>
        private const string NearStarProperty = "Closestars";

        /// <summary>
        /// Where empty near slots point. Slots past the live count are still sampled by the graph's fixed
        /// particle count, so they must not sit at the origin; 100,000 units away is sub-pixel for any
        /// sane particle size.
        /// </summary>
        private static readonly Vector3 EmptyNearPosition = new Vector3(0f, -100000f, 0f);

        /// <summary>
        /// <see cref="SkyStarRecord"/> is 8 floats: 32 bytes. Must stay equal to the HLSL <c>SkyStar</c>
        /// struct in StarField.compute and to Unity's computed element size, or every record after the
        /// first is misread.
        /// </summary>
        private const int StarStride = 32;

        /// <summary>
        /// <see cref="NearStarRecord"/> is exactly one <c>float4</c>: 16 bytes. The graph reads
        /// <c>Closestars</c> as <c>float4</c>, so this cannot be the 32-byte sky stride.
        /// </summary>
        private const int NearStarStride = 16;

        private const int InitialSkyCapacity = 16384;

        /// <summary>
        /// Floor for the near buffer, in records. The graph's Single Burst spawns a fixed 5000 particles
        /// and indexes the buffer by <c>particleId</c>, and that count is a literal inside the asset
        /// rather than an exposed property, so nothing here can read it. 8192 is the next power of two
        /// above 5000; if the burst count is raised in the graph, raise this with it or the graph reads
        /// past the end of the buffer.
        /// </summary>
        private const int MinimumNearCapacity = 8192;
        private const int ClearThreads = 64;
        private const int SplatThreads = 64;
        private const int ResolveThreads = 8;
        private const double FarClipMultiple = 1.01;

        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int NearStarPropertyId = Shader.PropertyToID(NearStarProperty);

        [Header("References")]
        [SerializeField] private GalaxyDebugDriver driver;
        [SerializeField] private ComputeShader starFieldCompute;
        [SerializeField] private VisualEffect nearStars;

        [Header("Quad")]
        [Tooltip(
            "Distance from the camera to the quad it is locked to, in galaxy units (spec §2.1). The quad " +
            "stands for infinity, so this only has to be far enough out to sit behind everything else; the " +
            "camera's far clip is raised to fit. Applied on the next frame, not only on enable.")]
        [SerializeField, Range(100f, 2000f)] private float quadDistance = 999f;

        [Tooltip(
            "Margin around the frustum so the quad's edge never becomes visible (1 = exact fit). The buffer " +
            "resolution does not change, so more overscan means each pixel covers more sky.")]
        [SerializeField, Range(1f, 1.2f)] private float frustumOverscan = 1.02f;

        [Header("Look")]
        [Tooltip(
            "Render target size as a fraction of the screen (0.1 … 1). Half resolution is the default: the " +
            "quad is point-sampled, so a sky star is a pixel either way and the buffer costs a quarter.")]
        [SerializeField, Range(0.1f, 1f)] private float bufferScale = 0.5f;

        [Tooltip(
            "Overall brightness multiplier, applied per star after its distance fade (spec §8.1). 2 is the " +
            "measured default: 12 clipped pixels of 635 lit, none pure white. 6 blew out half the sky.")]
        [SerializeField, Range(0f, 10f)] private float exposure = 2f;

        /// <summary>
        /// Distance at which a sky star reaches its full static radiance, in galaxy units (spec §8.1).
        ///
        /// <para>
        /// One sector, which is the near layer's inner boundary at <see cref="nearSectorRing"/> = 1: a star
        /// is handed to the particles at roughly this distance, so the pixel layer finishes its fade just
        /// as the particle layer takes over. The handoff itself is sector-based and therefore approximate;
        /// tune this together with <see cref="nearSectorRing"/> and the graph.
        /// </para>
        /// </summary>
        [Tooltip(
            "Distance at which a sky star reaches its full static radiance, in galaxy units (spec §8.1). " +
            "One sector, which is the near layer's inner boundary at nearSectorRing = 1: the pixel layer " +
            "finishes its fade as the particle layer takes over.")]
        [SerializeField, Range(0f, 5000f)] private float handoffDistance = CoordinateConstants.SectorSize;

        /// <summary>
        /// Lowest fade a drawn star may have, as a fraction of its static radiance (spec §8.1).
        ///
        /// <para>
        /// Without a floor the ramp is zero at the star's own gate ring, and because the gate opens a
        /// whole sector shell at once the faintest member of each shell sits almost exactly there: 48% of
        /// the sky accumulated nothing at rest. The floor keeps the ramp's shape and its ordering — a star
        /// still brightens towards the handoff, still in proportion to its own radiance — while making a
        /// star that passed the cull always visible. 0 is the old behaviour; 1 makes distance irrelevant.
        /// </para>
        /// </summary>
        [Tooltip(
            "Lowest fade a drawn star may have, as a fraction of its static radiance (spec §8.1). 0 restores " +
            "zero-at-the-ring, where a shell's faintest star accumulates nothing; 1 makes distance " +
            "irrelevant. 0.2 keeps the ramp's shape and ordering while every drawn star stays visible.")]
        [SerializeField, Range(0f, 1f)] private float fadeFloor = 0.2f;

        [Header("Near stars (Phase 2 handoff)")]
        [Tooltip(
            "Chebyshev sector radius handed to the near-star particles instead of the pixel layer " +
            "(spec §7.3). 1 is the player's sector plus its eight neighbours; raising it moves stars out of " +
            "the sky buffer and into Closestars.")]
        [SerializeField, Range(0, 5)] private int nearSectorRing = 1;

        private Camera rigCamera;
        private Transform quadTransform;
        private MeshRenderer quadRenderer;
        private Material quadMaterial;

        private RenderTexture target;
        private GraphicsBuffer accum;
        private GraphicsBuffer skyBuffer;
        private GraphicsBuffer nearBuffer;

        private int clearKernel;
        private int splatKernel;
        private int resolveKernel;
        private bool kernelsReady;

        private int bufferWidth;
        private int bufferHeight;

        // Last values the quad was fitted with, so moving quadDistance or frustumOverscan in the inspector
        // while playing takes effect on the next frame instead of waiting for a screen resize.
        private float placedQuadDistance = float.NaN;
        private float placedOverscan = float.NaN;

        private bool proxySuppressionValid;
        private StarId proxySuppressedStar;

        private readonly List<SkyStarRecord> sky = new List<SkyStarRecord>(InitialSkyCapacity);
        private readonly List<NearStarRecord> near = new List<NearStarRecord>(MinimumNearCapacity);
        private SkyStarRecord[] skyUpload;
        private NearStarRecord[] nearUpload;
        private int skyCapacity;
        private int nearCapacity;

        private bool ready;
        private bool nearPopulated;
        private int nearPropertyMissFrames;
        private CameraClearFlags originalClearFlags;
        private bool clearFlagsCaptured;

        // Retained mode: the near buffer frozen at the moment of entry and the VFX object snapped to
        // the camera so the frozen cloud has no parallax (spec §9.4).
        private bool backdropFrozen;
        private Vector3 vfxRestPosition;
        private bool vfxRestCaptured;

        /// <summary>
        /// Stars written to the near buffer on the last frame. The graph sees them through the buffer,
        /// not through this property; it exists for probes and for the HUD that D17 rules out for now.
        /// </summary>
        public int NearStarCount { get { return near.Count; } }

        /// <summary>Stars splatted on the last frame.</summary>
        public int SkyStarCount { get { return sky.Count; } }

        private void Awake()
        {
            ResolveReferences();
        }

        private void OnEnable()
        {
            ready = false;

            // Edit mode must not allocate GPU resources; Play mode re-runs this.
            if (!Application.isPlaying)
            {
                return;
            }

            if (!ResolveReferences())
            {
                enabled = false;
                return;
            }

            if (!CreateKernels())
            {
                enabled = false;
                return;
            }

            if (!EnsureResources())
            {
                enabled = false;
                return;
            }

            if (!clearFlagsCaptured)
            {
                originalClearFlags = rigCamera.clearFlags;
                clearFlagsCaptured = true;
            }

            ready = true;
        }

        private void LateUpdate()
        {
            if (!ready || driver == null)
            {
                return;
            }

            if (!EnsureResources())
            {
                Debug.LogError("[StarFieldRenderer] Starfield resources could not be created; disabling.", this);
                enabled = false;
                return;
            }

            bool galaxyFrame = driver.ActiveFrame == FrameKind.Galaxy;
            if (quadRenderer != null)
            {
                quadRenderer.enabled = galaxyFrame;
            }

            ApplyClearFlags(galaxyFrame);

            if (!galaxyFrame)
            {
                if (backdropFrozen)
                {
                    // Retained mode: leave the frozen buffer bound and untouched; the cloud is already
                    // a sphere around the camera, so following the camera removes all parallax.
                    SnapBackdropToCamera();
                    return;
                }

                // No visit: clear the handoff so the graph shows nothing rather than the last galaxy
                // frame's stars.
                if (nearPopulated)
                {
                    ZeroNearBuffer();
                    nearPopulated = false;
                }

                return;
            }

            BuildLists();
            EnsureStarBuffers();
            UploadStars();
            Dispatch();
            BindNearBuffer();
            nearPopulated = near.Count > 0;
        }

        private void OnDisable()
        {
            ready = false;

            if (quadRenderer != null)
            {
                quadRenderer.enabled = false;
            }

            ApplyClearFlags(false);
            ReleaseAll();
        }

        private void OnDestroy()
        {
            ReleaseAll();
        }

        /// <summary>
        /// Finds the camera, the driver, the shader and the quad. Failure is loud (D16): a black sky is
        /// also what an unwired component looks like, so it must never be the only symptom.
        /// </summary>
        private bool ResolveReferences()
        {
            if (rigCamera == null)
            {
                rigCamera = GetComponent<Camera>();
            }

            if (rigCamera == null)
            {
                rigCamera = Camera.main;
            }

            if (rigCamera == null)
            {
                Debug.LogError("[StarFieldRenderer] No camera on this object and no MainCamera in the scene.", this);
                return false;
            }

            if (driver == null)
            {
                driver = FindFirstObjectByType<GalaxyDebugDriver>();
            }

            if (driver == null)
            {
                Debug.LogError("[StarFieldRenderer] GalaxyDebugDriver not found; the star population is unavailable.", this);
                return false;
            }

            if (starFieldCompute == null)
            {
                Debug.LogError("[StarFieldRenderer] Compute shader is not assigned (StarField.compute).", this);
                return false;
            }

            if (!SystemInfo.supportsComputeShaders)
            {
                Debug.LogError("[StarFieldRenderer] This platform does not support compute shaders.", this);
                return false;
            }

            if (quadTransform == null)
            {
                if (rigCamera.transform.childCount == 0)
                {
                    Debug.LogError(
                        "[StarFieldRenderer] The camera has no child quad; expected the first child to be the starfield quad.",
                        this);
                    return false;
                }

                quadTransform = rigCamera.transform.GetChild(0);
                quadRenderer = quadTransform.GetComponent<MeshRenderer>();

                if (quadRenderer == null)
                {
                    Debug.LogError(
                        "[StarFieldRenderer] The camera's first child has no MeshRenderer; it cannot show the starfield.",
                        this);
                    return false;
                }
            }

            return true;
        }

        private bool CreateKernels()
        {
            if (kernelsReady)
            {
                return true;
            }

            try
            {
                clearKernel = starFieldCompute.FindKernel(ClearKernelName);
                splatKernel = starFieldCompute.FindKernel(SplatKernelName);
                resolveKernel = starFieldCompute.FindKernel(ResolveKernelName);
            }
            catch (Exception exception)
            {
                Debug.LogError(
                    "[StarFieldRenderer] StarField.compute is missing a kernel (Clear, Splat, Resolve): " +
                    exception.Message,
                    this);
                return false;
            }

            kernelsReady = true;
            return true;
        }

        /// <summary>
        /// Material and render target, created once and rebuilt only when the screen changes. Called every
        /// frame so a Game-view resize is handled without a separate watcher.
        /// </summary>
        private bool EnsureResources()
        {
            if (quadRenderer == null)
            {
                return false;
            }

            if (quadMaterial == null)
            {
                Shader shader = Shader.Find(QuadShaderName);
                if (shader == null)
                {
                    Debug.LogError("[StarFieldRenderer] Shader '" + QuadShaderName + "' was not found.", this);
                    return false;
                }

                quadMaterial = new Material(shader)
                {
                    name = "MySky2 StarField (runtime)",
                    hideFlags = HideFlags.DontSave,
                };

                // Runtime replacement only: the quad's serialized URP material is left on disk untouched.
                quadRenderer.sharedMaterial = quadMaterial;
            }

            float scale = Mathf.Clamp(bufferScale, 0.1f, 1f);
            int width = Mathf.Max(1, Mathf.RoundToInt(Screen.width * scale));
            int height = Mathf.Max(1, Mathf.RoundToInt(Screen.height * scale));

            if (target == null || width != bufferWidth || height != bufferHeight)
            {
                if (!CreateTarget(width, height))
                {
                    return false;
                }

                // Re-place on resize as well as on enable: the quad must cover the new aspect, and a
                // changed field of view has the same effect.
                PlaceQuad();
            }

            if (!Mathf.Approximately(quadDistance, placedQuadDistance) ||
                !Mathf.Approximately(frustumOverscan, placedOverscan))
            {
                PlaceQuad();
            }

            return true;
        }

        private bool CreateTarget(int width, int height)
        {
            ReleaseTarget();

            bufferWidth = width;
            bufferHeight = height;

            // ARGBHalf is the HDR half-float target: channels are irrelevant beyond the format, and it
            // is the one half-float RenderTextureFormat every supported platform exposes.
            target = new RenderTexture(width, height, 0, RenderTextureFormat.ARGBHalf)
            {
                name = "MySky2 StarField",
                enableRandomWrite = true,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                useMipMap = false,
                autoGenerateMips = false,
                hideFlags = HideFlags.DontSave,
            };

            if (!target.Create())
            {
                Debug.LogError(
                    "[StarFieldRenderer] Could not create the " + width + "x" + height + " starfield target.",
                    this);
                ReleaseTarget();
                return false;
            }

            accum = new GraphicsBuffer(GraphicsBuffer.Target.Structured, width * height * 3, sizeof(uint));
            quadMaterial.SetTexture(MainTexId, target);
            return true;
        }

        /// <summary>
        /// One-shot placement (D8). The quad is a child of the camera, so its rotation is exactly rigid:
        /// no parallax, no lag, no jitter. Overscan is applied to the height only and the width follows
        /// the aspect, so the image is never stretched.
        /// </summary>
        private void PlaceQuad()
        {
            if (quadTransform == null || rigCamera == null)
            {
                return;
            }

            float halfHeight = quadDistance * Mathf.Tan(rigCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float height = 2f * halfHeight * frustumOverscan;
            float width = height * rigCamera.aspect;

            quadTransform.localPosition = new Vector3(0f, 0f, quadDistance);

            // Identity, not a 180-degree turn. The built-in Quad's normal is -Z, so at +Z it already faces
            // a camera looking +Z. Turning it around looked plausible and still rendered (the shader is
            // Cull Off), but a 180-degree yaw mirrors the texture in X: the sky moved the wrong way
            // against mouse input while staying correctly lit. Measured and fixed 2026-11-30.
            quadTransform.localRotation = Quaternion.identity;
            quadTransform.localScale = new Vector3(width, height, 1f);

            if (rigCamera.farClipPlane < quadDistance * FarClipMultiple)
            {
                rigCamera.farClipPlane = (float)(quadDistance * FarClipMultiple);
            }

            placedQuadDistance = quadDistance;
            placedOverscan = frustumOverscan;
        }

        /// <summary>
        /// The skybox would paint over the starfield, so the layer replaces it while it is showing.
        ///
        /// <para>
        /// Measured, not guessed: URP draws the skybox after opaque geometry with <c>ZTest LEqual</c>, and
        /// the quad deliberately writes no depth (it is at 999 units but stands for infinity, so writing
        /// depth at 999 would occlude the near-star particles beyond it). The depth buffer therefore stays
        /// at far, the skybox test passes, and the skybox covers the whole screen — the starfield rendered
        /// into the texture and never reached the camera. With a solid clear the same frame shows 2,543
        /// lit pixels and the skybox pixels are gone.
        /// </para>
        ///
        /// <para>
        /// The original clear flags are restored when the layer is hidden or the component is disabled, so
        /// StarSystem and Planet keep whatever background they were authored with.
        /// </para>
        /// </summary>
        private void ApplyClearFlags(bool starFieldVisible)
        {
            if (rigCamera == null || !clearFlagsCaptured)
            {
                return;
            }

            CameraClearFlags wanted = starFieldVisible ? CameraClearFlags.SolidColor : originalClearFlags;
            if (rigCamera.clearFlags != wanted)
            {
                rigCamera.clearFlags = wanted;
            }
        }

        /// <summary>
        /// Partitions the visible population by Chebyshev sector ring (spec §7.3). One pass, no
        /// allocation, ~10.5k stars.
        /// </summary>
        private void BuildLists()
        {
            sky.Clear();
            near.Clear();

            // Read the visit's proxy once per frame rather than per star.
            proxySuppressionValid = false;
            SystemEntryController visit = driver.Entry;
            if (visit != null && visit.ProxyVisible)
            {
                proxySuppressedStar = visit.ProxyStar;
                proxySuppressionValid = true;
            }

            GalaxyPosition player = driver.Position;
            SectorCoord playerSector = player.Sector;
            IReadOnlyList<StarData> visible = driver.Streamer.Stars.Visible;

            for (int i = 0; i < visible.Count; i++)
            {
                StarData star = visible[i];
                GalaxyPosition position = star.Position;
                Vector3 renderPosition = driver.ToRenderSpace(position.ToAbsoluteUnits());

                if (star.Id.Cell.Sector.ChebyshevDistanceTo(playerSector) <= nearSectorRing)
                {
                    // The filled proxy cannot hide the VFX point by depth (the graph's output is
                    // additive and does not depth-test), so the point is simply not emitted while the
                    // proxy covers it (spec §9.3).
                    if (proxySuppressionValid && star.Id == proxySuppressedStar)
                    {
                        continue;
                    }

                    // One float4: where the star is, and where its colour sits in the graph's gradient.
                    // Brightness and colour belong to the graph now (spec §6.2).
                    near.Add(new NearStarRecord(renderPosition, SpectralPalette.Ramp(star.Spectral)));
                }
                else
                {
                    Color linear = SpectralPalette.Linear(star.Spectral);
                    Vector3 colour = new Vector3(linear.r, linear.g, linear.b);

                    // The gate that decides when this star exists also decides where it starts to be
                    // visible: the ring boundary, in units, is where it contributes nothing, and it
                    // lerps to its static radiance as the player closes (spec §8.1).
                    float spawnDistance =
                        StarProgression.GenerationRingFor(star.Importance) * CoordinateConstants.SectorSize;

                    sky.Add(new SkyStarRecord(renderPosition, (float)star.Importance, colour, spawnDistance));
                }
            }
        }

        private void EnsureStarBuffers()
        {
            if (skyBuffer == null || sky.Count > skyCapacity)
            {
                int wanted = Mathf.Max(InitialSkyCapacity, Mathf.NextPowerOfTwo(Mathf.Max(1, sky.Count)));
                ReleaseBuffer(ref skyBuffer);
                skyCapacity = wanted;
                skyBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, skyCapacity, StarStride);
                skyUpload = new SkyStarRecord[skyCapacity];
            }

            int wantedNear = Mathf.Max(MinimumNearCapacity, Mathf.NextPowerOfTwo(Mathf.Max(1, near.Count)));
            if (nearBuffer == null || wantedNear > nearCapacity)
            {
                ReleaseBuffer(ref nearBuffer);
                nearCapacity = wantedNear;
                nearBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, nearCapacity, NearStarStride);
                nearUpload = new NearStarRecord[nearCapacity];
            }
        }

        private void UploadStars()
        {
            if (sky.Count > 0 && skyBuffer != null && skyUpload != null)
            {
                sky.CopyTo(skyUpload);
                skyBuffer.SetData(skyUpload, 0, 0, sky.Count);
            }

            if (nearBuffer == null || nearUpload == null)
            {
                return;
            }

            near.CopyTo(nearUpload);

            // The graph spawns a fixed number of particles and samples by particleId, so it reads slots
            // past the live star count. Those slots point far away instead of at the origin: a slot left
            // at zero would put a particle on top of the camera, which is exactly where the player is.
            NearStarRecord empty = new NearStarRecord(EmptyNearPosition, 0f);
            for (int i = near.Count; i < nearUpload.Length; i++)
            {
                nearUpload[i] = empty;
            }

            nearBuffer.SetData(nearUpload, 0, 0, nearUpload.Length);
        }

        private void Dispatch()
        {
            Transform cameraTransform = rigCamera.transform;

            starFieldCompute.SetInt("_StarCount", sky.Count);
            starFieldCompute.SetVector("_CameraPosition", cameraTransform.position);
            starFieldCompute.SetVector("_CameraRight", cameraTransform.right);
            starFieldCompute.SetVector("_CameraUp", cameraTransform.up);
            starFieldCompute.SetVector("_CameraForward", cameraTransform.forward);
            starFieldCompute.SetFloat("_TanHalfFovY", Mathf.Tan(rigCamera.fieldOfView * 0.5f * Mathf.Deg2Rad));
            starFieldCompute.SetFloat("_Aspect", rigCamera.aspect);
            starFieldCompute.SetFloat("_HandoffDistance", handoffDistance);
            starFieldCompute.SetFloat("_FadeFloor", Mathf.Clamp01(fadeFloor));
            starFieldCompute.SetFloat("_Exposure", exposure);
            starFieldCompute.SetInts("_BufferSize", bufferWidth, bufferHeight);

            starFieldCompute.SetBuffer(clearKernel, "_Accum", accum);
            starFieldCompute.SetBuffer(resolveKernel, "_Accum", accum);
            starFieldCompute.SetTexture(resolveKernel, "_Target", target);

            int pixels = bufferWidth * bufferHeight;
            starFieldCompute.Dispatch(clearKernel, (pixels * 3 + ClearThreads - 1) / ClearThreads, 1, 1);

            if (sky.Count > 0)
            {
                starFieldCompute.SetBuffer(splatKernel, "_Stars", skyBuffer);
                starFieldCompute.SetBuffer(splatKernel, "_Accum", accum);
                starFieldCompute.Dispatch(splatKernel, (sky.Count + SplatThreads - 1) / SplatThreads, 1, 1);
            }

            starFieldCompute.Dispatch(
                resolveKernel,
                (bufferWidth + ResolveThreads - 1) / ResolveThreads,
                (bufferHeight + ResolveThreads - 1) / ResolveThreads,
                1);
        }

        private void BindNearBuffer()
        {
            if (nearStars == null || nearBuffer == null)
            {
                return;
            }

            // Guard rather than assume: the graph's parameter can be renamed while it is being authored,
            // and SetGraphicsBuffer on a missing property would log an error every frame.
            if (!nearStars.HasGraphicsBuffer(NearStarPropertyId))
            {
                // Not immediately: HasGraphicsBuffer can report false for the first frames while the
                // graph is still being initialised, and a false alarm here is worse than a late one.
                nearPropertyMissFrames++;
                if (nearPropertyMissFrames == 30)
                {
                    Debug.LogError(
                        "[StarFieldRenderer] '" + NearStarProperty + "' is not an exposed GraphicsBuffer on " +
                        nearStars.name + "; near stars cannot be shown. The parameter name is case-sensitive.",
                        nearStars);
                }

                return;
            }

            nearPropertyMissFrames = 0;
            nearStars.SetGraphicsBuffer(NearStarPropertyId, nearBuffer);
        }

        /// <summary>
        /// Freezes the close-star buffer into a camera-following background sphere (spec §9.4). Called
        /// once, by the system visit, on the frame entry fires: <c>near</c> still holds the galaxy sky
        /// the player was looking at, so the visit starts with exactly that sky.
        ///
        /// <para>
        /// No kernel and no dispatch: the positions are already in CPU memory, so one pass normalises
        /// them onto a sphere of <see cref="SolarSystemConstants.BackdropRadius"/> and one
        /// <c>SetData</c> uploads them. The palette ramp in <c>.w</c> is preserved, so every frozen
        /// star keeps its colour.
        /// </para>
        /// </summary>
        public void CaptureBackdrop(Vector3 cameraRenderPosition)
        {
            if (!ready || nearBuffer == null || nearUpload == null)
            {
                return;
            }

            float radius = (float)SolarSystemConstants.BackdropRadius;
            int live = Mathf.Min(near.Count, nearUpload.Length);
            int kept = 0;

            for (int i = 0; i < live; i++)
            {
                Vector3 offset = near[i].Position - cameraRenderPosition;
                if (offset.sqrMagnitude < 1e-6f)
                {
                    // A star on top of the camera has no direction to freeze; empty the slot rather
                    // than normalise a zero vector onto an arbitrary point.
                    nearUpload[i] = new NearStarRecord(EmptyNearPosition, 0f);
                    continue;
                }

                nearUpload[i] = new NearStarRecord(offset.normalized * radius, near[i].Ramp);
                kept++;
            }

            NearStarRecord empty = new NearStarRecord(EmptyNearPosition, 0f);
            for (int i = live; i < nearUpload.Length; i++)
            {
                nearUpload[i] = empty;
            }

            nearBuffer.SetData(nearUpload, 0, 0, nearUpload.Length);
            BindNearBuffer();

            backdropFrozen = kept > 0;
            nearPopulated = backdropFrozen;

            if (backdropFrozen)
            {
                SnapBackdropToCamera();
            }
        }

        /// <summary>
        /// Ends retained mode and puts the VFX object back where it was authored, so the live near
        /// buffer is rendered around the origin again. The pixel quad and the galaxy path resume on the
        /// next frame's LateUpdate.
        /// </summary>
        public void ReleaseBackdrop()
        {
            backdropFrozen = false;
            nearPopulated = false;

            if (nearStars != null)
            {
                if (!vfxRestCaptured)
                {
                    vfxRestPosition = nearStars.transform.position;
                    vfxRestCaptured = true;
                }

                nearStars.transform.position = vfxRestPosition;
                nearStars.transform.rotation = Quaternion.identity;
            }
        }

        /// <summary>Translation only, identity rotation: the cloud is a sphere, so its own orientation is meaningless.</summary>
        private void SnapBackdropToCamera()
        {
            if (nearStars == null || rigCamera == null)
            {
                return;
            }

            if (!vfxRestCaptured)
            {
                vfxRestPosition = nearStars.transform.position;
                vfxRestCaptured = true;
            }

            nearStars.transform.position = rigCamera.transform.position;
            nearStars.transform.rotation = Quaternion.identity;
        }

        private void ZeroNearBuffer()
        {
            if (nearBuffer == null || nearUpload == null)
            {
                return;
            }

            NearStarRecord empty = new NearStarRecord(EmptyNearPosition, 0f);
            for (int i = 0; i < nearUpload.Length; i++)
            {
                nearUpload[i] = empty;
            }

            nearBuffer.SetData(nearUpload, 0, 0, nearUpload.Length);
            BindNearBuffer();
        }

        private void ReleaseAll()
        {
            ReleaseTarget();
            ReleaseBuffer(ref skyBuffer);
            ReleaseBuffer(ref nearBuffer);

            skyCapacity = 0;
            nearCapacity = 0;
            skyUpload = null;
            nearUpload = null;
            kernelsReady = false;
            nearPopulated = false;
            nearPropertyMissFrames = 0;

            // Never leave the VFX object snapped to the camera after the layer is gone.
            ReleaseBackdrop();

            if (quadMaterial != null)
            {
                Destroy(quadMaterial);
                quadMaterial = null;
            }
        }

        private void ReleaseTarget()
        {
            if (accum != null)
            {
                accum.Release();
                accum = null;
            }

            if (target != null)
            {
                target.Release();
                Destroy(target);
                target = null;
            }

            bufferWidth = 0;
            bufferHeight = 0;
        }

        private static void ReleaseBuffer(ref GraphicsBuffer buffer)
        {
            if (buffer == null)
            {
                return;
            }

            buffer.Release();
            buffer = null;
        }
    }
}
