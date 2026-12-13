namespace MySky2.Core.Geography
{
    /// <summary>
    /// Every number that shapes one planet's land and sea (spec: planet-geography-spec.md §3).
    /// A pure value: the same settings always build the same geography, and no field here knows
    /// about Unity, a mesh or a resolution.
    ///
    /// <para>
    /// The defaults are the prototype numbers. The inspector on the rig copies them, so a scene
    /// that has never been touched still gets a sensible planet.
    /// </para>
    /// </summary>
    public readonly struct PlanetGeographySettings
    {
        public const int PrimaryCountMin = 1;
        public const int PrimaryCountMax = 8;
        public const int IslandCountMax = 32;

        public const int DefaultPrimaryCount = 4;
        public const int DefaultIslandCount = 8;

        /// <summary>Fraction of the sphere that is land, 0–1. The sea level is solved from it.</summary>
        public const double DefaultCoverage = 0.40;

        /// <summary>Scales the angular radius of every landmass; 1 is the coverage-matched size.</summary>
        public const double DefaultSize = 0.60;

        /// <summary>How stretched a landmass can be; 0 is round, 0.9 is very long.</summary>
        public const double DefaultElongation = 0.45;

        /// <summary>Turns added to the seeded pattern angle, in turns.</summary>
        public const double DefaultRotation = 0.25;

        /// <summary>Scales the coastline noise; 0 is a smooth ellipse.</summary>
        public const double DefaultIrregularity = 0.50;

        public const double DefaultLargeFrequency = 1.4;
        public const double DefaultLargeAmplitude = 0.90;
        public const double DefaultMediumFrequency = 4.0;
        public const double DefaultMediumAmplitude = 0.35;
        public const double DefaultDetailFrequency = 11.0;
        public const double DefaultDetailAmplitude = 0.12;

        /// <summary>How far the domain warp moves the sample direction; 0 turns it off.</summary>
        public const double DefaultWarpStrength = 0.50;

        /// <summary>The planet's own identity seed; see <c>SolarPlanet.GeographySeed</c>.</summary>
        public readonly ulong Seed;

        public readonly int PrimaryCount;
        public readonly int IslandCount;
        public readonly double Coverage;
        public readonly double Size;
        public readonly double Elongation;
        public readonly double Rotation;
        public readonly double Irregularity;
        public readonly double LargeFrequency;
        public readonly double LargeAmplitude;
        public readonly double MediumFrequency;
        public readonly double MediumAmplitude;
        public readonly double DetailFrequency;
        public readonly double DetailAmplitude;
        public readonly double WarpStrength;

        public PlanetGeographySettings(
            ulong seed,
            int primaryCount,
            int islandCount,
            double coverage,
            double size,
            double elongation,
            double rotation,
            double irregularity,
            double largeFrequency,
            double largeAmplitude,
            double mediumFrequency,
            double mediumAmplitude,
            double detailFrequency,
            double detailAmplitude,
            double warpStrength)
        {
            Seed = seed;
            PrimaryCount = ClampInt(primaryCount, PrimaryCountMin, PrimaryCountMax);
            IslandCount = ClampInt(islandCount, 0, IslandCountMax);
            Coverage = Clamp(coverage, 0.02, 0.95);
            Size = Clamp(size, 0.05, 1.50);
            Elongation = Clamp(elongation, 0.0, 0.90);
            Rotation = Turns(rotation);
            Irregularity = Clamp(irregularity, 0.0, 1.0);
            LargeFrequency = Clamp(largeFrequency, 0.01, 32.0);
            LargeAmplitude = Clamp(largeAmplitude, 0.0, 2.0);
            MediumFrequency = Clamp(mediumFrequency, 0.01, 64.0);
            MediumAmplitude = Clamp(mediumAmplitude, 0.0, 2.0);
            DetailFrequency = Clamp(detailFrequency, 0.01, 128.0);
            DetailAmplitude = Clamp(detailAmplitude, 0.0, 2.0);
            WarpStrength = Clamp(warpStrength, 0.0, 2.0);
        }

        /// <summary>The prototype planet for <paramref name="seed"/>: every default.</summary>
        public static PlanetGeographySettings FromSeed(ulong seed)
        {
            return new PlanetGeographySettings(
                seed,
                DefaultPrimaryCount,
                DefaultIslandCount,
                DefaultCoverage,
                DefaultSize,
                DefaultElongation,
                DefaultRotation,
                DefaultIrregularity,
                DefaultLargeFrequency,
                DefaultLargeAmplitude,
                DefaultMediumFrequency,
                DefaultMediumAmplitude,
                DefaultDetailFrequency,
                DefaultDetailAmplitude,
                DefaultWarpStrength);
        }

        /// <summary>Same settings with a different planet seed; every shape number is kept.</summary>
        public PlanetGeographySettings WithSeed(ulong seed)
        {
            return new PlanetGeographySettings(
                seed,
                PrimaryCount,
                IslandCount,
                Coverage,
                Size,
                Elongation,
                Rotation,
                Irregularity,
                LargeFrequency,
                LargeAmplitude,
                MediumFrequency,
                MediumAmplitude,
                DetailFrequency,
                DetailAmplitude,
                WarpStrength);
        }

        private static double Clamp(double value, double min, double max)
        {
            if (double.IsNaN(value))
            {
                return min;
            }

            if (value < min)
            {
                return min;
            }

            return value > max ? max : value;
        }

        private static int ClampInt(int value, int min, int max)
        {
            if (value < min)
            {
                return min;
            }

            return value > max ? max : value;
        }

        /// <summary>A turn count in [0, 1), so a negative or large value is still one full turn.</summary>
        private static double Turns(double turns)
        {
            if (double.IsNaN(turns) || double.IsInfinity(turns))
            {
                return 0.0;
            }

            double frac = turns - System.Math.Floor(turns);
            return frac < 0.0 ? frac + 1.0 : frac;
        }
    }
}
