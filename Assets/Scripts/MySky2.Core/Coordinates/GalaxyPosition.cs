using System;
using System.Globalization;

namespace MySky2.Core.Coordinates
{
    /// <summary>
    /// A galaxy position: an int sector plus a double local offset inside that sector, with the
    /// invariant 0 &lt;= Local &lt; 1000 on every axis. Mutation is only ever via <see cref="Offset"/>,
    /// so the invariant cannot be broken from outside.
    /// </summary>
    public struct GalaxyPosition : IEquatable<GalaxyPosition>
    {
        public SectorCoord Sector { get; private set; }

        /// <summary>Sector-local offset, always normalised to [0, 1000) on every axis.</summary>
        public Vec3d Local { get; private set; }

        public GalaxyPosition(SectorCoord sector, in Vec3d local)
        {
            this = default;
            Sector = sector;
            Local = local;
            Normalize();
        }

        public static GalaxyPosition FromAbsolute(double x, double y, double z)
        {
            int sx, sy, sz;
            double lx, ly, lz;
            SectorMath.SplitAbsolute(x, out sx, out lx);
            SectorMath.SplitAbsolute(y, out sy, out ly);
            SectorMath.SplitAbsolute(z, out sz, out lz);
            return new GalaxyPosition(new SectorCoord(sx, sy, sz), new Vec3d(lx, ly, lz));
        }

        public static GalaxyPosition FromAbsolute(in Vec3d absoluteUnits)
        {
            return FromAbsolute(absoluteUnits.X, absoluteUnits.Y, absoluteUnits.Z);
        }

        /// <summary>Sector origin plus local offset, computed in double.</summary>
        public Vec3d ToAbsoluteUnits()
        {
            double size = CoordinateConstants.SectorSize;
            return new Vec3d(
                (double)Sector.X * size + Local.X,
                (double)Sector.Y * size + Local.Y,
                (double)Sector.Z * size + Local.Z);
        }

        /// <summary>
        /// other - this. The only place this arithmetic exists: distance, and every later frame
        /// conversion, route through it. Each int is widened to double before subtracting and
        /// multiplying, which keeps the result exact for coordinate differences below 2^53 units.
        /// </summary>
        public Vec3d DeltaTo(in GalaxyPosition other)
        {
            double size = CoordinateConstants.SectorSize;
            return new Vec3d(
                ((double)other.Sector.X - (double)Sector.X) * size + (other.Local.X - Local.X),
                ((double)other.Sector.Y - (double)Sector.Y) * size + (other.Local.Y - Local.Y),
                ((double)other.Sector.Z - (double)Sector.Z) * size + (other.Local.Z - Local.Z));
        }

        /// <summary>
        /// Squared distance — the default for every limit test (§6.5). Cheaper (no sqrt per star per
        /// frame) and more exact, because the radius itself is never rounded.
        /// </summary>
        public double SqrDistanceTo(in GalaxyPosition other)
        {
            return DeltaTo(other).SqrLength;
        }

        /// <summary>Distance for display and logging only; culling uses <see cref="SqrDistanceTo"/>.</summary>
        public double DistanceTo(in GalaxyPosition other)
        {
            return Math.Sqrt(SqrDistanceTo(other));
        }

        /// <summary>Returns this position moved by a delta, normalised into sector + local.</summary>
        public GalaxyPosition Offset(in Vec3d delta)
        {
            return new GalaxyPosition(Sector, Local + delta);
        }

        public SectorCoord SectorAt(int dx, int dy, int dz)
        {
            return Sector.Offset(dx, dy, dz);
        }

        private void Normalize()
        {
            int sx = Sector.X;
            int sy = Sector.Y;
            int sz = Sector.Z;
            double lx = Local.X;
            double ly = Local.Y;
            double lz = Local.Z;

            NormalizeAxis(ref sx, ref lx);
            NormalizeAxis(ref sy, ref ly);
            NormalizeAxis(ref sz, ref lz);

            Sector = new SectorCoord(sx, sy, sz);
            Local = new Vec3d(lx, ly, lz);
        }

        /// <summary>
        /// Carries whole sectors out of one local axis. Math.Floor is mandatory: integer division
        /// truncates toward zero, so -0.5 / 1000 would give 0 instead of -1 (§6.4).
        /// </summary>
        private static void NormalizeAxis(ref int sector, ref double local)
        {
            if (double.IsNaN(local) || double.IsInfinity(local))
            {
                throw new ArgumentException("GalaxyPosition local axis must be finite.", "local");
            }

            if (local < 0.0 || local >= CoordinateConstants.SectorSize)
            {
                double shift = Math.Floor(local / CoordinateConstants.SectorSize);
                double shiftedSector = sector + shift;
                if (shiftedSector < int.MinValue || shiftedSector > int.MaxValue)
                {
                    throw new OverflowException("Sector index overflowed int while normalising a position.");
                }

                sector = (int)shiftedSector;
                local -= shift * CoordinateConstants.SectorSize;
            }

            if (local == 0.0)
            {
                local = 0.0; // -0.0 -> +0.0; keeps the invariant canonical and the HUD readable
            }

            if (!(local >= 0.0 && local < CoordinateConstants.SectorSize))
            {
                throw new InvalidOperationException(
                    "GalaxyPosition normalisation failed to produce a local offset in [0, 1000).");
            }
        }

        // Equality is exact, with no normalisation call: the constructor invariant already makes every
        // position canonical, so a given absolute point has exactly one (Sector, Local) pair.
        public static bool operator ==(in GalaxyPosition a, in GalaxyPosition b)
        {
            return a.Sector == b.Sector && a.Local == b.Local;
        }

        public static bool operator !=(in GalaxyPosition a, in GalaxyPosition b)
        {
            return !(a == b);
        }

        public bool Equals(GalaxyPosition other)
        {
            return Sector == other.Sector && Local == other.Local;
        }

        public override bool Equals(object other)
        {
            return other is GalaxyPosition && Equals((GalaxyPosition)other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                ulong h = HashMix.Mix64((ulong)(uint)Sector.GetHashCode());
                h = HashMix.Mix64(h ^ (ulong)(uint)Local.GetHashCode());
                return (int)(h ^ (h >> 32));
            }
        }

        public override string ToString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0} + ({1:F2}, {2:F2}, {3:F2})",
                Sector,
                Local.X,
                Local.Y,
                Local.Z);
        }
    }
}
