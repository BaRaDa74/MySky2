namespace MySky2.Core.Galaxy
{
    /// <summary>
    /// Placeholder spectral class (decision 25, §7.5). An enum rather than a bare int: it is the one
    /// star property that CellCoord-style range validation cannot reach.
    /// </summary>
    public enum SpectralClass : byte
    {
        M = 0,
        K = 1,
        G = 2,
        F = 3,
        A = 4,
    }
}
