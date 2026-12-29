using System.Runtime.InteropServices;

namespace EmeraldVBlank.Sound.Generate;

sealed class SoundDriver
{
    public const int CounterOffset = 0x612A;
    public const int DmaCounterOffset = 0x6124;
    public const int PlayerClockOffset = 0x74DC;
    public const int ChannelCount = 12;
    public const int ChannelSize = 64;
    public const int ChannelsOffset = 0x6170;

    private const uint Initialize = 0x828E5F8;
    private const uint Play = 0x828E6B8;
    private const uint StartBgm = 0x80A8818;
    private const uint Main = 0x828D5E4;
    private const uint VSync = 0x828DF98;
    private const uint PlayCry = 0x80A2B3C;
    private const uint UpdateCry = 0x80A89D4;
    private const uint PlayerMain = 0x828E002;
    private const uint TrackTick = 0x828E03C;
    private const uint TrackOutput = 0x828E188;
    private const uint CgbMain = 0x828F230;
    private const uint CounterCheck = 0x828F552;
    private const uint CgbEnd = 0x828F66A;
    private const uint CgbChannelMain = 0x828F260;
    private const uint MultiplyHigh = 0x828D5D6;
    private const uint WaitForVBlank = 0x828EBC8;
    private const uint WaitForDraw = 0x828EBCE;
    private const uint CallerAddress = 0x8000100;

    private const uint CrySpecies = 369;
    private const uint SweetScentSound = 236;
    private const uint SelectSound = 5;
    private const int SweetScentLead = 93;

    private const uint StackAddress = 0x3007E00;
    public const int DriverOffset = 0x6120;
    public const int VCountOffset = 6;
    public const int SoundBiasOffset = 0x89;
    private const int SoundChannelsOffset = 0x60;
    public const byte SoundBias = 0x40;
    private const int PlayerSize = 64;
    private const int TrackSize = 80;
    private const uint PlayerStatusOffset = 4;
    private const byte ChannelStatusMask = 0xC7;
    private const uint TrackActiveFlag = 0x80;
    private const uint TrackChangedFlags = 0x0F;

    private readonly Cpu<TimingRecorder> _cpu;
    private readonly Mixer _mixer;
    private readonly SegmentMemo _segments;
    private readonly AccessLog _log;
    private readonly SegmentMemo _tracks;
    private readonly AccessLog _trackLog;
    private readonly uint _driverId;

    public GbaMemory Memory { get; }
    public bool HasUsedCounter { get; private set; }
    public ReadOnlySpan<TimingEvent> Events => _cpu.Clock.Events;

    private Span<byte> Iwram => Memory.Iwram;

    public SoundDriver(byte[] rom, Song song)
    {
        Memory = new(rom);
        _cpu = new(Memory, new TimingRecorder(new TimingEvent[1 << 18]));
        _segments = new(Memory);
        _log = new(Memory);
        _tracks = new(Memory);
        _trackLog = new(Memory);

        Call(Initialize);
        Call(Play, (uint)song);
        Call(StartBgm);
        _driverId = MemoryMarshal.Read<uint>(Iwram[DriverOffset..]);

        var initial = new GbaMemory(rom);
        initial.CopyFrom(Memory);
        Run(Main, Mixer.Entry);
        _mixer = new(Memory, _cpu.Registers);
        Memory.CopyFrom(initial);
    }

    public void PlaySound(uint sound) => Call(Play, sound);

    public void PlayScene(SongSettings settings, int lead, bool usesMemo)
    {
        if (lead == settings.SelectSoundLead) Call(Play, SelectSound);
        if (lead == settings.CryLead) Call(PlayCry, CrySpecies);
        if (lead == SweetScentLead) Call(Play, SweetScentSound);
        if (lead >= 0 && lead < settings.CryLead) Run(UpdateCry, CallerAddress, usesMemo: usesMemo);
    }

    public void PassVSync(bool usesMemo) => Run(VSync, CallerAddress, usesMemo: usesMemo);

