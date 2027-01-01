using EmeraldVBlank.Sound;

using PokemonPRNG.LCG32.StandardLCG;

namespace EmeraldVBlank;

sealed class GenerationClock
{
    private readonly SoundUpdates _sound;
    private readonly bool _isDark;
    private readonly int _shift;
    private readonly List<int> _vblankTimes = [];
    private readonly List<Segment> _division = new(10);
    private uint _seed;
    private DmaSchedule _dma;
    private int _time;
    private int _vcountFrame;
    private int _nextEvent;
    private int _returnTime;
    private byte[]? _delaysAfterReturn = [];

    public uint Reads { get; private set; }
    public uint LastRand => Reads >> 16;
    public int Time => _time;
    public IReadOnlyList<int> VBlankTimes => _vblankTimes;

    public GenerationClock(uint seed, Spot spot, SaveState save, SoundUpdates sound, int soundDmaStart, int phase, int shift)
    {
        (_seed, _sound, _shift, _isDark) = (seed, sound, shift, spot.Area.IsDark);
        _dma = new(soundDmaStart, _isDark);
        _time = Clock.PassFirstVBlank(spot, save, sound.Frames[0], Timing.VBlank.Phases[phase], ref _dma);
        _nextEvent = GetNextEvent();
    }

    public void Divide(uint value, uint divisor, DivisionTiming timing)
    {
        _division.Clear();
        Division.Collect(value, divisor, timing, _division);
        foreach (var segment in _division) Pass(segment);
    }

    public void Pass(Segment segment)
    {
        if (_delaysAfterReturn is not null && _nextEvent - _time >= segment.Length)
        {
            foreach (var _ in segment.Reads) Reads = _seed.GetRand() << 16 | Reads >> 16;
            _time += segment.Length - segment.OverlapWithNext;
            return;
        }

        _delaysAfterReturn ??= segment.DmaDelaysAfterInterrupt[0]!;
        foreach (var (load, store) in segment.Reads)
        {
            for (var n = Elapse(segment, load + 1); n > 0; n--) _seed.Advance();
            Reads = _seed.GetRand() << 16 | Reads >> 16;
            Elapse(segment, store + 1);
        }
        for (var n = Elapse(segment, segment.Length); n > 0; n--) _seed.Advance();
        _time += segment.Length - segment.OverlapWithNext;
        _nextEvent = GetNextEvent();
    }

    private int GetNextEvent()
        => Math.Min(_dma.NextTime, Math.Min(Clock.GetVCountTime(_vcountFrame, _shift), Clock.GetVBlankTime(_vblankTimes.Count, _shift)));

    private int Elapse(Segment segment, int end)
    {
        var vblanks = 0;
        while (_delaysAfterReturn is not null)
        {
            var vcount = Clock.GetVCountTime(_vcountFrame, _shift);
            var vblank = Clock.GetVBlankTime(_vblankTimes.Count, _shift);
            var interrupt = Math.Min(vcount, vblank);
            if (interrupt - _time >= segment.InterruptWaits.Length) interrupt = int.MaxValue;
            var next = Math.Min(_dma.NextTime, interrupt);
            var offset = next - _time;
            if (offset >= end) return vblanks;

            if (next == _dma.NextTime)
            {
                var elapsed = next - _returnTime;
                var isJustAfterReturn = elapsed < _delaysAfterReturn.Length;
                if (isJustAfterReturn && _dma.NextKind != DmaKind.Sound)
                    throw new NotImplementedException("予測できませんでした。入力の誤りではなく、このライブラリが未対応の計算が必要になったためです。");

                _time += isJustAfterReturn ? _delaysAfterReturn[elapsed] : segment.GetDmaDelay(_dma.NextKind, offset);
                _dma.MoveNext();
            }
            else if (next == vcount)
            {
                _time += segment.InterruptDelays[offset] + Clock.GetVCountCycles(_sound, _vcountFrame);
                _vcountFrame++;
            }
            else
            {
                if (_vblankTimes.Count + 1 >= _sound.Frames.Length)
                    throw new NotImplementedException("予測できませんでした。入力の誤りではなく、このライブラリが未対応の計算が必要になったためです。");

                var start = vblank + segment.InterruptWaits[offset];
                _vblankTimes.Add(start);
                _returnTime = Clock.PassLaterVBlank(start, _isDark, _sound.Frames[_vblankTimes.Count], ref _dma);
                _delaysAfterReturn = segment.DmaDelaysAfterInterrupt[offset];
                _time += segment.InterruptDelays[offset] + _returnTime - start;
                vblanks++;
            }
        }
        return vblanks;
    }
}
