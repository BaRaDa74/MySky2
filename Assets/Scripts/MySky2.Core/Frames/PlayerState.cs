using MySky2.Core.Coordinates;

namespace MySky2.Core.Frames
{
    /// <summary>
    /// The player expressed in one frame (§10.1). Position and orientation are in that frame's units;
    /// a transition re-expresses both, it does not move the player.
    /// </summary>
    public readonly struct PlayerState
    {
        public readonly FrameKind Frame;
        public readonly Vec3d LocalPosition;
        public readonly Quatd Orientation;

        public PlayerState(FrameKind frame, in Vec3d localPosition, in Quatd orientation)
        {
            Frame = frame;
            LocalPosition = localPosition;
            Orientation = orientation;
        }
    }
}
