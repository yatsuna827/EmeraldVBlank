using System.IO.Hashing;
using System.Runtime.InteropServices;

namespace EmeraldVBlank.Sound.Generate;

readonly record struct SegmentHead(int RamIndex, int Length);

readonly record struct SegmentBoundary(CpuState Cpu, uint? PreviousAddress, SegmentHead Head);

readonly record struct SegmentKey(int Start, ulong HeadHash);

sealed record SegmentResult(MaskedWord[] Words, ulong[] Values, TimingEvent[] Events, bool HasUsedCounter, int End);

sealed class SegmentMemo(GbaMemory memory)
{
    private const int MaxCount = 6000;

    private sealed record ReadPattern(MaskedWord[] Words, Dictionary<UInt128, SegmentResult> Results);

    private readonly ulong[] _buffer = new ulong[GbaMemory.RamSize / AccessLog.WordSize];
    private readonly List<SegmentBoundary> _boundaries = [];
    private readonly Dictionary<UInt128, int> _boundaryIndexes = [];
    private Dictionary<SegmentKey, List<ReadPattern>> _patterns = [];
    private Dictionary<SegmentKey, List<ReadPattern>> _oldPatterns = [];
    private int _count;

    public SegmentBoundary GetBoundary(int index) => _boundaries[index];

    public int GetBoundaryIndex(in SegmentBoundary boundary)
    {
        Span<byte> content = stackalloc byte[CpuState.Size + sizeof(uint)];
        MemoryMarshal.Write(content, boundary.Cpu);
        MemoryMarshal.Write(content[CpuState.Size..], boundary.PreviousAddress ?? 0);
        ref var index = ref CollectionsMarshal.GetValueRefOrAddDefault(_boundaryIndexes, XxHash128.HashToUInt128(content), out var exists);
        if (exists) return index;

        _boundaries.Add(boundary);
        return index = _boundaries.Count - 1;
    }

    public SegmentResult? Restore(SegmentKey key, AccessLog? log = null)
    {
        if (GetPatterns(key) is not { } patterns) return null;

        for (var i = 0; i < patterns.Count; i++)
        {
            var pattern = patterns[i];
            if (!pattern.Results.TryGetValue(GetHash(pattern.Words), out var result)) continue;

            (patterns[0], patterns[i]) = (pattern, patterns[0]);
            log?.AddReads(pattern.Words);
            Write(result.Words, result.Values);
            log?.AddWrites(result.Words);
            return result;
        }
        return null;
    }

    public void Add(SegmentKey key, AccessLog log, TimingEvent[] events, bool hasUsedCounter, int end)
    {
        if (_count >= MaxCount)
        {
            (_patterns, _oldPatterns) = ([], _patterns);
            _count = 0;
        }

        if (GetPatterns(key) is not { } patterns) _patterns[key] = patterns = [];
        var (words, values) = log.GetReads();
        var pattern = patterns.Find(x => x.Words.AsSpan().SequenceEqual(words));
        if (pattern is null) patterns.Add(pattern = new(words, []));
        var writes = log.GetWrites();
        pattern.Results.Add(XxHash128.HashToUInt128(MemoryMarshal.AsBytes(values.AsSpan())), new(writes.Words, writes.Values, events, hasUsedCounter, end));
        _count++;
    }

    public SegmentKey GetKey(int start)
    {
        var (index, length) = _boundaries[start].Head;
        return new(start, length == 0 ? 0 : XxHash3.HashToUInt64(memory.Ram.AsSpan(index, length)));
    }

    private List<ReadPattern>? GetPatterns(SegmentKey key)
    {
        if (_patterns.TryGetValue(key, out var patterns)) return patterns;
        if (!_oldPatterns.Remove(key, out patterns)) return null;

        _patterns[key] = patterns;
        _count += patterns.Sum(x => x.Results.Count);
        return patterns;
    }

    private UInt128 GetHash(MaskedWord[] words)
    {
        var ram = memory.RamWords;
        var values = _buffer.AsSpan(0, words.Length);
        for (var i = 0; i < values.Length; i++) values[i] = ram[words[i].Index] & words[i].Mask;
        return XxHash128.HashToUInt128(MemoryMarshal.AsBytes(values));
    }

    private void Write(MaskedWord[] words, ulong[] values)
    {
        var ram = memory.RamWords;
        for (var i = 0; i < words.Length; i++)
        {
            ref var word = ref ram[words[i].Index];
            word = word & ~words[i].Mask | values[i];
        }
    }
}
