using System.IO.Hashing;

namespace EmeraldVBlank.Sound.Generate;

sealed class UpdateSimulator
{
    public const int CounterCount = 15;

    private const int RowsAtOnce = 16;
    private const ulong CounterHashFactor = 0x9E3779B97F4A7C15;
    private const int AllCounters = (1 << CounterCount) - 1;
    private const int EwramStart = 0x38080;
    private const int EwramEnd = 0x38090;

    private static readonly Range[] _stateRanges = [0x1338..0x1A00, 0x5B60..0x5BA0, 0x6120..0x62C0, 0x70D0..0x71C0, 0x7240..0x73C0, 0x7480..0x7600];
    private static readonly Range[] _workRanges = [0x1300..0x1338, 0x6470..0x70D0, 0x7D00..0x8000];
    private static readonly Range _soundRegisters = 0x60..0xB0;
    private static readonly Range[] _parts =
    [
        .. _stateRanges.Select(x => Shift(x, GbaMemory.IwramIndex)),
        Shift(_soundRegisters, GbaMemory.IoIndex),
        EwramStart..EwramEnd,
    ];
    private static readonly CounterGroup[] _measuredGroups = [new(5, AllCounters & ~0b11, SameIfUnused: 0b10), new(1, 0b10), new(0, 0b01)];
    private static readonly CounterGroup[] _advancedGroups = [new(5, AllCounters & ~0b10, SameIfUnused: 0b10), new(1, 0b10)];

    private readonly record struct CounterGroup(int Representative, int Counters, int SameIfUnused = 0);

    private readonly record struct State(byte[] Memory, int Counters);

    private readonly SongSettings _settings;
    private readonly SoundDriver _driver;
    private readonly SoundTimer _timer = new();
    private readonly DmaRanges _ranges;
    private readonly int _stateSize;
    private readonly Stack<byte[]> _unusedMemories = [];
    private List<State> _bgm;
    private int _updates;

    public UpdateSimulator(byte[] rom, SongSettings settings)
    {
        _settings = settings;
        _driver = new(rom, settings.Song);
        _ranges = DmaRanges.Get(settings);
        _stateSize = _parts.Sum(GetLength);
        _driver.Memory.WritableArea = new([.. _stateRanges, .. _workRanges], EwramStart..EwramEnd);
        _bgm = [Save(AllCounters)];
    }

    public IEnumerable<TableRow> GetRows(IEnumerable<int> updatesOfBgm) => updatesOfBgm.Chunk(RowsAtOnce).SelectMany(GetRowsAtOnce);

    private IEnumerable<TableRow> GetRowsAtOnce(int[] updatesOfBgm)
    {
        var states = new List<State>[updatesOfBgm.Length];
        var frames = Array.ConvertAll(updatesOfBgm, _ => new List<FrameTimings>());
        for (var updates = updatesOfBgm[0] - _settings.Lead; updates < updatesOfBgm[^1] + TableRow.FrameCount; updates++)
        {
            for (var i = 0; i < updatesOfBgm.Length; i++)
            {
                var lead = updatesOfBgm[i] - updates;
                if (lead > _settings.Lead || lead <= -TableRow.FrameCount) continue;

                if (lead == _settings.Lead)
                {
                    AdvanceBgm(updates);
                    states[i] = _bgm;
                }
                if (lead <= 0) frames[i].Add(Measure(states[i], isBeforeGeneration: lead == 0));

                var next = lead > 1 - TableRow.FrameCount ? Advance(states[i], () => _driver.PlayScene(_settings, lead, usesMemo: true)) : [];
                if (lead < _settings.Lead) states[i].ForEach(x => _unusedMemories.Push(x.Memory));
                states[i] = next;
            }
        }
        return frames.Select(x => new TableRow(x));
    }

    public (int Start, int Period)? FindLoop(int limit)
    {
        var updatesByHash = new Dictionary<UInt128, int>();
        for (var i = 1; i <= limit; i++)
        {
            AdvanceBgm(i);
            var hash = _bgm.Select(GetHashWithoutClocks).Aggregate((x, y) => x ^ y);
            if (!updatesByHash.TryAdd(hash, i)) return (updatesByHash[hash], i - updatesByHash[hash]);
        }
        return null;
    }

    private void AdvanceBgm(int target)
    {
        if (_updates > target) throw new ArgumentOutOfRangeException(nameof(target), "小さい順に指定する");

        for (; _updates < target; _updates++)
        {
            if (_updates == 0) PassFirstVSync();
            else _bgm = Advance(_bgm, PlayMenuSound);
        }
    }

