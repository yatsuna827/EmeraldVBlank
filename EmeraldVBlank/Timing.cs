using System.Text.Json;

namespace EmeraldVBlank;

sealed record DivisionTiming(Segment Immediate, Dictionary<(int, int), Segment> Starts, Segment?[] Groups, Dictionary<DivisionEnd, Segment> Ends);

readonly record struct DivisionEnd(int? LastShift, int QuotientBits, bool IsDivisible);

sealed record SearchTiming(Segment Start, Segment?[][] Headers, Dictionary<string, Segment> Tiles, Dictionary<string, Segment> Saves);

sealed record EggTiming(Segment[] Levels);

sealed record LeadTiming(
    Segment Level,
    Segment[][]?[][][] Steps,
    Segment[]?[][][] LastSteps,
    Segment[]?[][] WaterLastSteps,
    Segment[]?[][][] FixedGenderLastSteps,
    Segment[]?[] SynchronizeLastSteps,
    Segment[] Synchronize);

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
            [.. search.GetProperty("headers").EnumerateArray().Select(x => x.EnumerateArray().Select(GetOrNull).ToArray())],
            GetByName(search.GetProperty("tile")),
            GetByName(search.GetProperty("save")));
        Slots = GetAll(generation.GetProperty("slots"));
        WaterSlots = GetAll(generation.GetProperty("waterSlots"));
        Nature = Get(generation.GetProperty("nature"));
        Retry = Get(generation.GetProperty("retry"));
        Egg = new(GetAll(generation.GetProperty("egg").GetProperty("level")));
        var lead = generation.GetProperty("lead");
        Lead = new(
            Get(lead.GetProperty("level")),
            [.. lead.GetProperty("steps").EnumerateArray().Select(x => x.EnumerateArray().Select(GetSteps).ToArray())],
            [.. lead.GetProperty("lastSteps").EnumerateArray().Select(x => x.EnumerateArray().Select(GetByOrder).ToArray())],
            [.. lead.GetProperty("waterLastSteps").EnumerateArray().Select(GetByOrder)],
            [.. lead.GetProperty("fixedGenderLastSteps").EnumerateArray().Select(x => x.EnumerateArray().Select(GetByOrder).ToArray())],
            GetByOrder(lead.GetProperty("ownLastSteps").GetProperty("Synchronize0")),
            GetAll(lead.GetProperty("synchronize")));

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
