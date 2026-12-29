namespace EmeraldVBlank.Sound.Generate;

readonly record struct PrefetchStep(int Next, int Cycles);

sealed class PrefetchTable
{
    private static readonly int _eventCount = Enum.GetValues<TimingEvent>().Length;

    private readonly List<PrefetchState> _states = [];
    private readonly Dictionary<PrefetchState, int> _indexes = [];
    private PrefetchStep?[] _steps = [];

    public int GetIndex(in PrefetchState state)
    {
        var relative = state.ToRelative();
        if (_indexes.TryGetValue(relative, out var index)) return index;

        index = _states.Count;
        _states.Add(relative);
        _indexes.Add(relative, index);
        if (_steps.Length < _states.Count * _eventCount) Array.Resize(ref _steps, 2 * _states.Count * _eventCount);
        return index;
    }

    public PrefetchState GetState(int index, int time) => _states[index].ToAbsolute(time);

    public PrefetchStep Pass(int index, TimingEvent timingEvent)
        => _steps[index * _eventCount + (int)timingEvent] ?? AddStep(index, timingEvent);

    private PrefetchStep AddStep(int index, TimingEvent timingEvent)
    {
        var state = _states[index];
        state.Pass(timingEvent);
        var step = new PrefetchStep(GetIndex(state), state.Time);
        _steps[index * _eventCount + (int)timingEvent] = step;
        return step;
    }
}
