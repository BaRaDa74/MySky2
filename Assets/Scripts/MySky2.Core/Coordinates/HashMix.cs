namespace MySky2.Core.Coordinates
{
    /// <summary>
    /// The one deterministic 64-bit mixer the core uses. This is the SplitMix64 finaliser, a
    /// bijection on 64 bits, so it can never introduce a collision. It is deliberately not
    /// <see cref="System.HashCode"/>: that type draws a random per-process seed, which makes hashes
    /// unreproducible in logs and debuggers for no benefit.
    /// </summary>
    internal static class HashMix
    {
        public static ulong Mix64(ulong z)
        {
            unchecked
            {
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }
    }
}
