using MySky2.Core.Galaxy;

namespace MySky2.Core.Approach
{
    /// <summary>
    /// The nearest star and how close the player is to it (stage 6). The star's identity is carried,
    /// not just its distance: generation needs to know <em>which</em> system to build, and the render
    /// buffer deliberately dropped that information when it shrank to one <c>float4</c>.
    ///
    /// <para>
    /// There is no star in range most of the time, so use <see cref="None"/> rather than
    /// <c>default(StarApproach)</c>: a default struct reports <see cref="SpeedFraction"/> 0, which
    /// would stop the craft dead.
    /// </para>
    /// </summary>
    public readonly struct StarApproach
    {
        /// <summary>False when the streamed neighbourhood holds no stars at all.</summary>
        public readonly bool HasStar;

        /// <summary>Identity of the nearest star; only meaningful when <see cref="HasStar"/>.</summary>
        public readonly StarId Star;

        /// <summary>Distance to that star in galaxy units; 0 when there is no star.</summary>
        public readonly double Distance;

        public readonly ApproachStage Stage;

        /// <summary>Speed cap as a fraction of the craft's base speed, in (0, 1].</summary>
        public readonly float SpeedFraction;

        public StarApproach(in StarId star, double distance, ApproachStage stage, float speedFraction)
        {
            HasStar = true;
            Star = star;
            Distance = distance;
            Stage = stage;
            SpeedFraction = speedFraction;
        }

        private StarApproach(bool hasStar)
        {
            HasStar = hasStar;
            Star = default(StarId);
            Distance = 0.0;
            Stage = ApproachStage.Cruise;
            SpeedFraction = 1f;
        }

        /// <summary>No star in range: free flight.</summary>
        public static StarApproach None
        {
            get { return new StarApproach(false); }
        }

        /// <summary>True inside the entry radius: the point where a system would be entered.</summary>
        public bool EntryReady
        {
            get { return HasStar && Stage == ApproachStage.Entry; }
        }
    }
}
