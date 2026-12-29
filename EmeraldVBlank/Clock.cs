using EmeraldVBlank.Sound;

namespace EmeraldVBlank;

static class Clock
{
    public const int FrameCycles = 280896;
    public const int LineCycles = 1232;
    private const int VCountTime = 218 * LineCycles;
    private const int VCountCycles = 244;
    private const int LongVCountCycles = 309;
    private const int InterruptEntryCycles = 93;
    private const int InterruptExitCycles = 33;
    private const int SurfingTransferExtraCycles = 2688;

    public static int GetVCountTime(int frame, int shift) => VCountTime + FrameCycles * frame + (frame > 0 ? shift : 0);

    public static int GetVBlankTime(int frame, int shift) => FrameCycles * (frame + 1) + shift;

    public static int GetVCountCycles(SoundUpdates sound, int frame) => sound.IsLong(frame) ? LongVCountCycles : VCountCycles;

    public static int PassFirstVBlank(Spot spot, SaveState save, SoundFrame sound, (int Wait, Segment? Remainder) phase, ref DmaSchedule dma)
    {
        var time = PassIdle(0, phase.Wait, ref dma);
        var isSurfing = spot.Area.IsWater && spot.Song != Song.Underwater;
        var transfers = spot.NearbyObjects + (isSurfing ? 1 : 0);
        var extraCycles = (isSurfing ? SurfingTransferExtraCycles : 0) + spot.Area.GetTileCycles(spot.Song);
        time = PassVBlank(time, extraCycles, Timing.VBlank.GetFirst(spot.Area.IsDark, transfers), sound, ref dma);
        if (phase.Remainder is { } remainder) time = PassSegment(time, remainder, ref dma);
        return PassSegment(time, save.IsLButtonA ? Timing.VBlank.LoopWithLButtonA : Timing.VBlank.Loop, ref dma);
    }

    public static int PassLaterVBlank(int time, bool isDark, SoundFrame sound, ref DmaSchedule dma)
        => PassVBlank(time, 0, [Timing.VBlank.GetLater(isDark)], sound, ref dma);

    private static int PassVBlank(int time, int extraCycles, IEnumerable<Segment> before, SoundFrame sound, ref DmaSchedule dma)
    {
        time = PassIdle(time, InterruptEntryCycles + extraCycles, ref dma);
        foreach (var segment in before) time = PassSegment(time, segment, ref dma);
        time = PassSound(time, sound, ref dma);
        time = PassSegment(time, Timing.VBlank.After, ref dma);
        return PassIdle(time, InterruptExitCycles, ref dma);
    }

    private static int PassIdle(int time, int cycles, ref DmaSchedule dma)
    {
        for (time += cycles; dma.NextTime < time; dma.MoveNext()) time += dma.NextCycles;
        return time;
    }

    private static int PassSegment(int time, Segment segment, ref DmaSchedule dma)
    {
        for (; dma.NextTime - time < segment.Length; dma.MoveNext()) time += segment.GetDmaDelay(dma.NextKind, dma.NextTime - time);
        return time + segment.Length;
    }

    private static int PassSound(int time, SoundFrame sound, ref DmaSchedule dma)
    {
        for (; dma.NextTime - time < sound.Cycles; dma.MoveNext())
        {
            time += dma.NextKind == DmaKind.Sound ? sound.GetDmaDelay(dma.NextTime - time) : dma.NextCycles;
        }
        return time + sound.Cycles;
    }
}
