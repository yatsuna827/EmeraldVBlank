using System.Security.Cryptography;
using System.Text.Json;

namespace EmeraldVBlank.Sound.Generate;

sealed class MeasurementStore(SongSettings settings)
{
    private const int ChunkSize = 200;

    private sealed record Chunk(string?[] DmaDelays, ChunkFrame[][] Rows);

    private sealed record ChunkFrame(int[] Cycles, int[] Short, int[] Long);

    private readonly string _folder = Path.Combine("work", settings.Name);

    public void PrepareFor(byte[] rom)
    {
        Directory.CreateDirectory(_folder);
        var version = $"{typeof(MeasurementStore).Assembly.ManifestModule.ModuleVersionId} {Convert.ToHexString(SHA256.HashData(rom))}";
        var file = Path.Combine(_folder, "version.txt");
        if (!File.Exists(file)) File.WriteAllText(file, version);
        else if (File.ReadAllText(file) != version) throw new InvalidOperationException($"別のプログラムかROMで測定した結果が残っている。{Path.GetFullPath(_folder)} を消してから測定する");
    }

    public IReadOnlyList<int> GetMissingChunks(int start, int end)
        => [.. GetChunks().Where(x => x <= end && GetChunkEnd(x) >= start && !File.Exists(GetFile(x)))];

    public IEnumerable<int> GetUpdates(int chunk) => Enumerable.Range(chunk, GetChunkEnd(chunk) - chunk + 1);

    public void Save(int chunk, IEnumerable<TableRow> rows)
    {
        var delays = new IndexedSet<string?>(x => x ?? "");
        var frames = rows.Select(row => row.Frames.Select(x => new ChunkFrame(x.Cycles, GetIndexes(x.ShortDmaDelays), GetIndexes(x.LongDmaDelays))).ToArray()).ToArray();
        var file = GetFile(chunk);
        var temporary = $"{file}.{Environment.ProcessId}.tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(new Chunk([.. delays.Items], frames)));
        File.Move(temporary, file, overwrite: true);

        int[] GetIndexes(string?[] values) => [.. values.Select(delays.GetIndex)];
    }

    public IEnumerable<TableRow> Load()
    {
        if (GetMissingChunks(settings.Start, settings.End) is [var missing, ..]) throw new InvalidOperationException($"φ{missing}からの測定が終わっていない");
        return GetChunks().SelectMany(Load);
    }

    private IEnumerable<TableRow> Load(int chunk)
    {
        var (delays, rows) = JsonSerializer.Deserialize<Chunk>(File.ReadAllText(GetFile(chunk)))!;
        return rows.Select(row => new TableRow([.. row.Select(x => new FrameTimings(x.Cycles, [.. x.Short.Select(i => delays[i])], [.. x.Long.Select(i => delays[i])]))]));
    }

    private IEnumerable<int> GetChunks() => Enumerable.Range(0, (settings.End - settings.Start) / ChunkSize + 1).Select(x => settings.Start + x * ChunkSize);

    private int GetChunkEnd(int chunk) => Math.Min(chunk + ChunkSize - 1, settings.End);

    private string GetFile(int chunk) => Path.Combine(_folder, $"{chunk:d6}-{GetChunkEnd(chunk):d6}.json");
}
