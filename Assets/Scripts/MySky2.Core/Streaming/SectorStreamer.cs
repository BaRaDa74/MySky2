using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using MySky2.Core.Coordinates;
using MySky2.Core.Galaxy;

namespace MySky2.Core.Streaming
{
    /// <summary>
    /// The streamed neighbourhood (§9): the 11 x 11 x 11 cube of sector records around the player, and
    /// the enter/leave difference between one player sector and the next.
    ///
    /// <para>
    /// The cube is the data bound and a provable superset of the view sphere (§5.1), so every record is
    /// kept — including the 316 offsets that can never hold a visible star. Deciding what to populate is
    /// <see cref="SectorStarCache"/>'s job, and this class owns one: <see cref="Update"/> advances both,
    /// so the rig has a single call to make per frame.
    /// </para>
    ///
    /// <para>
    /// The diff never enumerates intermediate sectors: moving one sector shifts a face slice, and a
    /// teleport of any distance is still a single set difference of at most 1,331 + 1,331 entries.
    /// </para>
    /// </summary>
    public sealed class SectorStreamer
    {
        private readonly int radius;
        private readonly SectorStarCache stars;
        private readonly HashSet<SectorCoord> activeSet = new HashSet<SectorCoord>();
        private readonly HashSet<SectorCoord> targetSet = new HashSet<SectorCoord>();
        private readonly List<SectorCoord> active = new List<SectorCoord>(1331);
        private readonly List<SectorCoord> target = new List<SectorCoord>(1331);
        private readonly List<SectorCoord> entered = new List<SectorCoord>(1331);
        private readonly List<SectorCoord> left = new List<SectorCoord>(1331);
        private readonly ReadOnlyCollection<SectorCoord> activeView;

        private SectorCoord center;
        private bool initialized;

        public SectorStreamer(
            ulong galaxySeed,
            IStarDensity density,
            int radius = CoordinateConstants.SectorRadius)
        {
            if (density == null)
            {
                throw new ArgumentNullException(nameof(density));
            }

            if (radius < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(radius),
                    radius,
                    "Sector radius cannot be negative.");
            }

            this.radius = radius;
            stars = new SectorStarCache(galaxySeed, density, radius);
            activeView = new ReadOnlyCollection<SectorCoord>(active);
        }

        /// <summary>The cube half-extent in sectors.</summary>
        public int Radius { get { return radius; } }

        /// <summary>The player sector of the last update; S(0, 0, 0) before the first one.</summary>
        public SectorCoord Center { get { return center; } }

        /// <summary>Sector records in the cube: 1,331 at radius 5, unless an index overflows.</summary>
        public int ActiveCount { get { return active.Count; } }

        /// <summary>The cube as a live read-only view; ordered deterministically by the update loop.</summary>
        public IReadOnlyCollection<SectorCoord> ActiveSectors { get { return activeView; } }

        /// <summary>The population cache advanced alongside the sector set.</summary>
        public SectorStarCache Stars { get { return stars; } }

        /// <summary>
        /// Idempotent. Returns only the difference between the previous and current neighbourhood, and
        /// advances the star cache for the same player.
        /// </summary>
        public StreamDiff Update(in GalaxyPosition player)
        {
            return Update(player, int.MaxValue);
        }

        /// <summary>
        /// Same as <see cref="Update(in GalaxyPosition)"/> but caps how many sectors the star cache may
        /// scan for the first time this call, so a warp fills in over several frames instead of stalling
        /// one. The sector diff is unaffected: the cube is rebuilt in full either way.
        /// </summary>
        public StreamDiff Update(in GalaxyPosition player, int maxSectorsToBuild)
        {
            if (maxSectorsToBuild < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxSectorsToBuild),
                    maxSectorsToBuild,
                    "Build budget cannot be negative.");
            }

            if (initialized && player.Sector == center)
            {
                // The sector set cannot change without crossing a sector boundary. The population rim
                // still moves with the player, so the cache is advanced on every frame (§8).
                stars.Update(player, maxSectorsToBuild);
                return StreamDiff.Empty;
            }

            BuildTarget(player.Sector);

            entered.Clear();
            for (int i = 0; i < target.Count; i++)
            {
                SectorCoord sector = target[i];
                if (!activeSet.Contains(sector))
                {
                    entered.Add(sector);
                }
            }

            left.Clear();
            for (int i = 0; i < active.Count; i++)
            {
                SectorCoord sector = active[i];
                if (!targetSet.Contains(sector))
                {
                    left.Add(sector);
                }
            }

            active.Clear();
            active.AddRange(target);
            activeSet.Clear();
            activeSet.UnionWith(target);

            center = player.Sector;
            initialized = true;

            stars.Update(player, maxSectorsToBuild);

            return new StreamDiff(entered.ToArray(), left.ToArray());
        }

        /// <summary>
        /// Every sector within Chebyshev <see cref="radius"/> of the player sector. The 1,331 offsets are
        /// enumerated once per sector crossing; indices that would overflow int are skipped rather than
        /// wrapped, which is the only way the count can fall short of the full cube.
        /// </summary>
        private void BuildTarget(in SectorCoord centerSector)
        {
            target.Clear();
            targetSet.Clear();

            for (int dx = -radius; dx <= radius; dx++)
            {
                for (int dy = -radius; dy <= radius; dy++)
                {
                    for (int dz = -radius; dz <= radius; dz++)
                    {
                        SectorCoord sector;
                        try
                        {
                            sector = centerSector.Offset(dx, dy, dz);
                        }
                        catch (OverflowException)
                        {
                            continue;
                        }

                        target.Add(sector);
                        targetSet.Add(sector);
                    }
                }
            }
        }
    }
}
