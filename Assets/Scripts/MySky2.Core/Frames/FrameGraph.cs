using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using MySky2.Core.Coordinates;

namespace MySky2.Core.Frames
{
    /// <summary>
    /// The registered frames and the conversions between them (§10.1). Every frame has exactly one
    /// placement in its parent, so the graph is a tree rooted at <see cref="FrameKind.Galaxy"/>.
    ///
    /// <para>
    /// A conversion walks the tree once: up from the source to the deepest common ancestor, then down
    /// to the target. For the three-level prototype that is the same path as converting through the
    /// galaxy, but the helper is what keeps the code honest for deeper chains.
    /// </para>
    /// </summary>
    public sealed class FrameGraph
    {
        private readonly Dictionary<FrameKind, CoordinateFrame> frames =
            new Dictionary<FrameKind, CoordinateFrame>();

        public int Count { get { return frames.Count; } }

        /// <summary>
        /// Registers a frame. A parent must already be registered, which also makes cycles
        /// impossible; the galaxy frame must be the only root and must be a true identity.
        /// </summary>
        public void Register(in CoordinateFrame frame)
        {
            if (frames.ContainsKey(frame.Kind))
            {
                throw new ArgumentException("Frame " + frame.Kind + " is already registered.", nameof(frame));
            }

            if (frame.Kind == FrameKind.Galaxy)
            {
                if (frame.Parent.HasValue)
                {
                    throw new ArgumentException("The galaxy frame cannot have a parent.", nameof(frame));
                }

                if (frame.ChildUnitsPerParentUnit != 1.0 ||
                    !(frame.OriginInParent == Vec3d.Zero) ||
                    !(frame.RotationInParent == Quatd.Identity))
                {
                    throw new ArgumentException(
                        "The galaxy frame must be the identity: zero origin, identity rotation, 1:1 scale.",
                        nameof(frame));
                }
            }
            else if (!frame.Parent.HasValue)
            {
                throw new ArgumentException("Only the galaxy frame may be a root.", nameof(frame));
            }
            else if (!frames.ContainsKey(frame.Parent.Value))
            {
                throw new ArgumentException(
                    "Parent " + frame.Parent.Value + " must be registered before " + frame.Kind + ".",
                    nameof(frame));
            }

            frames.Add(frame.Kind, frame);
        }

        public bool Contains(FrameKind kind)
        {
            return frames.ContainsKey(kind);
        }

        public bool TryGet(FrameKind kind, out CoordinateFrame frame)
        {
            return frames.TryGetValue(kind, out frame);
        }

        public CoordinateFrame Get(FrameKind kind)
        {
            CoordinateFrame frame;
            if (!frames.TryGetValue(kind, out frame))
            {
                throw new KeyNotFoundException("Frame " + kind + " is not registered.");
            }

            return frame;
        }

        /// <summary>Child space to parent space: <c>O + R * (p / s)</c>.</summary>
        public Vec3d ConvertToParent(FrameKind from, in Vec3d childPosition)
        {
            CoordinateFrame frame = Get(from);
            if (!frame.Parent.HasValue)
            {
                throw new InvalidOperationException("The galaxy frame has no parent to convert into.");
            }

            return frame.OriginInParent +
                   frame.RotationInParent.Rotate(childPosition / frame.ChildUnitsPerParentUnit);
        }

        /// <summary>Exact inverse of <see cref="ConvertToParent"/>: <c>R^-1 * (p - O) * s</c>.</summary>
        public Vec3d ConvertFromParent(FrameKind from, in Vec3d parentPosition)
        {
            CoordinateFrame frame = Get(from);
            if (!frame.Parent.HasValue)
            {
                throw new InvalidOperationException("The galaxy frame has no parent to convert from.");
            }

            return frame.RotationInParent.Inverse.Rotate(parentPosition - frame.OriginInParent) *
                   frame.ChildUnitsPerParentUnit;
        }

