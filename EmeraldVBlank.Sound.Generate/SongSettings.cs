namespace EmeraldVBlank.Sound.Generate;

readonly record struct VBlankPattern(int MaxObjects, bool IsDark = false, bool IsSurfing = false, int TileCycles = 0);

sealed record SongSettings(Song Song, Place Place, int Start, int LoopStart, int Period, IReadOnlyList<VBlankPattern> VBlankPatterns)
{
    private const int CryLeadIndoor = 156;
    private const int CryLeadOutdoor = 146;
    private const int MenuLead = 300;
    private const int MenuSelectLead = 271;
    private const string OutdoorSuffix = "-outdoor";

    private static readonly Dictionary<int, uint> _menuSounds = new()
    {
        [164] = 3, [266] = 5, [296] = 5, [325] = 5, [355] = 5, [475] = 5, [505] = 5, [582] = 5, [612] = 5,
    };

    private static readonly Dictionary<string, SongSettings> _all = new SongSettings[]
    {
        new(Song.Route101, Place.Outdoor, 301, 1408, 38400, [new(0), new(0, TileCycles: 548)]),
        new(Song.Route110, Place.Outdoor, 301, 1035, 24000, [new(0, TileCycles: 506), new(0, TileCycles: 1040), new(0), new(0, TileCycles: 548)]),
        new(Song.Route120, Place.Outdoor, 301, 1760, 230400, [new(0), new(0, TileCycles: 548)]),
        new(Song.Surfing, Place.Indoor, 301, 3517, 172800, [new(0, IsSurfing: true, TileCycles: 356), new(2, IsSurfing: true), new(1, IsDark: true, IsSurfing: true)]),
        new(Song.Surfing, Place.Outdoor, 301, 3507, 172800, [new(0, IsSurfing: true), new(0, IsSurfing: true, TileCycles: 548), new(0, IsSurfing: true, TileCycles: 260), new(0, IsSurfing: true, TileCycles: 794), new(0, IsSurfing: true, TileCycles: 506), new(0, IsSurfing: true, TileCycles: 1040)]),
        new(Song.FieryPath, Place.Indoor, 301, 2111, 30240, [new(0, TileCycles: 548), new(8), new(7, IsDark: true)]),
        new(Song.FieryPath, Place.Outdoor, 301, 2101, 30240, [new(0, TileCycles: 260), new(0, TileCycles: 794), new(0), new(0, TileCycles: 548)]),
        new(Song.Route123, Place.Outdoor, 301, 2355, 86400, [new(0), new(0, TileCycles: 548)]),
        new(Song.MeteorFalls, Place.Indoor, 301, 1750, 2592, [new(2), new(0, IsDark: true), new(0, IsDark: true, TileCycles: 548)]),
        new(Song.Route104, Place.Outdoor, 301, 2514, 9041, [new(0, TileCycles: 260), new(0, TileCycles: 794), new(0), new(0, TileCycles: 548)]),
        new(Song.Route119, Place.Outdoor, 301, 3696, 57600, [new(0, TileCycles: 506), new(0, TileCycles: 1040), new(0), new(0, TileCycles: 548)]),
        new(Song.Cycling, Place.Indoor, 301, 2454, 67200, [new(0, TileCycles: 548), new(12), new(16, IsDark: true), new(0, IsDark: true, TileCycles: 548)]),
        new(Song.Cycling, Place.Outdoor, 301, 2444, 67200, [new(0), new(0, TileCycles: 548), new(0, TileCycles: 260), new(0, TileCycles: 794), new(0, TileCycles: 506), new(0, TileCycles: 1040)]),
        new(Song.SeafloorCavern, Place.Indoor, 301, 4978, 21600, [new(12)]),
        new(Song.Sandstorm, Place.Outdoor, 301, 2068, 2400, [new(0, TileCycles: 506), new(0, TileCycles: 1040)]),
        new(Song.Underwater, Place.Outdoor, 301, 5186, 158400, [new(0)]),
        new(Song.Route113, Place.Outdoor, 301, 3284, 4050, [new(0), new(0, TileCycles: 548)]),
        new(Song.SafariZone, Place.Outdoor, 301, 972, 86400, [new(0), new(0, TileCycles: 548)]),
        new(Song.MagmaHideout, Place.Indoor, 301, 2233, 144000, [new(4)]),
        new(Song.VictoryRoad, Place.Indoor, 301, 2952, 180000, [new(2), new(16, IsDark: true)]),
        new(Song.MtPyre, Place.Indoor, 884, 2873, 3200, [new(5)]) { HasMenuSounds = true },
        new(Song.MtPyreExterior, Place.Outdoor, 301, 3113, 124800, [new(0), new(0, TileCycles: 548)]),
        new(Song.AbnormalWeather, Place.Outdoor, 301, 1382, 6400, [new(0, IsSurfing: true), new(0, IsSurfing: true, TileCycles: 548), new(0), new(0, TileCycles: 548), new(0, IsSurfing: true, TileCycles: 260), new(0, IsSurfing: true, TileCycles: 794)]),
        new(Song.BattlePyramid, Place.Indoor, 301, 4675, 208800, [new(15, IsDark: true)]),
        new(Song.BattlePike, Place.Indoor, 301, 3218, 3150, [new(0)]),
        new(Song.AlteringCave, Place.Indoor, 884, 4993, 16568, [new(0)]) { HasMenuSounds = true },
    }.ToDictionary(x => x.Name);

    public bool HasMenuSounds { get; private init; }

    public string Name => $"{(int)Song}{(Place == Place.Outdoor ? OutdoorSuffix : "")}";
    public int CryLead => Place == Place.Outdoor ? CryLeadOutdoor : CryLeadIndoor;
    public int Lead => HasMenuSounds ? MenuLead : CryLead;
    public int? SelectSoundLead => HasMenuSounds ? MenuSelectLead : null;
    public IReadOnlyDictionary<int, uint> MenuSounds => HasMenuSounds ? _menuSounds : new Dictionary<int, uint>();
    public int End => LoopStart + Period - 1;

    public static SongSettings Get(string name) => _all.TryGetValue(name, out var settings) ? settings : throw new ArgumentException($"設定の無い曲 {name}");
}
