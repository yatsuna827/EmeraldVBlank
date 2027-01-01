using System.Text.Json;

namespace EmeraldVBlank;

sealed record DivisionTiming(Segment Immediate, Dictionary<(int, int), Segment> Starts, Segment?[] Groups, Dictionary<DivisionEnd, Segment> Ends);

readonly record struct DivisionEnd(int? LastShift, int QuotientBits, bool IsDivisible);

sealed record SearchTiming(Segment Start, Segment?[][] Headers, Dictionary<string, Segment> Tiles);

sealed record RoamerTiming(Dictionary<MapMatch, Segment> Land, Dictionary<MapMatch, Segment> Water);

sealed record OutbreakTiming(Dictionary<MapMatch, Segment> Checks, Segment Fails, Segment AppearsWithEgg, Segment AppearsWithLead);

sealed record BeginTiming(Segment Land, Segment Water);

sealed record EggTiming(BeginTiming Begin, Segment[] Levels);

sealed record LeadTiming(
    BeginTiming Begin,
    Segment Level,
    Segment[][]?[][][] Steps,
    Segment[]?[][][] LastSteps,
    Segment[]?[][] WaterLastSteps,
    Segment[]?[][][] FixedGenderLastSteps,
    Dictionary<(LeadAbility, int), Segment[]?[]> OwnLastSteps,
    Segment[] Synchronize,
    Segment MagnetPullFails,
    Segment StaticFails,
    Segment StaticOnWaterFails,
    ScanTiming Scan,
    Segment?[][] LevelAbility,
    CuteCharmTiming CuteCharm);

sealed record ScanTiming(
    Segment Start,
    Segment?[][] Slots,
    Segment?[] Found,
    Segment?[] MagnetPullEmpty,
    Segment?[] StaticEmpty,
    Segment?[] StaticOnWaterEmpty,
    Segment Chosen);

sealed record CuteCharmTiming(
    Segment Failed,
    Segment Succeeded,
    Segment[][]?[] GenderSteps,
    Segment[]?[][] LastGenderSteps,
    Segment Nature,
    Segment Retry,
    Segment[] RetryGender,
    Segment[] First);

sealed record AcceptTiming(Segment First, Segment[][] Between, Segment[] Orders, Dictionary<int, Segment> Species, Segment?[] Bodies);

sealed record TransferTiming(Segment Start, Segment Transfer, Segment End, Segment EndInDark);

sealed record VBlankTiming(
    Segment First,
    Segment FirstInDark,
    Segment Later,
    Segment LaterInDark,
    TransferTiming Transfers,
    Segment After,
    Segment LoopWithLButtonA,
    Segment Loop,
    (int Wait, Segment? Remainder)[] Phases)
{
    public IEnumerable<Segment> GetFirst(bool isDark, int transfers)
        => transfers == 0
            ? [isDark ? FirstInDark : First]
            : [Transfers.Start, .. Enumerable.Repeat(Transfers.Transfer, transfers - 1), isDark ? Transfers.EndInDark : Transfers.End];

    public Segment GetLater(bool isDark) => isDark ? LaterInDark : Later;
}

static class Timing
{
    private const int HBlankDmaDelayOffset = 22;

    public static readonly DivisionTiming Division;
    public static readonly DivisionTiming SignedDivision;
    public static readonly SearchTiming Search;
    public static readonly RoamerTiming Roamer;
    public static readonly OutbreakTiming Outbreak;
    public static readonly Segment[] Slots;
    public static readonly Segment[] WaterSlots;
    public static readonly Segment Nature;
    public static readonly Segment Retry;
    public static readonly AcceptTiming Accept;
    public static readonly EggTiming Egg;
    public static readonly LeadTiming Lead;
    public static readonly VBlankTiming VBlank;