        /// <summary>Converts a position between any two registered frames.</summary>
        public Vec3d Convert(FrameKind from, FrameKind to, in Vec3d position)
        {
            var ascent = new List<FrameKind>(4);
            var descent = new List<FrameKind>(4);
            BuildPath(from, to, ascent, descent);

            Vec3d result = position;
            for (int i = 0; i < ascent.Count - 1; i++)
            {
                result = ConvertToParent(ascent[i], result);
            }

            // descent is already ordered ancestor's child -> target, so it is applied forwards.
            for (int i = 0; i < descent.Count; i++)
            {
                result = ConvertFromParent(descent[i], result);
            }

            return result;
        }

        /// <summary>
        /// Re-expresses a rotation in another frame's axes. The physical facing is preserved: applying
        /// the result in <paramref name="to"/> points the same way as applying
        /// <paramref name="rotation"/> in <paramref name="from"/>.
        /// </summary>
        public Quatd ConvertOrientation(FrameKind from, FrameKind to, in Quatd rotation)
        {
            Quatd fromToGalaxy = RotationToGalaxy(from);
            Quatd toToGalaxy = RotationToGalaxy(to);

            return (toToGalaxy.Inverse * fromToGalaxy * rotation).Normalized;
        }

        /// <summary>The rotation that takes a direction in <paramref name="kind"/>'s axes to galaxy axes.</summary>
        public Quatd RotationToGalaxy(FrameKind kind)
        {
            Quatd total = Quatd.Identity;
            FrameKind? current = kind;

            while (current.HasValue)
            {
                CoordinateFrame frame = Get(current.Value);
                total = frame.RotationInParent * total;
                current = frame.Parent;
            }

            return total.Normalized;
        }

        /// <summary>
        /// The chain from <paramref name="from"/> up to the deepest common ancestor and down to
        /// <paramref name="to"/>, both endpoints included. One frame alone when they are the same.
        /// </summary>
        public IReadOnlyList<FrameKind> DeepestCommonAncestorPath(FrameKind from, FrameKind to)
        {
            var ascent = new List<FrameKind>(4);
            var descent = new List<FrameKind>(4);
            BuildPath(from, to, ascent, descent);

            var path = new List<FrameKind>(ascent.Count + descent.Count);
            path.AddRange(ascent);
            for (int i = 0; i < descent.Count; i++)
            {
                path.Add(descent[i]);
            }

            return new ReadOnlyCollection<FrameKind>(path);
        }

        /// <summary>
        /// Fills <paramref name="ascent"/> with from..ancestor (inclusive) and <paramref name="descent"/>
        /// with the ancestor's child..to (inclusive), so the descent is applied in reverse.
        /// </summary>
        private void BuildPath(FrameKind from, FrameKind to, List<FrameKind> ascent, List<FrameKind> descent)
        {
            List<FrameKind> fromChain = ChainToGalaxy(from);
            List<FrameKind> toChain = ChainToGalaxy(to);

            int ancestorIndex = 0;
            for (int i = 0; i < fromChain.Count; i++)
            {
                if (toChain.Contains(fromChain[i]))
                {
                    ancestorIndex = i;
                    break;
                }
            }

            for (int i = 0; i <= ancestorIndex; i++)
            {
                ascent.Add(fromChain[i]);
            }

            int toAncestorIndex = toChain.IndexOf(fromChain[ancestorIndex]);
            for (int i = toAncestorIndex - 1; i >= 0; i--)
            {
                descent.Add(toChain[i]);
            }
        }

        /// <summary>This frame, then its parent, and so on up to and including the galaxy frame.</summary>
        private List<FrameKind> ChainToGalaxy(FrameKind kind)
        {
            var chain = new List<FrameKind>(4);
            FrameKind? current = kind;

            while (current.HasValue)
            {
                chain.Add(current.Value);
                current = Get(current.Value).Parent;
            }

            return chain;
        }
    }
}
