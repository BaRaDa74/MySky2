using MySky2.Core.Geography;
using MySky2.Core.Systems;
using UnityEngine;

namespace MySky2.Game.SolarSystem
{
    /// <summary>
    /// The inspector knobs for the prototype planet geography (spec: planet-geography-spec.md §3).
    /// Code defaults match the Core defaults, so the scene needs no saved values. The planet seed
    /// is never here: it comes from the planet's identity in the layout.
    /// </summary>
    [System.Serializable]
    public sealed class PlanetGeographyOptions
    {
        [Header("Landmasses")]
        [Range(1, 8)] public int primaryCount = PlanetGeographySettings.DefaultPrimaryCount;

        [Range(0, 32)] public int islandCount = PlanetGeographySettings.DefaultIslandCount;

        [Tooltip("Share of the sphere that is land, 0–1.")]
        [Range(0.05f, 0.9f)] public float coverage = (float)PlanetGeographySettings.DefaultCoverage;

        [Tooltip("Scales the angular size of every landmass; 1 is the coverage-matched size.")]
        [Range(0.05f, 1.5f)] public float landmassSize = (float)PlanetGeographySettings.DefaultSize;

        [Tooltip("How much a landmass can be stretched along its own axis.")]
        [Range(0f, 0.9f)] public float elongation = (float)PlanetGeographySettings.DefaultElongation;

        [Tooltip("Turns added to the seeded continent pattern, 0–1.")]
        [Range(0f, 1f)] public float rotation = (float)PlanetGeographySettings.DefaultRotation;

        [Header("Coastline")]
        [Tooltip("Scales all coastline noise; 0 is a smooth ellipse.")]
        [Range(0f, 1f)] public float irregularity = (float)PlanetGeographySettings.DefaultIrregularity;

        [Tooltip("Large-band noise: moves whole coastlines.")]
        [Range(0.01f, 32f)] public float largeFrequency = (float)PlanetGeographySettings.DefaultLargeFrequency;

        [Range(0f, 2f)] public float largeAmplitude = (float)PlanetGeographySettings.DefaultLargeAmplitude;

        [Tooltip("Medium-band noise: bays and headlands.")]
        [Range(0.01f, 64f)] public float mediumFrequency = (float)PlanetGeographySettings.DefaultMediumFrequency;

        [Range(0f, 2f)] public float mediumAmplitude = (float)PlanetGeographySettings.DefaultMediumAmplitude;

        [Tooltip("Small-band noise: fine detail.")]
        [Range(0.01f, 128f)] public float detailFrequency = (float)PlanetGeographySettings.DefaultDetailFrequency;

        [Range(0f, 2f)] public float detailAmplitude = (float)PlanetGeographySettings.DefaultDetailAmplitude;

        [Tooltip("How far the noise bends the sample direction; 0 turns the warp off.")]
        [Range(0f, 2f)] public float warpStrength = (float)PlanetGeographySettings.DefaultWarpStrength;

        [Header("Mesh")]
        [Tooltip("Icosphere level built on entry. 4 is 5,120 faces.")]
        [Range(0, 6)] public int meshLevel = SolarSystemConstants.PlanetMeshLevel;

        [Tooltip("Icosphere level built when the craft is close. 5 is 20,480 faces.")]
        [Range(0, 6)] public int closeMeshLevel = SolarSystemConstants.PlanetCloseMeshLevel;

        /// <summary>The entry level, kept inside the icosphere range.</summary>
        public int EntryLevel
        {
            get
            {
                if (meshLevel < Icosphere.MinLevel)
                {
                    return Icosphere.MinLevel;
                }

                return meshLevel > Icosphere.MaxLevel ? Icosphere.MaxLevel : meshLevel;
            }
        }

        /// <summary>The close level, always finer than the entry level and inside the range.</summary>
        public int CloseLevel
        {
            get
            {
                int level = closeMeshLevel > EntryLevel ? closeMeshLevel : EntryLevel + 1;
                return level > Icosphere.MaxLevel ? Icosphere.MaxLevel : level;
            }
        }

        /// <summary>Builds the Core settings for one planet; only the planet seed varies.</summary>
        public PlanetGeographySettings ToSettings(ulong planetSeed)
        {
            return new PlanetGeographySettings(
                planetSeed,
                primaryCount,
                islandCount,
                coverage,
                landmassSize,
                elongation,
                rotation,
                irregularity,
                largeFrequency,
                largeAmplitude,
                mediumFrequency,
                mediumAmplitude,
                detailFrequency,
                detailAmplitude,
                warpStrength);
        }
    }
}