    public void PassMain()
    {
        Run(Main, Mixer.Entry, usesMemo: true);
        _mixer.MixByChannel();
        RestoreDriverId();
    }

    public void PassMainWithoutMemo()
    {
        Run(Main, Mixer.Entry);
        _mixer.MixAll(_cpu.Registers);
        RestoreDriverId();
    }

    public int MeasureMain(bool isBeforeGeneration) => Measure(isBeforeGeneration, usesMemo: true, _mixer.MixByChannel);

    public int MeasureMainWithoutMemo(bool isBeforeGeneration) => Measure(isBeforeGeneration, usesMemo: false, () => _mixer.MixAll(_cpu.Registers));

    private int Measure(bool isBeforeGeneration, bool usesMemo, Func<int> mix)
    {
        if (isBeforeGeneration) Run(UpdateCry, CallerAddress, usesMemo: usesMemo);

        var io = Memory.Io.ToArray();
        Memory.Io.Clear();
        Memory.Io[SoundChannelsOffset] = io[SoundChannelsOffset];
        Memory.Io[SoundBiasOffset] = SoundBias;
        Run(Main, Mixer.Entry, isRecorded: true, usesMemo: usesMemo);
        var cycles = mix();
        RestoreDriverId();
        io.CopyTo(Memory.Io);
        return cycles;
    }

    private void RestoreDriverId() => MemoryMarshal.Write(Iwram[DriverOffset..], _driverId);

    private void Call(uint address, uint argument = 0) => Run(address, CallerAddress, argument);

    private void Run(uint address, uint end, uint argument = 0, bool isRecorded = false, bool usesMemo = false)
    {
        var registers = _cpu.Registers;
        Array.Clear(registers);
        registers[13] = StackAddress;
        registers[14] = (end == Mixer.Entry ? Mixer.Return : CallerAddress) | 1;
        registers[0] = argument;
        _cpu.Clock.Start(isRecorded || usesMemo);
        _cpu.StartThumb(address);
        HasUsedCounter = false;
        if (usesMemo) PassSegments(end, isRecorded);
        else
        {
            while (_cpu.Address != end) Step();
        }
        _cpu.Clock.Stop();
    }

    private void Step()
    {
        var registers = _cpu.Registers;
        _cpu.PassRefill();
        switch (_cpu.Address)
        {
            case MultiplyHigh:
                registers[0] = registers[3] = (uint)((ulong)registers[0] * registers[1] >> 32);
                registers[2] = registers[14];
                _cpu.Clock.PassMultiplyHigh();
                break;
            case CounterCheck: HasUsedCounter = true; break;
            case WaitForVBlank or WaitForDraw when _cpu.Log is not null: throw new InvalidOperationException("記録している区間でVBlankを待っている");
            case WaitForVBlank: Memory.Io[VCountOffset] = 0x9F; break;
            case WaitForDraw: Memory.Io[VCountOffset] = 0; break;
            case CallerAddress or Mixer.Entry: throw new InvalidOperationException($"処理の終わり方が想定と違う {_cpu.Address:X8}");
        }
        _cpu.Execute();
    }

    private void PassSegments(uint end, bool isRecorded)
    {
        var boundary = _segments.GetBoundaryIndex(GetBoundary());
        while (_segments.GetBoundary(boundary).Cpu.Address != end)
        {
            var key = _segments.GetKey(boundary);
            if (_segments.Restore(key) is not { } result)
            {
                boundary = PassNewSegment(key, end);
                continue;
            }

            boundary = result.End;
            HasUsedCounter |= result.HasUsedCounter;
            if (isRecorded) _cpu.Clock.Append(result.Events, _segments.GetBoundary(boundary).PreviousAddress);
        }
        _cpu.LoadThumb(_segments.GetBoundary(boundary).Cpu);
    }

