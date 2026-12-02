using System;
using System.Collections.Generic;
using MySky2.Core.Coordinates;

namespace MySky2.Core.Galaxy
{
    /// <summary>
    /// Stage 3 population cache (§8): stars appear as the player approaches and are never altered.
    /// A sector is scanned once when it first becomes relevant; the stars in it that fail a gate wait
    /// in a pending list and are promoted later, so a gate opening only ever adds.
    ///
    /// <para>
    /// The cache also evicts sectors that leave the 11^3 cube. Regenerating them is bit-identical
    /// because generation is a pure function of (seed, sector, cell), which is what makes the
    /// eviction invisible to the player (§8's stability guarantee).
    /// </para>
    ///
    /// <para>
    /// Not here: the neighbourhood set and its enter/leave diff. That is <c>SectorStreamer</c>'s job
    /// (§9); this cache only answers "which stars exist near this player".
    /// </para>
    /// </summary>
    public sealed class SectorStarCache
    {
        private sealed class SectorEntry
        {
            /// <summary>Stars that have passed every gate and are cached.</summary>
            public readonly List<StarData> Stars = new List<StarData>(32);

            /// <summary>Existing stars whose ring or distance gate is still closed.</summary>
            public readonly List<StarData> Pending = new List<StarData>(8);
        }

        private readonly ulong seed;
        private readonly IStarDensity density;
        private readonly int radius;
        private readonly double viewDistance;
        private readonly double sqrViewDistance;
        private readonly double sqrPopulationDistance;
        private readonly Dictionary<SectorCoord, SectorEntry> sectors =
            new Dictionary<SectorCoord, SectorEntry>();
        private readonly List<SectorCoord> stale = new List<SectorCoord>();
        private readonly List<StarData> generated = new List<StarData>(32768);
        private readonly List<StarData> visible = new List<StarData>(16384);

        private SectorCoord center;
        private bool initialized;

        public SectorStarCache(
            ulong galaxySeed,
            IStarDensity starDensity,
            int sectorRadius = CoordinateConstants.SectorRadius)
        {
            if (starDensity == null)
            {
                throw new ArgumentNullException(nameof(starDensity));
            }

            if (sectorRadius < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(sectorRadius),
                    sectorRadius,
                    "Sector radius cannot be negative.");
            }

            seed = galaxySeed;
            density = starDensity;
            radius = sectorRadius;
            viewDistance = CoordinateConstants.ViewDistance;
            sqrViewDistance = viewDistance * viewDistance;

            double populationRadius = CoordinateConstants.PopulationMargin * viewDistance;
            sqrPopulationDistance = populationRadius * populationRadius;
        }

        /// <summary>Every cached star, including ones now outside the view sphere.</summary>
        public IReadOnlyList<StarData> Generated { get { return generated; } }

        /// <summary>Cached stars inside the strict view sphere — what the HUD and markers use.</summary>
        public IReadOnlyList<StarData> Visible { get { return visible; } }

        public int TotalGenerated { get { return generated.Count; } }

        public int VisibleCount { get { return visible.Count; } }

        /// <summary>Sectors that could hold a visible star at the last update (§11.3 "relevant").</summary>
        public int RelevantSectors { get; private set; }

        /// <summary>
        /// Relevant sectors the last update did not have budget to scan. Non-zero only when the caller
        /// passes a build budget; the next update continues where this one stopped.
        /// </summary>
        public int PendingSectors { get; private set; }

        /// <summary>Stars promoted by the last update; 0 on a repeat update at the same position.</summary>
        public int LastAdded { get; private set; }

        /// <summary>Existing stars still waiting for a gate to open. Diagnostics only.</summary>
        public int PendingCount
        {
            get
            {
                int count = 0;
                foreach (KeyValuePair<SectorCoord, SectorEntry> entry in sectors)
                {
                    count += entry.Value.Pending.Count;
                }

                return count;
            }
        }

        /// <summary>
        /// Brings the cache up to date for this player, scanning every relevant sector this call.
        /// Idempotent at a fixed position and safe to call every frame: only sectors entering the cube
        /// are scanned, and only pending stars are re-tested.
        /// </summary>
        public void Update(in GalaxyPosition player)
        {
            Update(player, int.MaxValue);
        }

