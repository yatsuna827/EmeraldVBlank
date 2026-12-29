namespace EmeraldVBlank.Sound.Generate;

record struct PrefetchState
{
    private const int Size = 8;
    private const int FirstAccessCycles = 4;
    private const int NextAccessCycles = 2;
    private const int SoundDmaCycles = 18;
    private const int None = int.MaxValue;

    public static readonly PrefetchState AtStartOfSound = new()
    {
        _isPrefetching = true,
        _hasAdvanced = true,
        _rest = NextAccessCycles,
        _dmaTime = None,
    };

    private bool _isPrefetching;
    private bool _isFull;
    private bool _hasAdvanced;
    private int _count;
    private int _rest;
    private int _busFreeTime;
    private int _dmaTime;

    public int Time { get; private set; }
    public int DmaStart { get; private set; }

    public readonly bool HasPassedDma => _dmaTime == None;

    public void SetDma(int time) => _dmaTime = time;

    public readonly PrefetchState ToRelative()
    {
        var state = _isPrefetching ? this : default;
        (state.Time, state._busFreeTime, state._dmaTime, state.DmaStart) = (0, _busFreeTime - Time, None, 0);
        return state;
    }

    public readonly PrefetchState ToAbsolute(int time) => this with { Time = time, _busFreeTime = _busFreeTime + time };

    public void Pass(TimingEvent timingEvent)
    {
        switch (timingEvent)
        {
            case TimingEvent.Fetch:
                Fetch(isJump: false);
                break;
            case TimingEvent.JumpToNextFetch when _isPrefetching:
                Fetch(isJump: true);
                Fetch(isJump: false);
                Fetch(isJump: false);
                break;
            case TimingEvent.Jump or TimingEvent.JumpToNextFetch:
                WaitForDma();
                StopPrefetch();
                StartPrefetch();
                Fetch(isJump: false);
                Fetch(isJump: false);
                break;
            case >= TimingEvent.Idle1 and <= TimingEvent.Idle4:
                PassWithPrefetch(timingEvent - TimingEvent.Idle1 + 1);
                break;
            case TimingEvent.AccessIwram: AccessRam(1); break;
            case TimingEvent.AccessEwram16: AccessRam(3); break;
            case TimingEvent.AccessEwram32: AccessRam(6); break;
            case TimingEvent.AccessRom16: AccessRom(FirstAccessCycles); break;
            case TimingEvent.AccessRom32: AccessRom(FirstAccessCycles + NextAccessCycles); break;
            case TimingEvent.Division: Time += 100; break;
            case TimingEvent.MemoryCopy: Time += 20; break;
            case TimingEvent.MultiplyHigh: Time += 23; break;
        }
    }

    public void PassMixing(int cycles)
    {
        _isPrefetching = false;
        Time += cycles;
        if (_dmaTime < Time)
        {
            Time += SoundDmaCycles;
            _dmaTime = None;
        }
        _busFreeTime = Time;
    }

    private void PassWithPrefetch(int cycles)
    {
        for (; cycles > 0; cycles--)
        {
            if (!_isPrefetching || _isFull)
            {
                Time += cycles;
                return;
            }

            Time++;

            _hasAdvanced = true;
            _rest--;
            if (_rest > 0) continue;

            _count++;
            _rest = NextAccessCycles;
            _isFull = _count == Size;
        }
    }

    private void WaitForDma()
    {
        if (_dmaTime > Time) return;

        DmaStart = Math.Max(_dmaTime, _busFreeTime);
        _dmaTime = None;
        PassWithPrefetch(DmaStart + SoundDmaCycles - Time);
    }

    private void StopPrefetch()
    {
        if (_isPrefetching && !_isFull && _rest == 1) Time++;
        _isPrefetching = false;
    }

    private void StartPrefetch()
    {
        Time += FirstAccessCycles;
        (_isPrefetching, _isFull, _hasAdvanced, _count, _rest) = (true, false, false, 0, NextAccessCycles);
        _busFreeTime = Time;
    }

    private void Fetch(bool isJump)
    {
        WaitForDma();
        if (_isPrefetching && _count > 0)
        {
            _count--;
            PassWithPrefetch(1);
            if (_isFull && _count == 0) (_isPrefetching, _isFull) = (false, false);
            _busFreeTime = Time;
        }
        else if (_isPrefetching && (_hasAdvanced || !isJump))
        {
            var hasAdvanced = _hasAdvanced;
            PassWithPrefetch(_rest);
            _count--;
            _hasAdvanced = hasAdvanced;
            _busFreeTime = Time;
        }
        else
        {
            StopPrefetch();
            StartPrefetch();
        }
    }

    private void AccessRam(int cycles)
    {
        WaitForDma();
        PassWithPrefetch(cycles);
        _busFreeTime = Time;
    }

    private void AccessRom(int cycles)
    {
        WaitForDma();
        StopPrefetch();
        Time += cycles;
        _busFreeTime = Time;
    }
}
