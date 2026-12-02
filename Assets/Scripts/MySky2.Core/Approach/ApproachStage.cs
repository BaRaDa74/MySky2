namespace MySky2.Core.Approach
{
    /// <summary>
    /// How deep into a star's gravity well the player is (stage 6). One stage serves both jobs: the
    /// speed limit reads it, and the (not yet implemented) system generation will read the same value
    /// instead of re-deriving a radius of its own.
    /// </summary>
    public enum ApproachStage
    {
        /// <summary>Outside the slowdown radius: free flight, nothing changes.</summary>
        Cruise = 0,

        /// <summary>Inside the slowdown radius: the well is braking the craft.</summary>
        Approaching = 1,

        /// <summary>Inside the capture radius: the star dominates. System generation may start here.</summary>
        Capture = 2,

        /// <summary>Inside the entry radius: the transition is ready to fire.</summary>
        Entry = 3,
    }
}
