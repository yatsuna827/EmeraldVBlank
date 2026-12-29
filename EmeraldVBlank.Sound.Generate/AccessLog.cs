namespace EmeraldVBlank.Sound.Generate;

readonly record struct MaskedWord(int Index, ulong Mask);

sealed class AccessLog(GbaMemory memory)
{
    public const int WordSize = sizeof(ulong);

    private struct Word
    {
        public bool IsAccessed;
        public ulong InitialValue;
        public ulong ReadMask;
        public ulong WriteMask;
    }

    private readonly Word[] _words = new Word[GbaMemory.RamSize / WordSize];
    private readonly List<int> _indexes = [];

    public void Clear()
    {
        foreach (var index in _indexes) _words[index] = default;
        _indexes.Clear();
    }

    public void AddRead(uint address, int size)
    {
        if (GbaMemory.IsRom(address)) return;

        ref var word = ref GetWord(address, size, out var mask);
        word.ReadMask |= mask & ~word.WriteMask;
    }

    public void AddWrite(uint address, int size)
    {
        ref var word = ref GetWord(address, size, out var mask);
        word.WriteMask |= mask;
    }

    public void AddReads(MaskedWord[] words)
    {
        foreach (var (index, mask) in words)
        {
            ref var word = ref GetWord(index, memory.RamWords[index]);
            word.ReadMask |= mask & ~word.WriteMask;
        }
    }

    public void AddWrites(MaskedWord[] words)
    {
        foreach (var (index, mask) in words) GetWord(index, memory.RamWords[index]).WriteMask |= mask;
    }

    public void Add(AccessLog next)
    {
        foreach (var index in next._indexes)
        {
            ref var added = ref next._words[index];
            ref var word = ref GetWord(index, added.InitialValue);
            word.ReadMask |= added.ReadMask & ~word.WriteMask;
            word.WriteMask |= added.WriteMask;
        }
    }

    public (MaskedWord[] Words, ulong[] Values) GetReads()
    {
        var count = 0;
        foreach (var index in _indexes) count += _words[index].ReadMask != 0 ? 1 : 0;

        var (words, values) = (new MaskedWord[count], new ulong[count]);
        foreach (var index in _indexes)
        {
            ref var word = ref _words[index];
            if (word.ReadMask == 0) continue;

            count--;
            (words[count], values[count]) = (new(index, word.ReadMask), word.InitialValue & word.ReadMask);
        }
        return (words, values);
    }

    public (MaskedWord[] Words, ulong[] Values) GetWrites()
    {
        var count = 0;
        foreach (var index in _indexes) count += _words[index].WriteMask != 0 ? 1 : 0;

        var (words, values) = (new MaskedWord[count], new ulong[count]);
        foreach (var index in _indexes)
        {
            ref var word = ref _words[index];
            if (word.WriteMask == 0) continue;

            count--;
            (words[count], values[count]) = (new(index, word.WriteMask), memory.RamWords[index] & word.WriteMask);
        }
        return (words, values);
    }

    private ref Word GetWord(uint address, int size, out ulong mask)
    {
        var index = GbaMemory.GetRamIndex(address);
        mask = ((1UL << 8 * size) - 1) << 8 * (index % WordSize);
        return ref GetWord(index / WordSize, memory.RamWords[index / WordSize]);
    }

    private ref Word GetWord(int index, ulong value)
    {
        ref var word = ref _words[index];
        if (word.IsAccessed) return ref word;

        word.IsAccessed = true;
        word.InitialValue = value;
        _indexes.Add(index);
        return ref word;
    }
}
