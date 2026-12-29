namespace EmeraldVBlank.Sound.Generate;

struct MixerClock : ICpuClock
{
    private const int PrefetchSize = 8;
    private const int FirstAccessCycles = 4;
    private const int NextAccessCycles = 2;

    private int _time;
    private int _pendingIdle;
    private bool _isPrefetching;
    private bool _isFull;
    private bool _hasPrefetchAdvanced;
    private int _count;
    private int _rest;
    private uint _readAddress;
    private uint _loadAddress;

    public int GetTime()
    {
        PassPendingIdle();
        return _time;
    }

    public void Refill(uint address, int size)
    {
        PassCode(address, size, isRefill: true);
        PassCode(address + (uint)size, size, isRefill: false);
    }

    public void Fetch(uint address, int size) => PassCode(address + 2 * (uint)size, size, isRefill: false);

    public void Access(uint address, int size, bool isSequential)
    {
        PassPendingIdle();
        if (IsRom(address))
        {
            StopPrefetch();
            _time += (isSequential && !IsRomBoundary(address) ? NextAccessCycles : FirstAccessCycles) + (size == 4 ? NextAccessCycles : 0);
        }
        else Pass(GetRamCycles(address, size));
    }

    public void Idle(int cycles) => _pendingIdle += cycles;

    public void PassDivision() => throw new NotSupportedException();

    public void PassMemoryCopy() => throw new NotSupportedException();

    private static bool IsRom(uint address) => address >> 24 is 8 or 9;

    private static bool IsRomBoundary(uint address) => (address & 0x1FFFE) == 0;

    private static int GetRamCycles(uint address, int size) => address >> 24 == 2 ? (size == 4 ? 6 : 3) : 1;

    private void PassPendingIdle()
    {
        var cycles = _pendingIdle;
        _pendingIdle = 0;
        Pass(cycles);
    }

    private void Pass(int cycles)
    {
        if (!_isPrefetching || _isFull)
        {
            _time += cycles;
            _hasPrefetchAdvanced |= cycles > 0;
            return;
        }

        for (; cycles > 0; cycles--) PassOne();
    }

    private void PassOne()
    {
        _time++;
        if (!_isPrefetching) return;

        _hasPrefetchAdvanced = true;
        if (_isFull) return;

        if (_rest == 0) _rest = NextAccessCycles;
        _rest--;
        if (_rest > 0 || IsRomBoundary(_loadAddress)) return;

        _count++;
        _loadAddress += 2;
        _isFull = _count == PrefetchSize;
    }

    private void StopPrefetch()
    {
        if (_isPrefetching && _rest == 1) _time++;
        (_isPrefetching, _isFull, _count, _rest) = (false, false, 0, 0);
    }

    private void PassCode(uint address, int size, bool isRefill)
    {
        PassPendingIdle();
        if (!IsRom(address))
        {
            Pass(GetRamCycles(address, size));
            return;
        }

        var isPrefetched = _isPrefetching && address == _readAddress && !IsRomBoundary(address);
        if (!isPrefetched)
        {
            StopPrefetch();
            StartPrefetch(address);
            if (size == 4) PassWithEmptyPrefetch(address + 2, isRefill: false);
        }
        else if (_count == 0)
        {
            PassWithEmptyPrefetch(address, isRefill);
            if (size == 4) PassWithEmptyPrefetch(address + 2, isRefill: false);
        }
        else if (_count >= size / 2)
        {
            TakePrefetched(size / 2);
            PassOne();
        }
        else
        {
            TakePrefetched(1);
            PassWithEmptyPrefetch(address + 2, isRefill: false);
        }
    }

    private void StartPrefetch(uint address)
    {
        _time += FirstAccessCycles;
        (_isPrefetching, _hasPrefetchAdvanced) = (true, false);
        _readAddress = _loadAddress = address + 2;
    }

    private void PassWithEmptyPrefetch(uint address, bool isRefill)
    {
        if (_isFull)
        {
            _time += FirstAccessCycles;
            (_isFull, _hasPrefetchAdvanced) = (false, false);
        }
        else if (isRefill && !_hasPrefetchAdvanced && _rest == 0) _time += FirstAccessCycles;
        else _time += _rest != 0 ? _rest : NextAccessCycles;

        (_count, _rest) = (0, 0);
        _readAddress = _loadAddress = address + 2;
    }

    private void TakePrefetched(int count)
    {
        _count -= count;
        _readAddress += 2 * (uint)count;
    }
}
