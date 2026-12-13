using UnityEngine;

namespace MySky2.Game.Rig
{
    /// <summary>
    /// Gives the 1:1 player space a damped head motion. The Player Camera does not fly: the Main
    /// Camera does. So this component reads the flycam's movement request and slides the Player Camera
    /// a little way opposite that motion, then eases it back to rest when the keys are released.
    ///
    /// <para>
    /// SmoothDamp is the spring: the offset lags the input and settles with momentum instead of
    /// snapping. The offset is only a few centimetres, so the ship stays in frame. Put this on the
    /// Player Camera itself; its own local position is the rest position and is restored on disable.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class PlayerHeadMotion : MonoBehaviour
    {
        [Tooltip("Largest shift from the rest position, in player-space units (metres).")]
        [SerializeField, Min(0f)] private float maxOffset = 0.05f;

        [Tooltip("Seconds for the offset to settle. Larger is softer and heavier.")]
        [SerializeField, Min(0.01f)] private float settleSeconds = 0.4f;

        [Tooltip("Speed at which the shift reaches its full size, in units per second.")]
        [SerializeField, Min(0.1f)] private float fullSpeedUnitsPerSecond = 100f;

        [Tooltip("Sideways shift as a fraction of the backwards shift. 1 is equal on every axis.")]
        [SerializeField, Range(0f, 1f)] private float lateralWeight = 0.6f;

        [Header("Mouse look sway")]
        [Tooltip("Largest sway from turning the head, in player-space units (metres).")]
        [SerializeField, Min(0f)] private float maxLookOffset = 0.03f;

        [Tooltip("Seconds for the sway to settle. Keep this shorter than the flight shift.")]
        [SerializeField, Min(0.01f)] private float lookSettleSeconds = 0.15f;

        [Tooltip("Turn rate that gives the full sway, in degrees per second.")]
        [SerializeField, Min(1f)] private float fullLookDegreesPerSecond = 300f;

        private GalaxyDebugDriver driver;
        private FlycamInput flycam;
        private Vector3 restPosition;
        private Vector3 offset;
        private Vector3 velocity;
        private Vector3 lookOffset;
        private Vector3 lookVelocity;
        private float previousYaw;
        private float previousPitch;
        private bool lookSampled;
        private bool ready;

        private void Awake()
        {
            driver = FindFirstObjectByType<GalaxyDebugDriver>();
            flycam = FindFirstObjectByType<FlycamInput>();
            restPosition = transform.localPosition;
            SampleLook(null);

            ready = driver != null && flycam != null;
            if (!ready)
            {
                Debug.LogWarning(
                    "[PlayerHeadMotion] Needs a GalaxyDebugDriver and a FlycamInput in the scene; " +
                    "the head motion is off.",
                    this);
            }
        }

        private void OnDisable()
        {
            offset = Vector3.zero;
            velocity = Vector3.zero;
            lookOffset = Vector3.zero;
            lookVelocity = Vector3.zero;
            lookSampled = false;
            transform.localPosition = restPosition;
        }

        private void LateUpdate()
        {
            if (!ready)
            {
                return;
            }

            float deltaTime = Time.deltaTime;

            Vector3 target = Vector3.zero;
            float throttle = Mathf.Clamp01(flycam.SpeedUnitsPerSecond / fullSpeedUnitsPerSecond);
            Vector3 move = flycam.MoveDirection;

            // The entry glide owns the craft, so the player is not flying: no head motion.
            bool flying = driver.Entry == null || !driver.Entry.OwnsMotion;

            if (flying && throttle > 0f && move.sqrMagnitude > 0.0001f)
            {
                // The Player Camera never turns, so its local axes are the screen axes: +X is right
                // and +Z is forward into the screen. The shift is opposite the motion, so forward
                // pushes the head back and strafing pushes it sideways.
                Vector3 local = transform.InverseTransformDirection(move.normalized);
                local = new Vector3(local.x * lateralWeight, local.y * lateralWeight, local.z);

                target = -local * (maxOffset * throttle);
            }

            offset = Vector3.SmoothDamp(
                offset, target, ref velocity, settleSeconds, Mathf.Infinity, deltaTime);

            // Mouse look: the head lags behind the turn, so the ship slides the other way for a moment.
            Vector2 lookRate = SampleLook(deltaTime);
            float yawSway = Mathf.Clamp(lookRate.x / fullLookDegreesPerSecond, -1f, 1f);
            float pitchSway = Mathf.Clamp(lookRate.y / fullLookDegreesPerSecond, -1f, 1f);
            Vector3 lookTarget = new Vector3(yawSway, -pitchSway, 0f) * maxLookOffset;

            lookOffset = Vector3.SmoothDamp(
                lookOffset, lookTarget, ref lookVelocity, lookSettleSeconds, Mathf.Infinity, deltaTime);

            transform.localPosition = restPosition + offset + lookOffset;
        }

        /// <summary>
        /// Turn rate in degrees per second for yaw and pitch. The flycam holds the angles, so the rate is
        /// the change since the last call; the first call only records them. This reads the player's
        /// look input without polling the mouse, so the right-button look gate still applies.
        /// </summary>
        private Vector2 SampleLook(float? deltaTime)
        {
            if (flycam == null)
            {
                return Vector2.zero;
            }

            float yaw = flycam.YawDegrees;
            float pitch = flycam.PitchDegrees;

            Vector2 rate = Vector2.zero;
            if (lookSampled && deltaTime.HasValue && deltaTime.Value > 0f)
            {
                rate = new Vector2(yaw - previousYaw, pitch - previousPitch) / deltaTime.Value;
            }

            previousYaw = yaw;
            previousPitch = pitch;
            lookSampled = true;
            return rate;
        }
    }
}
