using System.Diagnostics;

using EmeraldVBlank.Sound;
using EmeraldVBlank.Sound.Generate;

const string Usage = """
    measure <ROM> <テーブル名> [始まりのφ 終わりのφ]
    pack <テーブル名> <出力>
    verify <ROM> <テーブル名> <件数> [最大のφ]
    loop <ROM> <テーブル名> <上限>
    """;

switch (args)
{
    case ["measure", var rom, var song]: Measure(rom, GetSettings(song), int.MinValue, int.MaxValue); break;
    case ["measure", var rom, var song, var start, var end]: Measure(rom, GetSettings(song), int.Parse(start), int.Parse(end)); break;
    case ["pack", var song, var output]: TableWriter.Write(output, GetSettings(song), new MeasurementStore(GetSettings(song)).Load()); break;
    case ["verify", var rom, var song, var count]: Verify(rom, GetSettings(song), int.Parse(count), GetSettings(song).End); break;
    case ["verify", var rom, var song, var count, var last]: Verify(rom, GetSettings(song), int.Parse(count), int.Parse(last)); break;
    case ["loop", var rom, var song, var limit]: FindLoop(rom, GetSettings(song), int.Parse(limit)); break;
    default: Console.WriteLine(Usage); break;
}

static SongSettings GetSettings(string song) => SongSettings.Get(song);

static void Measure(string romFile, SongSettings settings, int start, int end)
{
    Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal;
    var rom = File.ReadAllBytes(romFile);
    var store = new MeasurementStore(settings);
    store.PrepareFor(rom);
    var simulator = new UpdateSimulator(rom, settings);
    var chunks = store.GetMissingChunks(start, end);
    var watch = Stopwatch.StartNew();
    foreach (var (i, chunk) in chunks.Index())
    {
        store.Save(chunk, simulator.GetRows(store.GetUpdates(chunk)));
        Console.WriteLine($"{DateTime.Now:HH:mm:ss} φ{chunk}から {i + 1}/{chunks.Count} 残り{watch.Elapsed.TotalMinutes / (i + 1) * (chunks.Count - i - 1):f0}分");
    }
}

static void Verify(string romFile, SongSettings settings, int count, int last)
{
    var random = new Random();
    var targets = Enumerable.Range(0, count).Select(_ => random.Next(settings.Start, last + 1)).Distinct().ToArray();
    var mismatches = Verifier.CountMismatches(File.ReadAllBytes(romFile), settings, targets, framesToBgm: random.Next(1500, 1700));
    Console.WriteLine($"{targets.Length * TableRow.FrameCount}フレームのうち不一致 {mismatches}");
}

static void FindLoop(string romFile, SongSettings settings, int limit)
{
    var loop = new UpdateSimulator(File.ReadAllBytes(romFile), settings).FindLoop(limit);
    Console.WriteLine(loop is var (start, period) ? $"更新{start}から{period}更新の周期" : "見つからない");
}
