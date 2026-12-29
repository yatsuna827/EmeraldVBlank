namespace EmeraldVBlank.Sound.Generate;

readonly record struct Timing(int Cycles, string? DmaDelays);

sealed class SoundTimer
{
    public const int DefaultDmaDelay = 18;
    public const int LongUpdateDifference = -4;

    private const string Digits = "0123456789abcdefghijklmnopqrstuvwxyz";

    private static readonly TimingEvent[] _shortEnding =
    [
        TimingEvent.Fetch, TimingEvent.AccessIwram, TimingEvent.Idle1, TimingEvent.Fetch, TimingEvent.Fetch, TimingEvent.Fetch,
        TimingEvent.Idle1, TimingEvent.Fetch, TimingEvent.Fetch, TimingEvent.AccessIwram, TimingEvent.Fetch, TimingEvent.AccessRom32,
        TimingEvent.Idle1, TimingEvent.Fetch, TimingEvent.AccessRom32, TimingEvent.Idle1,
    ];

    private static readonly TimingEvent[] _longEnding =
    [
        TimingEvent.Jump, TimingEvent.AccessIwram, TimingEvent.Fetch, TimingEvent.AccessRom32,
        TimingEvent.Idle1, TimingEvent.Fetch, TimingEvent.AccessRom32, TimingEvent.Idle1,
    ];

    private readonly record struct Position(int State, int Time);

    private readonly record struct Ending(TimingEvent[] Events, Position[] Positions, int Cycles)
    {
        public int MixingStart => Positions[^1].Time;
    }

    private readonly PrefetchTable _table = new();
    private Position[] _positions = [];

    public static byte ToDelay(char digit) => (byte)Digits.IndexOf(digit);

    public (Timing Short, Timing Long) Measure(ReadOnlySpan<TimingEvent> events, int mixingCycles, IReadOnlyList<DmaRange> ranges)
    {
        var isLong = events.EndsWith(_longEnding);
        if (!isLong && !events.EndsWith(_shortEnding)) throw new InvalidOperationException("SoundMainの終わり方が想定と違う");

        var common = events[..^(isLong ? _longEnding : _shortEnding).Length];
        if (_positions.Length <= common.Length) _positions = new Position[2 * common.Length + 1];
        var positions = _positions.AsSpan(0, common.Length + 1);
        PassAll(common, positions, new(_table.GetIndex(PrefetchState.AtStartOfSound), 0));

        Ending[] endings = [CreateEnding(positions[^1], _shortEnding, mixingCycles), CreateEnding(positions[^1], _longEnding, mixingCycles)];
        if (endings[1].Cycles - endings[0].Cycles != LongUpdateDifference) throw new InvalidOperationException("長い更新との差が想定と違う");

        var delays = GetDelays(common, positions, endings, mixingCycles, ranges);
        return (CreateTiming(endings[0], delays[0], ranges), CreateTiming(endings[1], delays[1], ranges));
    }

    private void PassAll(ReadOnlySpan<TimingEvent> events, Span<Position> positions, Position start)
    {
        var (state, time) = positions[0] = start;
        for (var i = 0; i < events.Length; i++)
        {
            var step = _table.Pass(state, events[i]);
            state = step.Next;
            time += step.Cycles;
            positions[i + 1] = new(state, time);
        }
    }

    private Ending CreateEnding(Position start, TimingEvent[] events, int mixingCycles)
    {
        var positions = new Position[events.Length + 1];
        PassAll(events, positions, start);
        var (index, time) = positions[^1];
        if (time >= DmaRanges.MixingStartLimit) throw new InvalidOperationException($"ミキシングの始まりが遅い {time}");

        var state = _table.GetState(index, time);
        state.PassMixing(mixingCycles);
        return new(events, positions, state.Time);
    }

    private static Timing CreateTiming(Ending ending, char[] delays, IReadOnlyList<DmaRange> ranges)
    {
        var isDefault = ranges.All(x => ending.MixingStart < x.Start) || !delays.AsSpan().ContainsAnyExcept(Digits[DefaultDmaDelay]);
        return new(ending.Cycles, isDefault ? null : new(delays));
    }

    private char[][] GetDelays(ReadOnlySpan<TimingEvent> common, ReadOnlySpan<Position> positions, Ending[] endings, int mixingCycles, IReadOnlyList<DmaRange> ranges)
    {
        var delays = Array.ConvertAll(endings, _ => new char[ranges.Sum(x => x.Length)]);
        var lastMixingStart = endings.Max(x => x.MixingStart);
        var offset = 0;
        foreach (var range in ranges)
        {
            var index = 0;
            int? previousStart = null;
            for (var time = range.Start; time < range.Start + range.Length; time++, offset++)
            {
                if (time > lastMixingStart)
                {
                    foreach (var x in delays) x[offset] = Digits[DefaultDmaDelay];
                    continue;
                }

                while (index < common.Length && positions[index + 1].Time < time) index++;
                var state = _table.GetState(positions[index].State, positions[index].Time);
                state.SetDma(time);
                var next = PassUntilDma(ref state, common, index);
                if (state.HasPassedDma && state.DmaStart == previousStart)
                {
                    foreach (var x in delays) x[offset] = x[offset - 1];
                    continue;
                }

                previousStart = state.HasPassedDma ? state.DmaStart : null;
                for (var i = 0; i < endings.Length; i++) delays[i][offset] = ToDigit(GetDelay(state, common[next..], positions[next..], endings[i], mixingCycles));
            }
        }
        return delays;
    }

    private int GetDelay(PrefetchState state, ReadOnlySpan<TimingEvent> common, ReadOnlySpan<Position> positions, Ending ending, int mixingCycles)
    {
        var hasPassedInCommon = state.HasPassedDma;
        var next = hasPassedInCommon ? 0 : PassUntilDma(ref state, ending.Events, 0);
        if (state.HasPassedDma)
        {
            var position = new Position(_table.GetIndex(state), state.Time);
            if (hasPassedInCommon && PassUntilMerged(ref position, common, positions) is { } delay) return delay;
            if (PassUntilMerged(ref position, ending.Events.AsSpan(next), ending.Positions.AsSpan(next)) is { } delayInEnding) return delayInEnding;

            state = _table.GetState(position.State, position.Time);
        }

        state.PassMixing(mixingCycles);
        return state.Time - ending.Cycles;
    }

    private static int PassUntilDma(ref PrefetchState state, ReadOnlySpan<TimingEvent> events, int start)
    {
        var next = start;
        while (next < events.Length && !state.HasPassedDma) state.Pass(events[next++]);
        return next;
    }

    private int? PassUntilMerged(ref Position position, ReadOnlySpan<TimingEvent> events, ReadOnlySpan<Position> positions)
    {
        for (var i = 0; ; i++)
        {
            if (position.State == positions[i].State) return position.Time - positions[i].Time;
            if (i == events.Length) return null;

            var step = _table.Pass(position.State, events[i]);
            position = new(step.Next, position.Time + step.Cycles);
        }
    }

    private static char ToDigit(int delay)
        => delay >= 0 && delay < Digits.Length ? Digits[delay] : throw new InvalidOperationException($"DMAの遅れが想定の範囲に無い {delay}");
}
