namespace EmeraldVBlank;

enum DmaKind
{
    Sound,
    HBlank,
    SoundAndHBlank,
}

struct DmaSchedule
{
    private const int SoundInterval = 20064;
    private const int SoundCycles = 18;
    private const int HBlankCycles = 6;
    private const int SoundAndHBlankCycles = 22;
    private const int VisibleLines = 160;
    private const int VBlankLines = 68;
    private const int HBlankStart = 1005;

    private readonly bool _isDark;
    private int _nextSound;
    private int _nextVisibleLine;

    public int NextTime { get; private set; }
    public DmaKind NextKind { get; private set; }

    public readonly int NextCycles => NextKind switch
    {
        DmaKind.Sound => SoundCycles,
        DmaKind.HBlank => HBlankCycles,
        _ => SoundAndHBlankCycles,
    };

    public DmaSchedule(int soundStart, bool isDark)
    {
        (_nextSound, _isDark) = (soundStart, isDark);
        MoveNext();
    }

    public void MoveNext()
    {
        var hblank = _isDark ? GetHBlankTime(_nextVisibleLine) : int.MaxValue;
        var sound = _nextSound;

        NextTime = Math.Min(sound, hblank);
        NextKind = sound + SoundCycles <= hblank ? DmaKind.Sound
            : hblank + HBlankCycles <= sound ? DmaKind.HBlank
            : DmaKind.SoundAndHBlank;
        if (NextKind != DmaKind.HBlank) _nextSound += SoundInterval;
        if (NextKind != DmaKind.Sound) _nextVisibleLine++;
    }

    private static int GetHBlankTime(int visibleLine)
        => Clock.FrameCycles * (visibleLine / VisibleLines) + (VBlankLines + visibleLine % VisibleLines) * Clock.LineCycles + HBlankStart;
}
