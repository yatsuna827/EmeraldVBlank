using System.Collections.Immutable;

namespace EmeraldVBlank.Sound;

public readonly record struct DmaDelayRange(int Start, ImmutableArray<byte> Delays);

public readonly record struct SoundFrame(int Cycles, ImmutableArray<DmaDelayRange> DmaDelays = default)
{
    internal const int DefaultDmaDelay = 18;
    private const int MixingStartLimit = 26800;

    public int GetDmaDelay(int offset)
    {
        if (DmaDelays.IsDefaultOrEmpty) return DefaultDmaDelay;

        foreach (var (start, delays) in DmaDelays)
        {
            if (offset >= start && offset < start + delays.Length) return delays[offset - start];
        }
        return offset >= MixingStartLimit ? DefaultDmaDelay : throw new InvalidOperationException($"音のDMAの位置 {offset} がテーブルの範囲に入っていない");
    }
}
