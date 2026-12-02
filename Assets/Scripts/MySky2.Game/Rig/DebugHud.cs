using System.Globalization;
using System.Text;
using MySky2.Core.Approach;
using MySky2.Core.Coordinates;
using MySky2.Core.Galaxy;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MySky2.Game.Rig
{
    /// <summary>
    /// IMGUI debug overlay (§11.3). The text builder is reused every frame and the string is only
    /// materialised on Layout/Repaint; OnGUI is called several times per frame, so building per call
    /// would spike the profiler and mislead later performance work (§13 risk 4).
    /// Rows whose data belongs to a later stage say so rather than showing an invented number.
    /// </summary>
    public sealed class DebugHud : MonoBehaviour
    {
        private const int LineHeight = 17;
        private const int LineCount = 12;
        private const int FieldHeight = 20;
        private const float PanelWidth = 720f;
        private const int PanelHeight = 6 + LineHeight * LineCount + FieldHeight + 10;

        private static readonly string[] GizmoLabels = { "off", "cell grid", "view sphere", "cell grid + sphere" };

        [SerializeField] private GalaxyDebugDriver driver;
        [SerializeField] private WarpController warp;
        [SerializeField] private SectorGizmos gizmos;
        [SerializeField] private bool visible = true;

        private readonly StringBuilder builder = new StringBuilder(1024);
        private GUIStyle textStyle;
        private GUIStyle boxStyle;
        private Texture2D panelBackground;
        private string cachedText = string.Empty;
        private float fps = 60f;

        public bool Visible { get { return visible; } }

        private void Awake()
        {
            if (driver == null)
            {
                driver = FindFirstObjectByType<GalaxyDebugDriver>();
            }

            if (warp == null)
            {
                warp = FindFirstObjectByType<WarpController>();
            }

            if (gizmos == null)
            {
                gizmos = FindFirstObjectByType<SectorGizmos>();
            }
        }

        private void Update()
        {
            float deltaTime = Mathf.Max(1e-5f, Time.unscaledDeltaTime);
            fps = Mathf.Lerp(fps, 1f / deltaTime, 0.08f);

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            if (keyboard.tabKey.wasPressedThisFrame)
            {
                visible = !visible;
            }

            if (keyboard.gKey.wasPressedThisFrame && gizmos != null)
            {
                gizmos.CycleMode();
            }
        }

        private void OnGUI()
        {
            EnsureStyles();

            if (!visible)
            {
                return;
            }

            // Materialise the text once per frame, on Repaint only: Layout does not need the glyphs and
            // OnGUI runs several times per frame (§13 risk 4).
            if (Event.current.type == EventType.Repaint)
            {
                cachedText = BuildText();
            }

            Rect panel = new Rect(8f, 8f, PanelWidth, PanelHeight);
            GUI.Box(panel, GUIContent.none, boxStyle);
            GUI.Label(
                new Rect(panel.x + 10f, panel.y + 6f, panel.width - 20f, LineHeight * LineCount),
                cachedText,
                textStyle);

            DrawWarpFields(panel);
        }

        private void DrawWarpFields(Rect panel)
        {
            float y = panel.y + 6f + LineHeight * LineCount;
            if (warp == null)
            {
                GUI.Label(new Rect(panel.x + 10f, y, 400f, FieldHeight), "Warp sector  (controller missing)", textStyle);
                return;
            }

            GUI.Label(new Rect(panel.x + 10f, y, 100f, FieldHeight), "Warp sector", textStyle);

            float x = panel.x + 112f;
            warp.WarpX = GUI.TextField(new Rect(x, y, 76f, FieldHeight), warp.WarpX, 12, textStyle);
            x += 82f;
            warp.WarpY = GUI.TextField(new Rect(x, y, 76f, FieldHeight), warp.WarpY, 12, textStyle);
            x += 82f;
            warp.WarpZ = GUI.TextField(new Rect(x, y, 76f, FieldHeight), warp.WarpZ, 12, textStyle);
            x += 86f;

            GUI.Label(new Rect(x, y, 320f, FieldHeight), "(F5)  " + warp.Status, textStyle);
        }

        private string BuildText()
        {
            builder.Length = 0;

            if (driver == null)
            {
                builder.Append("MySky2 - GalaxyDebugDriver missing from the scene");
                return builder.ToString();
            }

            GalaxyPosition position = driver.Position;
            SectorCoord sector = position.Sector;
            Vec3d local = position.Local;
            Vec3d absolute = position.ToAbsoluteUnits();

            builder.Append("MySky2 - coordinate prototype    seed 0x");
            builder.Append(driver.GalaxySeed.ToString("X16", CultureInfo.InvariantCulture));
            builder.Append('\n');

            AppendFormat(
                "Sector        S({0,4}, {1,4}, {2,4})    local    ({3,8:F2}, {4,8:F2}, {5,8:F2})",
                sector.X, sector.Y, sector.Z, local.X, local.Y, local.Z);
            AppendFormat(
                "Absolute      ({0,14:F2}, {1,14:F2}, {2,14:F2})    galaxy units",
                absolute.X, absolute.Y, absolute.Z);
            AppendFormat(
                "Frame         {0,-10} 1 frame unit = {1:G6} galaxy units",
                driver.ActiveFrame, driver.GalaxyUnitsPerActiveFrameUnit);
            Vec3d frameLocal = driver.ActiveFrameLocalPosition;
            AppendFormat(
                "Frame local   ({0,16:F3}, {1,16:F3}, {2,16:F3})",
                frameLocal.X, frameLocal.Y, frameLocal.Z);
            // Effective speed, i.e. after the well's cap, to one decimal: at the old whole-unit
            // precision a wheel notch inside a star's well changed 2.0 -> 2.5 and still printed "2".
            AppendFormat(
                "Speed         {0,8:F1} u/s  base {1,6:F0}  boost {2,-3}    fps {3,4:F0}",
                driver.SpeedUnitsPerSecond,
                driver.BaseSpeed,
                driver.BoostHeld ? "on" : "off",
                fps);
            // entered/left are from the last sector crossing; they stay readable between crossings.
            AppendFormat(
                "Active        {0} sectors    relevant {1,4}    entered {2,4}    left {3,4}",
                driver.Streamer.ActiveCount,
                driver.Streamer.Stars.RelevantSectors,
                driver.LastEntered,
                driver.LastLeft);
            SectorStarCache stars = driver.Streamer.Stars;
            builder.Append("Stars         ");
            builder.Append(stars.VisibleCount);
            builder.Append(" visible / ");
            builder.Append(stars.TotalGenerated);
            builder.Append(" cached");
            if (stars.PendingSectors > 0)
            {
                builder.Append("  (filling ");
                builder.Append(stars.PendingSectors);
                builder.Append(" sectors)");
            }

            StarApproach approach = driver.Approach;
            if (approach.HasStar)
            {
                AppendFormat(
                    "Approach      {0,-30} {1,7:F1} u  {2,-11} speed {3,5:P0}",
                    approach.Star,
                    approach.Distance,
                    approach.Stage,
                    approach.SpeedFraction);
            }
            else
            {
                builder.Append("Approach      no star in the streamed neighbourhood");
                builder.Append('\n');
            }

            builder.Append("F1 galaxy  F2 system  F3 planet    F5 warp  F6/F7 jump  F9 reset");
            builder.Append('\n');
            builder.Append("G gizmos: ");
            builder.Append(gizmos != null ? GizmoLabels[(int)gizmos.Mode] : "n/a");
            builder.Append("    Tab hides HUD");
            builder.Append('\n');
            builder.Append("View distance 5000 u    sector 1000 u    10 cells per axis    inset 10 u    markers M K G F A");
            builder.Append('\n');

            return builder.ToString();
        }

        private void AppendFormat(string format, params object[] args)
        {
            builder.AppendFormat(CultureInfo.InvariantCulture, format, args);
            builder.Append('\n');
        }

        private void EnsureStyles()
        {
            if (textStyle != null)
            {
                return;
            }

            Font font = Font.CreateDynamicFontFromOSFont(
                new[] { "Consolas", "DejaVu Sans Mono", "Courier New" },
                13);

            textStyle = new GUIStyle(GUI.skin.label);
            textStyle.font = font;
            textStyle.fontSize = 13;
            textStyle.normal.textColor = new Color(0.88f, 0.9f, 0.92f, 1f);
            textStyle.alignment = TextAnchor.UpperLeft;
            textStyle.richText = false;

            panelBackground = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            panelBackground.SetPixel(0, 0, new Color(0.05f, 0.06f, 0.07f, 0.82f));
            panelBackground.Apply();
            panelBackground.hideFlags = HideFlags.HideAndDontSave;

            boxStyle = new GUIStyle(GUI.skin.box);
            boxStyle.normal.background = panelBackground;
        }

        private void OnDestroy()
        {
            if (panelBackground != null)
            {
                Destroy(panelBackground);
            }
        }
    }
}
