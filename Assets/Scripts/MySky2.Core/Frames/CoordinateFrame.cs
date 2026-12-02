using System;
using MySky2.Core.Coordinates;

namespace MySky2.Core.Frames
{
    /// <summary>
    /// One scale space and its placement inside its parent (§10.1):
    /// <c>p_parent = OriginInParent + RotationInParent * (p_child / ChildUnitsPerParentUnit)</c>.
    ///
    /// <para>
    /// The scale is deliberately not 1 for the planet frame: a 1:1 planet frame would make the
    /// reversibility tests pass trivially and prove nothing.
    /// </para>
    /// </summary>
    public readonly struct CoordinateFrame
    {
        public readonly FrameKind Kind;
        public readonly FrameKind? Parent;
        public readonly Vec3d OriginInParent;
        public readonly Quatd RotationInParent;
        public readonly double ChildUnitsPerParentUnit;

        public CoordinateFrame(
            FrameKind kind,
            FrameKind? parent,
            in Vec3d originInParent,
            in Quatd rotationInParent,
            double childUnitsPerParentUnit)
        {
            if (double.IsNaN(childUnitsPerParentUnit) ||
                double.IsInfinity(childUnitsPerParentUnit) ||
                childUnitsPerParentUnit <= 0.0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(childUnitsPerParentUnit),
                    childUnitsPerParentUnit,
                    "A frame's scale must be finite and positive.");
            }

            if (double.IsNaN(originInParent.X) || double.IsInfinity(originInParent.X) ||
                double.IsNaN(originInParent.Y) || double.IsInfinity(originInParent.Y) ||
                double.IsNaN(originInParent.Z) || double.IsInfinity(originInParent.Z))
            {
                throw new ArgumentException("Frame origin must be finite.", nameof(originInParent));
            }

            double rotationLength = rotationInParent.Length;
            if (Math.Abs(rotationLength - 1.0) > 1e-9)
            {
                throw new ArgumentException(
                    "Frame rotation must be unit length; got length " + rotationLength + ".",
                    nameof(rotationInParent));
            }

            Kind = kind;
            Parent = parent;
            OriginInParent = originInParent;
            RotationInParent = rotationInParent;
            ChildUnitsPerParentUnit = childUnitsPerParentUnit;
        }

        /// <summary>The root frame: no parent, no offset, no rotation, 1:1 scale.</summary>
        public static CoordinateFrame Galaxy
        {
            get { return new CoordinateFrame(FrameKind.Galaxy, null, Vec3d.Zero, Quatd.Identity, 1.0); }
        }
    }
}
