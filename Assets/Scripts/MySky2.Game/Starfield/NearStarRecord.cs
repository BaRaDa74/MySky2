using UnityEngine;

namespace MySky2.Game.Starfield
{
    /// <summary>
    /// One near star, handed to the VFX graph as a single <c>float4</c> (spec §6.2): <c>xyz</c> is the
    /// world position and <c>w</c> is the gradient lookup for the star's colour.
    ///
    /// <para>
    /// Exactly 16 bytes, which is one <c>float4</c> and nothing else. A StructuredBuffer of this struct
    /// read in the graph as <c>float4</c> (or in HLSL as <c>StructuredBuffer&lt;float4&gt;</c>) sees
    /// <c>(Position.x, Position.y, Position.z, Ramp)</c> with no padding, because the layout is already a
    /// multiple of 16.
    /// </para>
    ///
    /// <para>
    /// An earlier draft carried radiance, linear RGB and distance in 32 bytes. The graph now does its own
    /// colour lookup and its own brightness, so the buffer carries only what it samples: where the star
    /// is, and where in the gradient its colour sits.
    /// </para>
    /// </summary>
    public readonly struct NearStarRecord
    {
        /// <summary>Render space; the VFX object sits at the origin, so this is also its world position.</summary>
        public readonly Vector3 Position;

        /// <summary>
        /// Gradient lookup in 0..1 from <see cref="SpectralPalette.Ramp"/>. 0 is the coolest class (M),
        /// 1 the hottest (A), and the interior classes land exactly on evenly spaced stops.
        /// </summary>
        public readonly float Ramp;

        public NearStarRecord(Vector3 position, float ramp)
        {
            Position = position;
            Ramp = ramp;
        }
    }
}
