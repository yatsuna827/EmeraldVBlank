namespace EmeraldVBlank.Sound.Generate;

struct TimingRecorder(TimingEvent[] events) : ICpuClock
{
    private bool _isJumped;

    public bool IsEnabled { get; private set; }
    public int Count { get; private set; }
    public uint? PreviousAddress { get; private set; }

    public readonly ReadOnlySpan<TimingEvent> Events => events.AsSpan(0, Count);

    public void Start(bool isEnabled) => (IsEnabled, Count, PreviousAddress, _isJumped) = (isEnabled, 0, null, false);

    public void Stop() => IsEnabled = false;

    public void Append(ReadOnlySpan<TimingEvent> added, uint? previousAddress)
    {
        added.CopyTo(events.AsSpan(Count));
        Count += added.Length;
        PreviousAddress = previousAddress;
    }

    public void Refill(uint address, int size) => _isJumped = true;

    public void Fetch(uint address, int size)
    {
        if (!IsEnabled) return;

        Record(!_isJumped ? TimingEvent.Fetch : address == PreviousAddress + 6 ? TimingEvent.JumpToNextFetch : TimingEvent.Jump);
        (PreviousAddress, _isJumped) = (address, false);
    }

    public void Access(uint address, int size, bool isSequential)
    {
        if (!IsEnabled) return;

        Record((address >> 24, size) switch
        {
            (2, 4) => TimingEvent.AccessEwram32,
            (2, _) => TimingEvent.AccessEwram16,
            (8 or 9, 4) => TimingEvent.AccessRom32,
            (8 or 9, _) => TimingEvent.AccessRom16,
            _ => TimingEvent.AccessIwram,
        });
    }

    public void Idle(int cycles)
    {
        if (IsEnabled) Record((TimingEvent)((int)TimingEvent.Idle1 + cycles - 1));
    }

    public void PassDivision()
    {
        if (IsEnabled) Record(TimingEvent.Division);
    }

    public void PassMemoryCopy()
    {
        if (IsEnabled) Record(TimingEvent.MemoryCopy);
    }

    public void PassMultiplyHigh()
    {
        if (IsEnabled) Record(TimingEvent.MultiplyHigh);
    }

    private void Record(TimingEvent timingEvent) => events[Count++] = timingEvent;
}
