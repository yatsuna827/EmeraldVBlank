using System.IO.Compression;

namespace EmeraldVBlank.Sound.Generate;

static class TableWriter
{
    private const int CompressionQuality = 11;
    private const int CompressionWindow = 24;

    private readonly record struct Cell(int Cycles, int CounterDifferences, int DmaDelays);

    private readonly record struct DelayPattern(int RangeIndex, string Delays);

    public static void Write(string file, SongSettings settings, IEnumerable<TableRow> rows)
    {
        var content = CreateContent(settings, rows);
        if (File.Exists(file) && Decompress(File.ReadAllBytes(file)).AsSpan().SequenceEqual(content))
        {
            Console.WriteLine($"{file} の中身は同じ");
            return;
        }

        var compressed = Compress(content);
        File.WriteAllBytes(file, compressed);
        Console.WriteLine($"{file} に{compressed.Length}バイトを書き込んだ");
    }

    private static byte[] CreateContent(SongSettings settings, IEnumerable<TableRow> rows)
    {
        var ranges = DmaRanges.Get(settings);
        var differences = new IndexedSet<int[]>(x => string.Join(',', x));
        var patterns = new IndexedSet<DelayPattern>(x => $"{x.RangeIndex}{x.Delays}");
        var patternGroups = new IndexedSet<int[]>(x => string.Join(',', x));
        var cells = rows.SelectMany(row => row.Frames.Select(CreateCell)).ToArray();
        if (cells.Length != (settings.LoopStart + settings.Period - settings.Start) * TableRow.FrameCount) throw new InvalidOperationException("行の数が合わない");

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write7BitEncodedInt(settings.Start);
        writer.Write7BitEncodedInt(settings.LoopStart);
        writer.Write7BitEncodedInt(settings.Period);
        WriteAll(differences.Items, x => Array.ForEach(x, WriteSigned));
        WriteAll([ranges.First, ranges.Later], x => WriteAll(x, WriteRange));
        WriteAll(patterns.Items, WritePattern);
        WriteAll(patternGroups.Items, x => Array.ForEach(x, writer.Write7BitEncodedInt));

        for (var i = 0; i < cells.Length; i++) WriteSigned(cells[i].Cycles - GetSameUpdate(i).Cycles);
        for (var i = 0; i < cells.Length; i++) WriteIndex(cells[i].CounterDifferences, GetSameUpdate(i).CounterDifferences);
        for (var i = 0; i < cells.Length; i++) WriteIndex(cells[i].DmaDelays, GetSameUpdate(i).DmaDelays);
        writer.Flush();
        return stream.ToArray();

        Cell CreateCell(FrameTimings timings, int frame)
        {
            var cycles = timings.Cycles;
            var difference = differences.GetIndex([.. cycles.Select(x => x - cycles[0])]);
            var group = timings.ShortDmaDelays.Concat(timings.LongDmaDelays)
                .Select(x => x is null ? 0 : patterns.GetIndex(new(frame == 0 ? 0 : 1, x)) + 1);
            return new(cycles[0], difference, patternGroups.GetIndex([.. group]));
        }

        Cell GetSameUpdate(int index)
        {
            var isInTable = index >= TableRow.FrameCount && index % TableRow.FrameCount < TableRow.FrameCount - 1;
            return isInTable ? cells[index - TableRow.FrameCount + 1] : default;
        }

        void WriteSigned(int value) => writer.Write7BitEncodedInt(value < 0 ? -2 * value - 1 : 2 * value);

        void WriteIndex(int index, int sameUpdate) => writer.Write7BitEncodedInt(index == sameUpdate ? 0 : index + 1);

        void WriteRange(DmaRange range)
        {
            writer.Write7BitEncodedInt(range.Start);
            writer.Write7BitEncodedInt(range.Length);
        }

        void WritePattern(DelayPattern pattern)
        {
            writer.Write7BitEncodedInt(pattern.RangeIndex);
            foreach (var digit in pattern.Delays) writer.Write(SoundTimer.ToDelay(digit));
        }

        void WriteAll<T>(IReadOnlyList<T> items, Action<T> write)
        {
            writer.Write7BitEncodedInt(items.Count);
            foreach (var item in items) write(item);
        }
    }

    private static byte[] Compress(byte[] content)
    {
        var compressed = new byte[BrotliEncoder.GetMaxCompressedLength(content.Length)];
        if (!BrotliEncoder.TryCompress(content, compressed, out var length, CompressionQuality, CompressionWindow)) throw new InvalidOperationException("圧縮できない");
        return compressed[..length];
    }

    private static byte[] Decompress(byte[] compressed)
    {
        using var stream = new BrotliStream(new MemoryStream(compressed), CompressionMode.Decompress);
        using var content = new MemoryStream();
        stream.CopyTo(content);
        return content.ToArray();
    }
}