    private int PassNewSegment(SegmentKey key, uint end)
    {
        var (state, previousAddress, _) = _segments.GetBoundary(key.Start);
        _cpu.LoadThumb(state);
        _cpu.Clock.Append([], previousAddress);
        var firstEvent = _cpu.Clock.Count;
        var hadUsedCounter = HasUsedCounter;
        HasUsedCounter = false;
        _log.Clear();
        if (state.Address == PlayerMain) PassTracks(end);
        else
        {
            _cpu.Log = _log;
            do Step();
            while (_cpu.Address != end && !IsSegmentStart());
            _cpu.Log = null;
        }

        var boundary = _segments.GetBoundaryIndex(GetBoundary());
        _segments.Add(key, _log, Events[firstEvent..].ToArray(), HasUsedCounter, boundary);
        HasUsedCounter |= hadUsedCounter;
        return boundary;
    }

    private void PassTracks(uint end)
    {
        var boundary = _tracks.GetBoundaryIndex(GetBoundary());
        do
        {
            var key = _tracks.GetKey(boundary);
            if (_tracks.Restore(key, _log) is { } result)
            {
                boundary = result.End;
                _cpu.Clock.Append(result.Events, _tracks.GetBoundary(boundary).PreviousAddress);
                continue;
            }

            _cpu.LoadThumb(_tracks.GetBoundary(boundary).Cpu);
            var firstEvent = _cpu.Clock.Count;
            _trackLog.Clear();
            _cpu.Log = _trackLog;
            do Step();
            while (_cpu.Address != end && !IsTrackStart() && !IsSegmentStart());
            _cpu.Log = null;

            boundary = _tracks.GetBoundaryIndex(GetBoundary());
            _tracks.Add(key, _trackLog, Events[firstEvent..].ToArray(), hasUsedCounter: false, boundary);
            _log.Add(_trackLog);
        }
        while (_tracks.GetBoundary(boundary).Cpu.Address is TrackTick or TrackOutput);
        _cpu.LoadThumb(_tracks.GetBoundary(boundary).Cpu);
    }

    private bool IsTrackStart()
    {
        if (_cpu.Address is not (TrackTick or TrackOutput)) return false;

        var registers = _cpu.Registers.AsSpan();
        _cpu.Log!.AddRead(registers[5], 1);
        var status = Memory.Read(registers[5], 1);
        if ((status & TrackActiveFlag) == 0) return false;
        if (_cpu.Address == TrackOutput && (status & TrackChangedFlags) == 0) return false;

        registers[..2].Clear();
        if (_cpu.Address == TrackTick) registers[2] = 0;
        else (registers[3], registers[4], registers[6]) = (0, 0, 0);
        registers[9..13].Clear();
        registers[14] = 0;
        return true;
    }

    private SegmentBoundary GetBoundary() => new(_cpu.SaveThumb(), _cpu.Clock.PreviousAddress, GetSegmentHead());

    private bool IsSegmentStart()
    {
        var registers = _cpu.Registers;
        switch (_cpu.Address)
        {
            case PlayerMain:
                var status = registers[0] + PlayerStatusOffset;
                _cpu.Log!.AddRead(status, 4);
                return (int)Memory.Read(status, 4) >= 0;
            case CgbChannelMain:
                _cpu.Log!.AddRead(registers[4], 1);
                if ((Memory.Read(registers[4], 1) & ChannelStatusMask) == 0) return false;

                ClearUnusedRegistersInCgb();
                return true;
            case CgbEnd:
                ClearUnusedRegistersInCgb();
                return true;
            case CgbMain:
                return true;
            default:
                return false;
        }
    }

    private void ClearUnusedRegistersInCgb()
    {
        var registers = _cpu.Registers.AsSpan();
        registers[..4].Clear();
        registers[5] = 0;
        registers[7..13].Clear();
    }

    private SegmentHead GetSegmentHead() => _cpu.Address switch
    {
        PlayerMain => new(GbaMemory.GetRamIndex(_cpu.Registers[0]), PlayerSize),
        TrackTick or TrackOutput => new(GbaMemory.GetRamIndex(_cpu.Registers[5]), TrackSize),
        CgbChannelMain => new(GbaMemory.GetRamIndex(_cpu.Registers[4]), ChannelSize),
        _ => default,
    };
}
