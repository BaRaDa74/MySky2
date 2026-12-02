using MySky2.Core.Galaxy;
using UnityEngine;

namespace MySky2.Game.Starfield
{
    /// <summary>
    /// The shared M K G F A colour table (spec §8.2). The Scene-view markers and the pixel starfield read
    /// the same values, so a star that is orange in the Scene view is orange in the Game view, and there
    /// is only one palette to change when art direction picks a real one.
    /// </summary>
    public static class SpectralPalette
    {
        /// <summary>Placeholder palette, coolest (M) to hottest (A).</summary>
        private static readonly Color[] Palette =
        {
            new Color(1f, 0.55f, 0.35f),
            new Color(1f, 0.78f, 0.45f),
            new Color(1f, 0.95f, 0.7f),
            new Color(0.85f, 0.92f, 1f),
            new Color(0.7f, 0.82f, 1f),
        };

        /// <summary>Entries in the table: one per <see cref="SpectralClass"/> member.</summary>
        public static int Count { get { return Palette.Length; } }

        /// <summary>Display-space colour, for gizmos and IMGUI.</summary>
        public static Color Display(SpectralClass spectral)
        {
            return Palette[Index(spectral)];
        }

        /// <summary>
        /// Linear colour, for the HDR starfield buffer. The palette is authored for screen display, so the
        /// renderer must convert it: the RenderTexture is linear half-float.
        /// </summary>
        public static Color Linear(SpectralClass spectral)
        {
            return Palette[Index(spectral)].linear;
        }

        /// <summary>
        /// Position of a class in the table as 0..1, for the VFX graph's colour gradient. 0 is the
        /// coolest entry (M), 1 the hottest (A), and the interior entries land exactly on evenly spaced
        /// stops, so a gradient authored with <see cref="Count"/> stops reproduces this palette and there
        /// is still only one palette to change.
        /// </summary>
        public static float Ramp(SpectralClass spectral)
        {
            if (Palette.Length <= 1)
            {
                return 0f;
            }

            return Index(spectral) / (float)(Palette.Length - 1);
        }

        /// <summary>
        /// Clamps a cast-from-int value, so a corrupt or out-of-range enum value can never index past the
        /// table. <see cref="SpectralClass"/> is byte-backed and generated from a hash channel, so this is
        /// a guard rather than an expectation.
        /// </summary>
        private static int Index(SpectralClass spectral)
        {
            int index = (int)spectral;
            if (index < 0 || index >= Palette.Length)
            {
                return 0;
            }

            return index;
        }
    }
}
