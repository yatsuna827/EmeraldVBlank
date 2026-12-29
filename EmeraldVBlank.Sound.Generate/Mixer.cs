using System.Runtime.InteropServices;

namespace EmeraldVBlank.Sound.Generate;

sealed class Mixer
{
    public const uint Entry = 0x828D64C;
    public const uint Return = 0x828E6B2;

    private const uint Start = 0x3001B50;
    private const uint ChannelStart = 0x3001BE8;
    private const uint ChannelEnd = 0x3001EE8;
    private const uint SampleLoop = 0x3001E64;

    private const int DriverSize = 0x350;
    private const int DriverHeaderSize = 0x50;
    private const int StackOffset = 0x7D00;
    private const byte VCount = 162;
    private const int MaxMemoCount = 400000;

    private readonly record struct ChannelKey(UInt128 Head, UInt128 Middle, ulong Position, uint Tail1, ulong Tail2);
    private readonly record struct ChannelResult(int Cycles, byte[] Channel);

    private readonly GbaMemory _source;
    private readonly GbaMemory _memory;
    private readonly Cpu<MixerClock> _cpu;
    private readonly Dictionary<ChannelKey, ChannelResult> _memo = [];
    private readonly CpuState _channelStart;
    private readonly MixerClock _channelStartClock;
    private readonly byte[] _channelStartStack;
    private readonly int _emptyChannelCycles;
    private readonly int _emptyMixingCycles;

    private Span<byte> SourceChannels => _source.Iwram.Slice(SoundDriver.ChannelsOffset, SoundDriver.ChannelCount * SoundDriver.ChannelSize);
    private Span<byte> Channels => _memory.Iwram.Slice(SoundDriver.ChannelsOffset, SoundDriver.ChannelCount * SoundDriver.ChannelSize);

    public Mixer(GbaMemory source, uint[] registers)
    {
        _source = source;
        _memory = new(source.Rom);
        _memory.CopyFrom(source);
        _cpu = new(_memory, default);

        Prepare(registers);
        Channels.Clear();
        while (_cpu.Address != ChannelStart) Step();
        (_channelStart, _channelStartClock, _channelStartStack) = (_cpu.SaveThumb(), _cpu.Clock, _memory.Iwram[StackOffset..].ToArray());
        _emptyChannelCycles = RunChannel(0);

        Prepare(registers);
        Channels.Clear();
        _emptyMixingCycles = Run();
    }

    public int MixAll(uint[] registers)
    {
        Prepare(registers);
        var cycles = Run();
        Channels.CopyTo(SourceChannels);
        return cycles;
    }

    public int MixByChannel()
    {
        var cycles = _emptyMixingCycles;
        for (var i = 0; i < SoundDriver.ChannelCount; i++)
        {
            var channel = SourceChannels.Slice(i * SoundDriver.ChannelSize, SoundDriver.ChannelSize);
            if ((channel[0] & 0xC7) == 0) continue;

            if ((channel[1] & 0x30) == 0) channel[0x3C] = channel[0x3D] = 0;
            var result = MixChannel(i, channel);
            cycles += result.Cycles;
            result.Channel.AsSpan(..0x2C).CopyTo(channel);
            result.Channel.AsSpan(0x38..).CopyTo(channel[0x38..]);
        }
        return cycles;
    }

    private ChannelResult MixChannel(int index, ReadOnlySpan<byte> channel)
    {
        var key = new ChannelKey(
            MemoryMarshal.Read<UInt128>(channel),
            MemoryMarshal.Read<UInt128>(channel[0x10..]),
            MemoryMarshal.Read<ulong>(channel[0x20..]),
            MemoryMarshal.Read<uint>(channel[0x28..]),
            MemoryMarshal.Read<ulong>(channel[0x38..]));
        if (_memo.TryGetValue(key, out var result)) return result;

        if (_memo.Count > MaxMemoCount) _memo.Clear();
        var target = Channels.Slice(index * SoundDriver.ChannelSize, SoundDriver.ChannelSize);
        channel.CopyTo(target);
        _source.Iwram.Slice(SoundDriver.DriverOffset, DriverHeaderSize).CopyTo(_memory.Iwram[SoundDriver.DriverOffset..]);
        var cycles = RunChannel(index) - _emptyChannelCycles;
        return _memo[key] = new(cycles, target.ToArray());
    }