    static Timing()
    {
        using var stream = typeof(Timing).Assembly.GetManifestResourceStream("Timing.json")!;
        using var document = JsonDocument.Parse(stream);
        var root = document.RootElement;
        var returns = root.GetProperty("returns").EnumerateArray().Select(x => ReadDelays(x.GetString()!)).ToArray();
        var segments = root.GetProperty("segments").EnumerateArray().Select(x => ReadSegment(x, returns)).ToArray();

        Division = ReadDivision(root.GetProperty("division"));
        SignedDivision = ReadDivision(root.GetProperty("signedDivision"));

        var generation = root.GetProperty("generation");
        var search = generation.GetProperty("encounter");
        Search = new(
            Get(search.GetProperty("start")),
            GetTable(search.GetProperty("headers")),
            GetByName(search.GetProperty("tile")));
        var roamer = search.GetProperty("roamer");
        Roamer = new(
            GetByMatch(roamer.GetProperty("Land"), [MapMatch.None, MapMatch.OtherGroup, MapMatch.OtherNumber, MapMatch.Same]),
            GetByMatch(roamer.GetProperty("Water"), [MapMatch.None, MapMatch.OtherGroup, MapMatch.OtherNumber, MapMatch.Same]));
        var appears = search.GetProperty("outbreakAppears");
        Outbreak = new(
            GetByMatch(search.GetProperty("outbreak"), [MapMatch.None, MapMatch.OtherNumber, MapMatch.OtherGroup, MapMatch.Same]),
            Get(search.GetProperty("outbreakFails")),
            Get(appears.GetProperty("Egg")),
            Get(appears.GetProperty("Lead")));
        var begin = search.GetProperty("begin");
        Slots = GetAll(generation.GetProperty("slots"));
        WaterSlots = GetAll(generation.GetProperty("waterSlots"));
        Nature = Get(generation.GetProperty("nature"));
        Retry = Get(generation.GetProperty("retry"));
        Egg = new(GetBegin(begin.GetProperty("Egg")), GetAll(generation.GetProperty("egg").GetProperty("level")));
        var lead = generation.GetProperty("lead");
        var fails = lead.GetProperty("abilityFails");
        var scan = lead.GetProperty("scan");
        var empty = scan.GetProperty("empty");
        var cuteCharm = lead.GetProperty("cuteCharm");
        Lead = new(
            GetBegin(begin.GetProperty("Lead")),
            Get(lead.GetProperty("level")),
            [.. lead.GetProperty("steps").EnumerateArray().Select(x => x.EnumerateArray().Select(GetSteps).ToArray())],
            [.. lead.GetProperty("lastSteps").EnumerateArray().Select(x => x.EnumerateArray().Select(GetByOrder).ToArray())],
            [.. lead.GetProperty("waterLastSteps").EnumerateArray().Select(GetByOrder)],
            [.. lead.GetProperty("fixedGenderLastSteps").EnumerateArray().Select(x => x.EnumerateArray().Select(GetByOrder).ToArray())],
            lead.GetProperty("ownLastSteps").EnumerateObject().ToDictionary(x => (Enum.Parse<LeadAbility>(x.Name[..^1]), x.Name[^1] - '0'), x => GetByOrder(x.Value)),
            GetAll(lead.GetProperty("synchronize")),
            Get(fails.GetProperty("MagnetPull")),
            Get(fails.GetProperty("Static")),
            Get(fails.GetProperty("StaticWater")),
            new(
                Get(scan.GetProperty("start")),
                GetTable(scan.GetProperty("slots")),
                GetAllOrNull(scan.GetProperty("found")),
                GetAllOrNull(empty.GetProperty("MagnetPull")),
                GetAllOrNull(empty.GetProperty("Static")),
                GetAllOrNull(empty.GetProperty("StaticWater")),
                Get(scan.GetProperty("chosen"))),
            GetTable(lead.GetProperty("levelAbility")),
            new(
                Get(cuteCharm.GetProperty("failed")),
                Get(cuteCharm.GetProperty("succeeded")),
                GetSteps(cuteCharm.GetProperty("genderSteps")),
                [.. cuteCharm.GetProperty("lastGenderSteps").EnumerateArray().Select(GetByOrder)],
                Get(cuteCharm.GetProperty("nature")),
                Get(cuteCharm.GetProperty("retry")),
                GetAll(cuteCharm.GetProperty("retryGender")),
                GetAll(cuteCharm.GetProperty("first"))));

        var accept = generation.GetProperty("accept");
        Accept = new(
            Get(accept.GetProperty("first")),
            [.. accept.GetProperty("between").EnumerateArray().Select(GetAll)],
            GetAll(accept.GetProperty("orders")),
            accept.GetProperty("species").EnumerateObject().ToDictionary(x => int.Parse(x.Name), x => Get(x.Value)),
            [.. accept.GetProperty("bodies").EnumerateArray().Select(GetOrNull)]);

        var vblank = root.GetProperty("vblank");
        var transfers = vblank.GetProperty("transfers");
        VBlank = new(
            Get(vblank.GetProperty("first")[0]),
            Get(vblank.GetProperty("first")[1]),
            Get(vblank.GetProperty("later")[0]),
            Get(vblank.GetProperty("later")[1]),
            new(
                Get(transfers.GetProperty("start")),
                Get(transfers.GetProperty("transfer")),
                Get(transfers.GetProperty("ends")[0]),
                Get(transfers.GetProperty("ends")[1])),
            Get(vblank.GetProperty("after")),
            Get(vblank.GetProperty("loops")[0]),
            Get(vblank.GetProperty("loops")[1]),
            [.. vblank.GetProperty("phases").EnumerateArray().Select(x => (x[0].GetInt32(), x.GetArrayLength() > 1 ? Get(x[1]) : null))]);

        Segment Get(JsonElement index) => segments[index.GetInt32()];
        Segment? GetOrNull(JsonElement index) => index.GetInt32() < 0 ? null : Get(index);
        Segment?[] GetAllOrNull(JsonElement indexes) => [.. indexes.EnumerateArray().Select(GetOrNull)];
        Segment?[][] GetTable(JsonElement rows) => [.. rows.EnumerateArray().Select(GetAllOrNull)];
        Dictionary<MapMatch, Segment> GetByMatch(JsonElement x, MapMatch[] order) => order.Zip(GetAll(x)).ToDictionary(y => y.First, y => y.Second);
        BeginTiming GetBegin(JsonElement x) => new(Get(x.GetProperty("Land")), Get(x.GetProperty("Water")));
        Segment[] GetAll(JsonElement indexes) => [.. indexes.EnumerateArray().Select(Get)];
        Dictionary<string, Segment> GetByName(JsonElement x) => x.EnumerateObject().ToDictionary(y => y.Name, y => Get(y.Value));
        Segment[][]?[] GetSteps(JsonElement orders) => [.. orders.EnumerateArray()
            .Select(steps => steps.ValueKind == JsonValueKind.Null ? null : steps.EnumerateArray().Select(GetAll).ToArray())];
        Segment[]?[] GetByOrder(JsonElement orders) => [.. orders.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.Null ? null : GetAll(x))];
        DivisionTiming ReadDivision(JsonElement x) => new(
            Get(x.GetProperty("immediate")),
            x.GetProperty("starts").EnumerateObject().ToDictionary(y => ReadShifts(y.Name), y => Get(y.Value)),
            [.. x.GetProperty("groups").EnumerateArray().Select(GetOrNull)],
            x.GetProperty("ends").EnumerateObject().ToDictionary(y => ReadEnd(y.Name), y => Get(y.Value)));
    }

    private static (int, int) ReadShifts(string name)
    {
        var x = name.Split('/');
        return (int.Parse(x[0]), int.Parse(x[1]));
    }

    private static DivisionEnd ReadEnd(string name)
    {
        var x = name.Split('/');
        return new(x[0] == "early" ? null : int.Parse(x[0][1..]), int.Parse(x[1]), x.Length > 2);
    }

    private static Segment ReadSegment(JsonElement x, byte[][] returns) => new(
        ReadDelays(x, "dma"),
        [.. ReadDelays(x, "hblank").Select(y => (sbyte)(y - HBlankDmaDelayOffset))],
        ReadDelays(x, "wait"),
        ReadDelays(x, "extra"),
        ReadReturns(x, returns),
        x.TryGetProperty("reads", out var reads) ? [.. reads.EnumerateArray().Select(y => (y[0].GetInt32(), y[1].GetInt32()))] : [],
        x.TryGetProperty("overlap", out var overlap) ? overlap.GetInt32() : 0);

    private static byte[] ReadDelays(JsonElement x, string name)
        => x.TryGetProperty(name, out var value) ? ReadDelays(value.GetString()!) : [];

    private static byte[] ReadDelays(string value) => [.. value.Select(ReadDelay)];

    private static byte[]?[] ReadReturns(JsonElement x, byte[][] returns)
    {
        if (!x.TryGetProperty("boundaries", out var boundaries)) return [];

        var indexes = x.GetProperty("returns").GetString()!;
        var result = new byte[]?[x.GetProperty("dma").GetString()!.Length];
        var offset = 0;
        var boundary = 0;
        foreach (var (i, distance) in boundaries.GetString()!.Index())
        {
            boundary += ReadDelay(distance);
            while (offset <= boundary) result[offset++] = returns[ReadDelay(indexes[2 * i]) * 36 + ReadDelay(indexes[2 * i + 1])];
        }
        return result;
    }

    public static byte ReadDelay(char c) => (byte)(c <= '9' ? c - '0' : c - 'a' + 10);
}
