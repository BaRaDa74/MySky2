using System.Globalization;
using MySky2.Core.Coordinates;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MySky2.Game.Rig
{
    /// <summary>
    /// Debug warp controls (decision 19): F5 warps to the typed sector, F6/F7 jump ±50 sectors along
    /// the dominant heading axis, F9 resets to the origin with the seed unchanged. Always compiled in:
    /// this is a prototype demo scene, not a ship build.
    /// </summary>
    public sealed class WarpController : MonoBehaviour
    {
        public const int JumpSectors = 50;

        [SerializeField] private GalaxyDebugDriver driver;

        private string warpX = "0";
        private string warpY = "0";
        private string warpZ = "0";
        private string status = "ready";

        public string WarpX
        {
            get { return warpX; }
            set { warpX = value; }
        }

        public string WarpY
        {
            get { return warpY; }
            set { warpY = value; }
        }

        public string WarpZ
        {
            get { return warpZ; }
            set { warpZ = value; }
        }

        public string Status { get { return status; } }

        private void Awake()
        {
            if (driver == null)
            {
                driver = FindFirstObjectByType<GalaxyDebugDriver>();
            }

            SyncFieldsToSector();
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || driver == null)
            {
                return;
            }

            if (keyboard.f5Key.wasPressedThisFrame) { TryWarpFromFields(); }
            if (keyboard.f6Key.wasPressedThisFrame) { JumpOnDominantHeading(JumpSectors); }
            if (keyboard.f7Key.wasPressedThisFrame) { JumpOnDominantHeading(-JumpSectors); }
            if (keyboard.f9Key.wasPressedThisFrame)
            {
                driver.ResetToOrigin();
                SyncFieldsToSector();
                status = "reset to S(0, 0, 0)";
            }
        }

        private void TryWarpFromFields()
        {
            int x;
            int y;
            int z;
            if (!TryParseAxis(warpX, out x) || !TryParseAxis(warpY, out y) || !TryParseAxis(warpZ, out z))
            {
                status = "warp: enter three integers";
                return;
            }

            SectorCoord target = new SectorCoord(x, y, z);
            driver.WarpTo(target);
            status = "warped to " + driver.Position.Sector;
        }

        private void JumpOnDominantHeading(int sectors)
        {
            Transform cameraTransform = driver.CameraTransform;
            Vector3 forward = cameraTransform != null ? cameraTransform.forward : Vector3.forward;

            float ax = Mathf.Abs(forward.x);
            float ay = Mathf.Abs(forward.y);
            float az = Mathf.Abs(forward.z);

            bool jumped;
            if (ax >= ay && ax >= az)
            {
                jumped = driver.TryJumpSectors(System.Math.Sign(forward.x) * sectors, 0, 0);
            }
            else if (ay >= az)
            {
                jumped = driver.TryJumpSectors(0, System.Math.Sign(forward.y) * sectors, 0);
            }
            else
            {
                jumped = driver.TryJumpSectors(0, 0, System.Math.Sign(forward.z) * sectors);
            }

            if (!jumped)
            {
                status = "jump refused: sector index at int limit";
                return;
            }

            SyncFieldsToSector();
            status = "jumped to " + driver.Position.Sector;
        }

        private void SyncFieldsToSector()
        {
            if (driver == null)
            {
                return;
            }

            SectorCoord sector = driver.Position.Sector;
            warpX = sector.X.ToString(CultureInfo.InvariantCulture);
            warpY = sector.Y.ToString(CultureInfo.InvariantCulture);
            warpZ = sector.Z.ToString(CultureInfo.InvariantCulture);
        }

        private static bool TryParseAxis(string text, out int value)
        {
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }
    }
}
