using UnityEngine;
using UnityEngine.InputSystem;

namespace MySky2.Game.Rig
{
    /// <summary>
    /// Direct device polling (decision 8): reads <see cref="Keyboard"/> and <see cref="Mouse"/>
    /// directly and never touches InputSystem_Actions.inputactions. The orientation is world-up
    /// locked — yaw about world Y, pitch about the local X — so no roll ever accumulates (§11.2).
    /// </summary>
    public sealed class FlycamInput : MonoBehaviour
    {
        public const float MaxPitchDegrees = 89f;
        public const float MinSpeed = 1f;
        public const float MaxSpeed = 10000f;
        public const float BoostMultiplier = 10f;
        public const float MouseDegreesPerPixel = 0.12f;

        private const float SpeedStepFactor = 1.25f;
        private const float ScrollUnitsPerNotch = 120f;

        [SerializeField] private float baseSpeed = 100f;
        [SerializeField] private float yawDegrees;
        [SerializeField] private float pitchDegrees;

        private float speedScale = 1f;

        // World rotation whose +Y is the current up axis. Identity is world up; the planet space
        // sets it to the surface normal, so yaw turns about the normal and the camera orbits the
        // body. Only yaw and pitch are stored, so the basis is the only place the up lives.
        private Quaternion upBasis = Quaternion.identity;

        public float BaseSpeed { get { return baseSpeed; } }

        public float YawDegrees { get { return yawDegrees; } }

        public float PitchDegrees { get { return pitchDegrees; } }

        public bool BoostHeld { get; private set; }

        /// <summary>
        /// Multiplier applied on top of the wheel-set base speed. The driver lowers it as the craft
        /// approaches a star, so a gravity well brakes the craft without touching the speed the player
        /// chose with the mouse wheel; 1 is free flight. It is also raised inside a solar system, where
        /// one wheel unit means 1,000 system units — so this is a scale, not a fraction, and it is only
        /// clamped away from negative values.
        /// </summary>
        public float SpeedScale
        {
            get { return speedScale; }
            set { speedScale = Mathf.Max(0f, value); }
        }

        /// <summary>
        /// When set, the rig owns the craft: no translation, no mouse look, no wheel changes. The entry
        /// glide was going to hold this for its 2.5 s (spec §7.3), but it is bypassed for now, so
        /// nothing locks it at the moment; the wheel value survives an unlock because nothing ever
        /// changed it.
        /// </summary>
        public bool ControlLocked { get; set; }

        /// <summary>
        /// When false, Space and Ctrl add no vertical motion. The tile space turns them off: height
        /// changes only by pitching and flying forward or back.
        /// </summary>
        public bool VerticalKeysEnabled { get; set; } = true;

        public bool LookHeld { get; private set; }

        /// <summary>Normalised movement request in world space, or zero when no key is held.</summary>
        public Vector3 MoveDirection { get; private set; }

        /// <summary>Effective speed in units per second: base speed, boost, then <see cref="SpeedScale"/>.</summary>
        public float SpeedUnitsPerSecond { get; private set; }

        /// <summary>
        /// Orientation about the current up axis: yaw about that axis, pitch about local X, never
        /// roll. The up axis is world up until <see cref="SetUpAxis"/> says otherwise.
        /// </summary>
        public Quaternion Rotation
        {
            get { return upBasis * Quaternion.Euler(-pitchDegrees, yawDegrees, 0f); }
        }

        /// <summary>The world rotation whose +Y is the current up axis.</summary>
        public Quaternion UpBasis { get { return upBasis; } }

        private void Update()
        {
            if (ControlLocked)
            {
                BoostHeld = false;
                LookHeld = false;
                MoveDirection = Vector3.zero;
                if (Cursor.lockState != CursorLockMode.None)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }

                return;
            }

            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;

            UpdateLook(mouse);
            UpdateSpeed(mouse);

