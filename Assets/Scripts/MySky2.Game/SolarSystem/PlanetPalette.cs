using UnityEngine;

namespace MySky2.Game.SolarSystem
{
    /// <summary>
    /// The muted fixed planet colours (spec §6.3): one entry per planet index. Muted on purpose —
    /// artStyle.txt §3 gives the saturated cyan, blue and green to the wireframe and asks for muted
    /// solids on the bodies, so a system reads as quiet geometry with a few pale globes in it rather
    /// than a colour chart.
    ///
    /// <para>
    /// The planet index is the only input: no hash channel is spent on a colour, so the palette is one
    /// table to change when art direction picks a real one, exactly like
    /// <see cref="Starfield.SpectralPalette"/> for the stars.
    /// </para>
    /// </summary>
    public static class PlanetPalette
    {
        /// <summary>Placeholder palette, one entry per planet index (0-based, 3–5 planets).</summary>
        private static readonly Color[] Palette =
        {
            new Color(0.62f, 0.68f, 0.72f),
            new Color(0.55f, 0.66f, 0.62f),
            new Color(0.72f, 0.66f, 0.55f),
            new Color(0.66f, 0.58f, 0.66f),
            new Color(0.58f, 0.63f, 0.70f),
        };

        /// <summary>Entries in the table: one per planet index a system can have.</summary>
        public static int Count { get { return Palette.Length; } }

        /// <summary>Display-space colour, for gizmos and IMGUI.</summary>
        public static Color Display(int planetIndex)
        {
            return Palette[Index(planetIndex)];
        }

        /// <summary>
        /// Linear colour, for the material on the render path. The palette is authored for screen
        /// display, so the renderer must convert it, as the star's material does.
        /// </summary>
        public static Color Linear(int planetIndex)
        {
            return Palette[Index(planetIndex)].linear;
        }

        /// <summary>
        /// Clamps the index, so a corrupt or out-of-range value can never index past the table. The
        /// layout's planet count is 3–5, so this is a guard rather than an expectation.
        /// </summary>
        private static int Index(int planetIndex)
        {
            if (planetIndex < 0)
            {
                return 0;
            }

            if (planetIndex >= Palette.Length)
            {
                return Palette.Length - 1;
            }

            return planetIndex;
        }
    }
}
