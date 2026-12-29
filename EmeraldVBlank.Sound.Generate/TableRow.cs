namespace EmeraldVBlank.Sound.Generate;

sealed record TableRow(IReadOnlyList<FrameTimings> Frames)
{
    public const int FrameCount = 6;
}

sealed record FrameTimings(int[] Cycles, string?[] ShortDmaDelays, string?[] LongDmaDelays)
{
    public static FrameTimings Create(IEnumerable<(Timing Short, Timing Long)> timings)
    {
        var all = timings.ToArray();
        return new([.. all.Select(x => x.Short.Cycles)], [.. all.Select(x => x.Short.DmaDelays)], [.. all.Select(x => x.Long.DmaDelays)]);
    }
}
