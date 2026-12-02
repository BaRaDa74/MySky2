using UnityEngine;

namespace MySky2.Game.Starfield
{
    /// <summary>
    /// One star on its way to the compute shader (spec §6.1).
    ///
    /// <para>
    /// Exactly 32 bytes, which is also what HLSL computes for <c>float3, float, float3, float</c>: no
    /// member crosses a 16-byte boundary, so the C# and GPU layouts agree with no explicit padding field.
    /// Adding a field, or reordering these four, silently changes the stride and corrupts every star, so
    /// the pairing is asserted by the buffer construction in <see cref="StarFieldRenderer"/>.
    /// </para>
    /// </summary>
    public readonly struct SkyStarRecord
    {
        /// <summary>Render space (camera-relative). Never an absolute galaxy coordinate.</summary>
        public readonly Vector3 Position;

        /// <summary>[0,1] from <c>StarData.Importance</c>, before distance attenuation.</summary>
        public readonly float Radiance;

        /// <summary>Linear RGB from <see cref="SpectralPalette"/>.</summary>
        public readonly Vector3 Colour;

        /// <summary>
        /// Galaxy units: the generation-ring boundary at which this star's gate admits it. The shader
        /// fades the star from zero there to its full <see cref="Radiance"/> at the handoff distance.
        /// A property of the star, not of the frame, so it never changes as the player moves.
        /// </summary>
        public readonly float SpawnDistance;

        public SkyStarRecord(Vector3 position, float radiance, Vector3 colour, float spawnDistance)
        {
            Position = position;
            Radiance = radiance;
            Colour = colour;
            SpawnDistance = spawnDistance;
        }
    }
}