            BoostHeld = keyboard != null && keyboard.shiftKey.isPressed;
            SpeedUnitsPerSecond = (BoostHeld ? baseSpeed * BoostMultiplier : baseSpeed) * speedScale;

            MoveDirection = Vector3.zero;
            if (keyboard == null)
            {
                return;
            }

            Vector3 forwardAndStrafe = Vector3.zero;
            if (keyboard.wKey.isPressed) { forwardAndStrafe += Vector3.forward; }
            if (keyboard.sKey.isPressed) { forwardAndStrafe += Vector3.back; }
            if (keyboard.dKey.isPressed) { forwardAndStrafe += Vector3.right; }
            if (keyboard.aKey.isPressed) { forwardAndStrafe += Vector3.left; }

            // Horizontal movement follows the look direction; ascend/descend follows the up axis so
            // the rig never fights the pitch clamp and the planet space moves away from the ground.
            Vector3 direction = Rotation * forwardAndStrafe;
            if (VerticalKeysEnabled)
            {
                Vector3 up = upBasis * Vector3.up;
                if (keyboard.spaceKey.isPressed) { direction += up; }
                if (keyboard.leftCtrlKey.isPressed) { direction -= up; }
            }

            if (direction.sqrMagnitude > 1f)
            {
                direction.Normalize();
            }

            MoveDirection = direction;
        }

        private void OnDisable()
        {
            LookHeld = false;
            MoveDirection = Vector3.zero;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        /// <summary>
        /// Sets the up axis, e.g. a body's surface normal in the planet space, or world up everywhere
        /// else. Yaw and pitch are kept, so the view turns with the axis instead of jumping.
        /// </summary>
        public void SetUpAxis(Vector3 up)
        {
            if (up.sqrMagnitude < 1e-8f)
            {
                return;
            }

            upBasis = Quaternion.FromToRotation(Vector3.up, up.normalized);
        }

        /// <summary>
        /// Adopts an orientation the rig produced, keeping the no-roll contract: only yaw and pitch are
        /// taken, and pitch is clamped. The glide uses this to hand its eased facing back when control
        /// returns.
        /// </summary>
        public void SetRotation(Quaternion rotation)
        {
            Vector3 euler = (Quaternion.Inverse(upBasis) * rotation).eulerAngles;
            yawDegrees = euler.y;

            float pitch = euler.x;
            if (pitch > 180f)
            {
                pitch -= 360f;
            }

            pitchDegrees = Mathf.Clamp(-pitch, -MaxPitchDegrees, MaxPitchDegrees);
        }

        private void UpdateLook(Mouse mouse)
        {
            if (mouse == null)
            {
                LookHeld = false;
                return;
            }

            bool rightButtonHeld = mouse.rightButton.isPressed;
            if (rightButtonHeld != LookHeld)
            {
                LookHeld = rightButtonHeld;
                Cursor.lockState = rightButtonHeld ? CursorLockMode.Locked : CursorLockMode.None;
                Cursor.visible = !rightButtonHeld;
            }

            if (!LookHeld)
            {
                return;
            }

            Vector2 delta = mouse.delta.ReadValue();
            yawDegrees += delta.x * MouseDegreesPerPixel;
            pitchDegrees = Mathf.Clamp(
                pitchDegrees - delta.y * MouseDegreesPerPixel,
                -MaxPitchDegrees,
                MaxPitchDegrees);
        }

        private void UpdateSpeed(Mouse mouse)
        {
            if (mouse == null)
            {
                return;
            }

            float notches = mouse.scroll.ReadValue().y / ScrollUnitsPerNotch;
            if (notches == 0f)
            {
                return;
            }

            // Logarithmic 1 -> 10,000 units/s: each notch multiplies, so the whole five-decade range is
            // ~42 notches and low speeds stay adjustable.
            baseSpeed = Mathf.Clamp(
                baseSpeed * Mathf.Pow(SpeedStepFactor, notches),
                MinSpeed,
                MaxSpeed);
        }
    }
}
