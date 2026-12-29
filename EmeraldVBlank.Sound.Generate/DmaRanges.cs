namespace EmeraldVBlank.Sound.Generate;

readonly record struct DmaRange(int Start, int Length);

sealed record DmaRanges(IReadOnlyList<DmaRange> First, IReadOnlyList<DmaRange> Later)
{
    public const int MixingStartLimit = 26800;

    private const int DmaInterval = 20064;
    private const int FirstDmaTime = 13845;
    private const int DmaTimeVariations = 2;
    private const int MaxDmaDelay = 23;
    private const int MinWait = 1;
    private const int MaxWait = 9;
    private const int InterruptEntryCycles = 93;
    private const int VBlankCycles = 6669;
    private const int DarkCycles = 187;
    private const int TransferStartCycles = 3;
    private const int TransferCycles = 1073;
    private const int SurfingTransferCycles = 3761;
    private const int LaterEnd = 7200;
    private const int LaterStartInBright = 6980;

    public static DmaRanges Get(SongSettings settings)
    {
        var laterStart = LaterStartInBright - (settings.VBlankPatterns.Any(x => x.IsDark) ? DarkCycles : 0);
        return new(GetFirst(settings), [new(laterStart, LaterEnd - laterStart)]);
    }

    private static DmaRange[] GetFirst(SongSettings settings)
        => [.. Merge(settings.VBlankPatterns.SelectMany(GetVBlankCycles).SelectMany(GetRanges).OrderBy(x => x.Start))];

    private static IEnumerable<int> GetVBlankCycles(VBlankPattern pattern)
        => Enumerable.Range(0, pattern.MaxObjects + 1).Select(objects => VBlankCycles
            + (pattern.IsDark ? DarkCycles : 0)
            + (objects > 0 || pattern.IsSurfing ? TransferStartCycles : 0)
            + (pattern.IsSurfing ? SurfingTransferCycles : 0)
            + TransferCycles * objects
            + pattern.TileCycles);

    private static List<DmaRange> Merge(IEnumerable<DmaRange> ordered)
    {
        var merged = new List<DmaRange>();
        foreach (var range in ordered)
        {
            if (merged is [.., var last] && range.Start < last.Start + last.Length)
                merged[^1] = last with { Length = Math.Max(last.Length, range.Start + range.Length - last.Start) };
            else merged.Add(range);
        }
        return merged;
    }

    private static IEnumerable<DmaRange> GetRanges(int vblankCycles)
    {
        const int Variations = DmaTimeVariations + MaxWait - MinWait;
        var first = FirstDmaTime - InterruptEntryCycles - MaxWait - vblankCycles;
        if (first + 2 * (DmaInterval - MaxDmaDelay) < MixingStartLimit) throw new InvalidOperationException($"VBlankの処理が長い {vblankCycles}");

        return new DmaRange[]
            {
                new(first, Variations),
                new(first + DmaInterval - MaxDmaDelay, Variations + MaxDmaDelay),
            }
            .Where(x => x.Start + x.Length > 0 && x.Start < MixingStartLimit)
            .Select(x => x.Start >= 0 ? x : new(0, x.Start + x.Length));
    }
}
