namespace EmeraldVBlank.Sound.Generate;

sealed class WritableArea
{
    private readonly bool[] _iwram = new bool[GbaMemory.IwramSize];
    private readonly Range _ewram;

    public WritableArea(IEnumerable<Range> iwram, Range ewram)
    {
        foreach (var range in iwram) _iwram.AsSpan(range).Fill(true);
        _ewram = ewram;
    }

    public bool Contains(uint address) => (address >> 24) switch
    {
        2 => address % GbaMemory.EwramSize is var offset && offset >= _ewram.Start.Value && offset < _ewram.End.Value,
        3 => _iwram[address % GbaMemory.IwramSize],
        _ => true,
    };
}
