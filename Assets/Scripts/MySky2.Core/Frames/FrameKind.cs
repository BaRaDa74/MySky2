namespace MySky2.Core.Frames
{
    /// <summary>
    /// The three scale spaces of the prototype (§10.1). Values are explicit because they identify
    /// frames in scene data and must never shift.
    /// </summary>
    public enum FrameKind
    {
        Galaxy = 0,
        StarSystem = 1,
        Planet = 2,

        /// <summary>
        /// The flat surface space around one landing point (spec: landing-spec.md §2): origin on
        /// the ground, +Y along the surface normal, 1:1 with the system's units.
        /// </summary>
        Surface = 3,
    }
}
