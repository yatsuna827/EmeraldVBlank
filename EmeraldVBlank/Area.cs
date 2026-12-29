using System.Collections.Immutable;
using System.Text.Json;

using EmeraldVBlank.Sound;

namespace EmeraldVBlank;

public sealed record Slot(string Species, int MinLevel, int MaxLevel);

public enum TileSet
{
    Primary,
    Secondary,
}

enum FixedGender
{
    None,
    Male,
    FemaleOrGenderless,
}

sealed record SpeciesTiming(int Cycles, FixedGender FixedGender);

public sealed class Area
{
    private static readonly JsonSerializerOptions _options = new() { PropertyNameCaseInsensitive = true };
    private static readonly Dictionary<string, Area> _areas = Read();

    public static ImmutableArray<Area> All { get; } = [.. _areas.Values];
    public static Area VictoryRoad1F => Get("24.43");
    public static Area VictoryRoadB1F => Get("24.44");
    public static Area FieryPath => Get("24.14");
    public static Area GraniteCaveB1F => Get("24.8");
    public static Area MtPyre1F => Get("24.15");

    public string Id { get; }
    public string Name { get; }
    public bool IsWater { get; }
    public ImmutableArray<Song> Songs { get; }
    public ImmutableArray<TileSet> TileSets { get; }
    public ImmutableArray<Slot> Slots { get; }
    public int ObjectCount { get; }

    internal Place Place { get; }
    internal bool IsDark { get; }
    internal bool IsInRoamerGroup { get; }
    internal ImmutableArray<bool> IsSameGroupHeaders { get; }
    internal ImmutableArray<SpeciesTiming> SpeciesTimings { get; }

    private readonly string _search;
    private readonly Dictionary<string, int> _tileCycles;

    public static Area Get(string id) => _areas.TryGetValue(id, out var area) ? area : throw new ArgumentException($"{id} では野生のポケモンが出ない", nameof(id));

    internal string GetTileKey(TileSet tileSet) => $"{(IsWater ? "Water" : "Land")}/{(int)tileSet}{_search}";

    internal int GetTileCycles(Song song) => _tileCycles[song.ToString()];

    public override string ToString() => $"{Id} {Name}";

    private Area(AreaData data, int[] headerGroups)
    {
        const int roamerGroup = 0;

        var group = int.Parse(data.Id[..data.Id.IndexOf('.')]);
        (Id, Name, IsWater, ObjectCount, IsDark, _tileCycles) = (data.Id, data.Name, data.Id.EndsWith("-water"), data.ObjectCount, data.IsDark, data.Songs);
        _search = data.Search is null ? "" : $"/{data.Search}";
        Place = Enum.Parse<Place>(data.Place);
        Songs = [.. data.Songs.Keys.Select(Enum.Parse<Song>)];
        TileSets = [.. data.TileSets.Select(Enum.Parse<TileSet>)];
        IsInRoamerGroup = group == roamerGroup;
        IsSameGroupHeaders = [.. headerGroups.Take(data.Header).Select(x => x == group)];
        Slots = [.. data.Slots.Select(x => new Slot(x[0].GetString()!, x[1].GetInt32(), x[2].GetInt32()))];
        SpeciesTimings = [.. data.Slots.Select(x => new SpeciesTiming(x[3].GetInt32(), (FixedGender)x[4].GetInt32()))];
    }

    private static Dictionary<string, Area> Read()
    {
        using var stream = typeof(Area).Assembly.GetManifestResourceStream("Areas.json")!;
        var data = JsonSerializer.Deserialize<AreasData>(stream, _options)!;
        return data.Areas.ToDictionary(x => x.Id, x => new Area(x, data.HeaderGroups));
    }

    private sealed record AreasData(int[] HeaderGroups, AreaData[] Areas);

    private sealed record AreaData(
        string Id,
        string Name,
        Dictionary<string, int> Songs,
        string Place,
        string[] TileSets,
        int Header,
        string? Search,
        bool IsDark,
        int ObjectCount,
        JsonElement[][] Slots);
}