    private void Prepare(uint[] registers)
    {
        _source.Iwram.Slice(SoundDriver.DriverOffset, DriverSize).CopyTo(_memory.Iwram[SoundDriver.DriverOffset..]);
        _source.Iwram[StackOffset..].CopyTo(_memory.Iwram[StackOffset..]);
        _memory.Io.Clear();
        _memory.Io[SoundDriver.SoundBiasOffset] = SoundDriver.SoundBias;
        _memory.Io[SoundDriver.VCountOffset] = VCount;

        registers.CopyTo(_cpu.Registers, 0);
        _cpu.Clock = default;
        _cpu.StartThumb(Entry);
    }

    private void Step()
    {
        _cpu.PassRefill();
        _cpu.Execute();
    }

    private int Run()
    {
        int? start = null;
        while (true)
        {
            _cpu.PassRefill();
            if (_cpu.Address == Return) return _cpu.Clock.GetTime() - start!.Value;
            if (_cpu.Address == Start) start ??= _cpu.Clock.GetTime();
            _cpu.Execute();
        }
    }

    private int RunChannel(int index)
    {
        _channelStartStack.CopyTo(_memory.Iwram[StackOffset..]);
        _cpu.LoadThumb(_channelStart);
        _cpu.Clock = _channelStartClock;
        _cpu.Registers[4] += (uint)(index * SoundDriver.ChannelSize);
        while (_cpu.Address != ChannelEnd)
        {
            if (_cpu.Address == SampleLoop) PassSamples();
            Step();
        }
        return _cpu.Clock.GetTime();
    }

    private void PassSamples()
    {
        const int SamplesInWord = 4;
        const uint SampleInWord = 1u << 30;
        const uint LastSampleInWord = 3 * SampleInWord;
        const int PositionShift = 23;
        const uint PositionMask = 0x3F800000;
        const int SampleCycles = 16;
        const int SkipMoveCycles = 2;
        const int MoveCycles = 13;
        const int LongMoveCycles = 5;
        const int NextSampleCycles = 2;
        const int NextWordCycles = 14;

        var registers = _cpu.Registers;
        var (restData, data, step, output, restSamples, fraction) = ((int)registers[2], registers[3], registers[4], registers[5], (int)registers[8], registers[9]);
        if (!GbaMemory.IsRom(data)) return;

        var cycles = 0;
        while (true)
        {
            var next = fraction + step;
            var move = (int)(next >> PositionShift);
            if (move != 0 && restData <= move) break;

            var isEndOfWord = output >= LastSampleInWord;
            if (isEndOfWord && restSamples <= SamplesInWord) break;

            cycles += SampleCycles + (move == 0 ? SkipMoveCycles : MoveCycles) + (move > 1 ? LongMoveCycles : 0) + (isEndOfWord ? NextWordCycles : NextSampleCycles);
            fraction = move == 0 ? next : next & ~PositionMask;
            restData -= move;
            data += (uint)move;
            output += SampleInWord;
            if (!isEndOfWord) continue;

            output += SamplesInWord;
            restSamples -= SamplesInWord;
        }

        var sample = (uint)(sbyte)_memory.Read(data - 1, 1);
        (registers[0], registers[1]) = (sample, (uint)(sbyte)_memory.Read(data, 1) - sample);
        (registers[2], registers[3], registers[5], registers[8], registers[9]) = ((uint)restData, data, output, (uint)restSamples, fraction);
        _cpu.Clock.Idle(cycles);
    }
}