        /// <summary>
        /// Same as <see cref="Update(in GalaxyPosition)"/> but scans at most <paramref name="maxSectorsToBuild"/>
        /// sectors for the first time. The rig uses this to spread a warp over several frames; the
        /// result after enough updates is identical to one unbudgeted call.
        /// </summary>
        public void Update(in GalaxyPosition player, int maxSectorsToBuild)
        {
            if (maxSectorsToBuild < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxSectorsToBuild),
                    maxSectorsToBuild,
                    "Build budget cannot be negative.");
            }

            LastAdded = 0;
            PendingSectors = 0;
            int builtThisUpdate = 0;

            if (!initialized || !(center == player.Sector))
            {
                initialized = true;
                center = player.Sector;
                DropSectorsOutsideCube();
            }

            RelevantSectors = SectorRelevance.CountRelevant(
                player.Sector,
                player.Local,
                radius,
                viewDistance);

            for (int dx = -radius; dx <= radius; dx++)
            {
                for (int dy = -radius; dy <= radius; dy++)
                {
                    for (int dz = -radius; dz <= radius; dz++)
                    {
                        SectorCoord sector;
                        try
                        {
                            sector = player.Sector.Offset(dx, dy, dz);
                        }
                        catch (OverflowException)
                        {
                            continue;
                        }

                        // Cheapest gate first (§8): a sector that cannot hold a visible star is not
                        // scanned at all, which is what skips the 316 dead sectors and the far ones.
                        if (!SectorRelevance.CanHoldVisibleStar(
                                sector, player.Sector, player.Local, viewDistance))
                        {
                            continue;
                        }

                        SectorEntry entry;
                        if (!sectors.TryGetValue(sector, out entry))
                        {
                            if (builtThisUpdate >= maxSectorsToBuild)
                            {
                                PendingSectors++;
                                continue;
                            }

                            sectors.Add(sector, BuildSector(sector, player));
                            builtThisUpdate++;
                        }
                        else
                        {
                            PromotePending(entry, player);
                        }
                    }
                }
            }

            RebuildVisible(player);
        }

        /// <summary>All 1,000 cells of one sector: existence first, then the gates.</summary>
        private SectorEntry BuildSector(in SectorCoord sector, in GalaxyPosition player)
        {
            var entry = new SectorEntry();
            int cells = CoordinateConstants.CellsPerSectorAxis;

            for (int x = 0; x < cells; x++)
            {
                for (int y = 0; y < cells; y++)
                {
                    for (int z = 0; z < cells; z++)
                    {
                        var id = new CellId(sector, new CellCoord(x, y, z));
                        if (!StarFactory.Exists(id, seed, density))
                        {
                            continue;
                        }

                        StarData star = StarFactory.Create(id, seed);
                        if (IsPopulated(star, player))
                        {
                            Add(entry, star);
                        }
                        else
                        {
                            entry.Pending.Add(star);
                        }
                    }
                }
            }

            return entry;
        }

        /// <summary>
        /// Re-tests stars that failed a gate earlier. Removing back to front keeps the pending order
        /// and avoids a second list allocation.
        /// </summary>
        private void PromotePending(SectorEntry entry, in GalaxyPosition player)
        {
            for (int i = entry.Pending.Count - 1; i >= 0; i--)
            {
                StarData star = entry.Pending[i];
                if (!IsPopulated(star, player))
                {
                    continue;
                }

                entry.Pending.RemoveAt(i);
                Add(entry, star);
            }
        }

        /// <summary>The population rule of §8, after the sector-level cheap reject.</summary>
        private bool IsPopulated(in StarData star, in GalaxyPosition player)
        {
            int ring = star.Id.Cell.Sector.ChebyshevDistanceTo(player.Sector);
            if (!StarProgression.WithinGenerationRing(ring, star.Importance))
            {
                return false;
            }

            return StarProgression.WithinViewDistance(
                player.SqrDistanceTo(star.Position),
                CoordinateConstants.PopulationMargin * viewDistance);
        }

        private void Add(SectorEntry entry, in StarData star)
        {
            entry.Stars.Add(star);
            generated.Add(star);
            LastAdded++;
        }

        /// <summary>
        /// Discards sectors outside the cube and rebuilds the flat list from what remains. A star
        /// regenerated later is bit-identical, so this is invisible (§8 stability guarantee).
        /// </summary>
        private void DropSectorsOutsideCube()
        {
            stale.Clear();
            foreach (KeyValuePair<SectorCoord, SectorEntry> entry in sectors)
            {
                if (entry.Key.ChebyshevDistanceTo(center) > radius)
                {
                    stale.Add(entry.Key);
                }
            }

            if (stale.Count == 0)
            {
                return;
            }

            for (int i = 0; i < stale.Count; i++)
            {
                sectors.Remove(stale[i]);
            }

            stale.Clear();

            generated.Clear();
            foreach (KeyValuePair<SectorCoord, SectorEntry> entry in sectors)
            {
                generated.AddRange(entry.Value.Stars);
            }
        }

        /// <summary>
        /// Recomputed every update: the player moves continuously, so the rim of the sphere changes
        /// even when the sector does not.
        /// </summary>
        private void RebuildVisible(in GalaxyPosition player)
        {
            visible.Clear();
            for (int i = 0; i < generated.Count; i++)
            {
                StarData star = generated[i];
                if (player.SqrDistanceTo(star.Position) <= sqrViewDistance)
                {
                    visible.Add(star);
                }
            }
        }
    }
}
