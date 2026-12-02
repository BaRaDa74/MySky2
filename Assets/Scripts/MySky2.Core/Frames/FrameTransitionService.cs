using System;
using MySky2.Core.Coordinates;

namespace MySky2.Core.Frames
{
    /// <summary>
    /// Re-expresses the player in another frame (§10.2). The logical position and orientation are
    /// preserved; the rendered scale may snap, which is accepted because graphics are out of scope.
    /// </summary>
    public sealed class FrameTransitionService
    {
        private readonly FrameGraph graph;

        public FrameTransitionService(FrameGraph graph)
        {
            if (graph == null)
            {
                throw new ArgumentNullException(nameof(graph));
            }

            this.graph = graph;
        }

        public FrameGraph Graph { get { return graph; } }

        /// <summary>
        /// Returns false and leaves <paramref name="result"/> equal to <paramref name="current"/> when
        /// either frame is unknown; nothing is ever half-converted.
        /// </summary>
        public bool TryTransition(in PlayerState current, FrameKind target, out PlayerState result)
        {
            if (!graph.Contains(current.Frame) || !graph.Contains(target))
            {
                result = current;
                return false;
            }

            if (current.Frame == target)
            {
                result = current;
                return true;
            }

            result = new PlayerState(
                target,
                graph.Convert(current.Frame, target, current.LocalPosition),
                graph.ConvertOrientation(current.Frame, target, current.Orientation));
            return true;
        }
    }
}