    private void PassFirstVSync()
    {
        _driver.PassVSync(usesMemo: true);
        Normalize();
        _bgm = [Save(AllCounters)];
    }

    private void PlayMenuSound()
    {
        if (_settings.MenuSounds.TryGetValue(_updates - 1, out var sound)) _driver.PlaySound(sound);
    }

    private List<State> Advance(List<State> states, Action play)
    {
        var next = new List<State>();
        foreach (var state in states)
        {
            var rest = state.Counters;
            foreach (var group in _advancedGroups)
            {
                var counters = rest & group.Counters;
                if (counters == 0) continue;

                Load(state, group.Representative);
                play();
                _driver.PassMain();
                if (!_driver.HasUsedCounter) counters |= rest & group.SameIfUnused;
                rest &= ~counters;
                _driver.PassVSync(usesMemo: true);
                Normalize();
                var added = Save(GetNextCounters(counters));
                var index = next.FindIndex(x => x.Memory.AsSpan().SequenceEqual(added.Memory));
                if (index < 0) next.Add(added);
                else
                {
                    next[index] = next[index] with { Counters = added.Counters | next[index].Counters };
                    _unusedMemories.Push(added.Memory);
                }
            }
        }
        return next;
    }

    private static int GetNextCounters(int counters) => counters >> 1 | (counters & 1) << (CounterCount - 1);

    private FrameTimings Measure(List<State> states, bool isBeforeGeneration)
    {
        var timings = new (Timing Short, Timing Long)?[CounterCount];
        foreach (var state in states)
        {
            var rest = state.Counters;
            foreach (var group in _measuredGroups)
            {
                var counters = rest & group.Counters;
                if (counters == 0) continue;

                Load(state, group.Representative);
                var mixingCycles = _driver.MeasureMain(isBeforeGeneration);
                if (!_driver.HasUsedCounter) counters |= rest & group.SameIfUnused;
                rest &= ~counters;
                var timing = _timer.Measure(_driver.Events, mixingCycles, isBeforeGeneration ? _ranges.First : _ranges.Later);
                for (var i = 0; i < CounterCount; i++)
                {
                    if ((counters >> i & 1) == 0) continue;
                    if (timings[i] is not null) throw new InvalidOperationException("カウンタが重複している");
                    timings[i] = timing;
                }
            }
        }
        return FrameTimings.Create(timings.Select(x => x ?? throw new InvalidOperationException("カウンタが欠けている")));
    }

    private void Normalize()
    {
        var iwram = _driver.Memory.Iwram;
        iwram[SoundDriver.CounterOffset] = 1;
        for (var i = 0; i < SoundDriver.ChannelCount; i++)
        {
            var channel = iwram.Slice(SoundDriver.ChannelsOffset + i * SoundDriver.ChannelSize, SoundDriver.ChannelSize);
            var isSilent = (channel[0] & 0xC7) == 0;
            var isDetached = !channel[0x2C..0x30].ContainsAnyExcept((byte)0);
            if (isSilent && isDetached) channel.Clear();
        }
    }

    private UInt128 GetHashWithoutClocks(State state)
    {
        Load(state, 1);
        _driver.Memory.Iwram[SoundDriver.DmaCounterOffset] = 0;
        _driver.Memory.Iwram.Slice(SoundDriver.PlayerClockOffset, 4).Clear();
        return XxHash128.HashToUInt128(Save(0).Memory) ^ (UInt128)state.Counters * CounterHashFactor;
    }

    private State Save(int counters)
    {
        if (!_unusedMemories.TryPop(out var memory)) memory = new byte[_stateSize];
        var offset = 0;
        foreach (var part in _parts)
        {
            _driver.Memory.Ram.AsSpan(part).CopyTo(memory.AsSpan(offset));
            offset += GetLength(part);
        }
        return new(memory, counters);
    }

    private void Load(State state, int counter)
    {
        var offset = 0;
        foreach (var part in _parts)
        {
            state.Memory.AsSpan(offset, GetLength(part)).CopyTo(_driver.Memory.Ram.AsSpan(part));
            offset += GetLength(part);
        }
        _driver.Memory.Iwram[SoundDriver.CounterOffset] = (byte)counter;
    }

    private static int GetLength(Range range) => range.End.Value - range.Start.Value;

    private static Range Shift(Range range, int offset) => (range.Start.Value + offset)..(range.End.Value + offset);
}
