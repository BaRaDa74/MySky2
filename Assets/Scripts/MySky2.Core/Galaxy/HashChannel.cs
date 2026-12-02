namespace MySky2.Core.Galaxy
{
    /// <summary>
    /// One named constant per star property (§7.3). Each property is hashed from its own channel, so
    /// adding a property later cannot perturb any existing one. Existing values are stable forever:
    /// append new constants, never renumber.
    /// </summary>
    public static class HashChannel
    {
        public const ulong Existence = 0x01;
        public const ulong PositionX = 0x02;
        public const ulong PositionY = 0x03;
        public const ulong PositionZ = 0x04;
        public const ulong Importance = 0x05;
        public const ulong Radius = 0x06;
        public const ulong SpectralClass = 0x07;
    }
}
