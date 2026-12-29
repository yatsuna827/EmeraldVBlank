using System.Collections.Immutable;
using System.IO.Compression;

namespace EmeraldVBlank.Sound;

sealed class SoundTable
{
    private const int FrameCount = 6;
    private const int CounterCount = 15;
    private const int LongUpdateDifference = -4;

    private static readonly Dictionary<(Song, Place), Lazy<SoundTable>> _tables = Enum.GetValues<Song>()
        .SelectMany(song => Enum.GetValues<Place>().Select(place => (song, place)))
        .ToDictionary(x => x, x => new Lazy<SoundTable>(() => Read(x.song, x.place)));

    private readonly record struct Cell(int Cycles, int CounterDifferences, int DmaDelays);

    private readonly int _start;
    private readonly int _loopStart;
    private readonly int _period;
    private readonly int[][] _counterDifferences;
    private readonly ImmutableArray<DmaDelayRange>[] _dmaDelays;
    private readonly ImmutableArray<DmaDelayRange>[] _defaultDmaDelays;
    private readonly int[][] _dmaDelayIndexes;
    private readonly Cell[] _cells;

    public static SoundTable Get(Song song, Place place) => _tables[(song, place)].Value;

    public ImmutableArray<SoundFrame> GetFrames(int updatesOfBgm, int updateCount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(updatesOfBgm, _start);

        var updates = updatesOfBgm < _loopStart + _period ? updatesOfBgm : _loopStart + (updatesOfBgm - _loopStart) % _period;
        return [.. Enumerable.Range(0, FrameCount)
            .Select(frame => GetFrame(_cells[(updates - _start) * FrameCount + frame], updateCount + frame, _defaultDmaDelays[Math.Min(frame, 1)]))];
    }

    private SoundFrame GetFrame(Cell cell, int updateCount, ImmutableArray<DmaDelayRange> defaultDmaDelays)
    {
        var counter = CounterCount - 1 - (updateCount + CounterCount - 2) % CounterCount;
        var isLong = SoundUpdates.IsLongUpdate(updateCount);
        var delays = _dmaDelayIndexes[cell.DmaDelays][isLong ? CounterCount + counter : counter];
        return new(
            cell.Cycles + _counterDifferences[cell.CounterDifferences][counter] + (isLong ? LongUpdateDifference : 0),
            delays == 0 ? defaultDmaDelays : _dmaDelays[delays - 1]);
    }

    private static SoundTable Read(Song song, Place place)
    {
        using var stream = typeof(SoundTable).Assembly.GetManifestResourceStream($"{(int)song}{(place == Place.Outdoor ? "-outdoor" : "")}.bin")
            ?? throw new NotSupportedException($"{song} ({place}) のサウンド処理の時間のテーブルがない");
        using var reader = new BinaryReader(new BrotliStream(stream, CompressionMode.Decompress));
        return new(reader);
    }

    private SoundTable(BinaryReader reader)
    {
        _start = reader.Read7BitEncodedInt();
        _loopStart = reader.Read7BitEncodedInt();
        _period = reader.Read7BitEncodedInt();
        _counterDifferences = ReadAll(() => ReadMany(CounterCount, ReadSigned));
        var ranges = ReadAll(() => ReadAll(() => (Start: reader.Read7BitEncodedInt(), Length: reader.Read7BitEncodedInt())));
        _defaultDmaDelays = Array.ConvertAll(ranges, x => x.Select(r => new DmaDelayRange(r.Start, [.. Enumerable.Repeat((byte)SoundFrame.DefaultDmaDelay, r.Length)])).ToImmutableArray());
        _dmaDelays = ReadAll(() => ranges[reader.Read7BitEncodedInt()].Select(x => new DmaDelayRange(x.Start, [.. reader.ReadBytes(x.Length)])).ToImmutableArray());
        _dmaDelayIndexes = ReadAll(() => ReadMany(CounterCount * 2, reader.Read7BitEncodedInt));

        var count = (_loopStart + _period - _start) * FrameCount;
        var cycles = ReadMany(count, ReadSigned);
        var differences = ReadMany(count, reader.Read7BitEncodedInt);
        var delays = ReadMany(count, reader.Read7BitEncodedInt);

        _cells = new Cell[count];
        for (var i = 0; i < count; i++)
        {
            var isSameUpdateInTable = i >= FrameCount && i % FrameCount < FrameCount - 1;
            var sameUpdate = isSameUpdateInTable ? _cells[i - FrameCount + 1] : default;
            _cells[i] = new(
                sameUpdate.Cycles + cycles[i],
                differences[i] == 0 ? sameUpdate.CounterDifferences : differences[i] - 1,
                delays[i] == 0 ? sameUpdate.DmaDelays : delays[i] - 1);
        }

        int ReadSigned()
        {
            var value = reader.Read7BitEncodedInt();
            return (value >> 1) ^ -(value & 1);
        }

        T[] ReadAll<T>(Func<T> read) => ReadMany(reader.Read7BitEncodedInt(), read);

        static T[] ReadMany<T>(int count, Func<T> read)
        {
            var values = new T[count];
            for (var i = 0; i < count; i++) values[i] = read();
            return values;
        }
    }
}
