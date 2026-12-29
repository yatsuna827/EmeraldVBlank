namespace EmeraldVBlank;

sealed record Segment(
    byte[] SoundDmaDelays,
    sbyte[] HBlankDmaDelays,
    byte[] InterruptWaits,
    byte[] InterruptDelays,
    byte[]?[] DmaDelaysAfterInterrupt,
    (int Load, int Store)[] Reads,
    int OverlapWithNext)
{
    private const int ExtraDelayWithHBlank = 4;

    public int Length => SoundDmaDelays.Length;

    public int GetDmaDelay(DmaKind kind, int offset) => kind switch
    {
        DmaKind.Sound => SoundDmaDelays[offset],
        DmaKind.HBlank => HBlankDmaDelays[offset],
        _ => SoundDmaDelays[offset] + ExtraDelayWithHBlank,
    };
}
