namespace MySky2.Core.Galaxy
{
    /// <summary>
    /// Hash -> [0,1), the one conversion Stages 2-5 need (§7.2).
    /// </summary>
    public static class HashToUnit
    {
        /// <summary>
        /// Exact: 53 mantissa bits, and the scale factor is a power of two, so the result is
        /// precisely k/2^53 with no division and no state — identical on every platform.
        /// </summary>
        public static double FromHash(ulong h)
        {
            return (h >> 11) * (1.0 / 9007199254740992.0);
        }
    }
}
