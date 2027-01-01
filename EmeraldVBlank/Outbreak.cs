namespace EmeraldVBlank;

public sealed record Outbreak
{
    public static readonly Outbreak Route102Seedot = new(102, new("タネボー", 3, 3), new(43, 127));
    public static readonly Outbreak Route102Surskit = new(102, new("アメタマ", 3, 3), new(43, 127));
    public static readonly Outbreak Route114Nuzleaf = new(114, new("コノハナ", 15, 15), new(43, 127));
    public static readonly Outbreak Route114Surskit = new(114, new("アメタマ", 15, 15), new(43, 127));
    public static readonly Outbreak Route116SkittyLv8 = new(116, new("エネコ", 8, 8), new(0, 191));
    public static readonly Outbreak Route116SkittyLv15 = new(116, new("エネコ", 15, 15), new(0, 191));
    public static readonly Outbreak Route117Seedot = new(117, new("タネボー", 13, 13), new(43, 127));
    public static readonly Outbreak Route117Surskit = new(117, new("アメタマ", 15, 15), new(43, 127));
    public static readonly Outbreak Route120Seedot = new(120, new("タネボー", 25, 25), new(43, 127));
    public static readonly Outbreak Route120Surskit = new(120, new("アメタマ", 28, 28), new(43, 127));

    public int Route { get; }
    public Slot Slot { get; }

    internal SpeciesTiming SpeciesTiming { get; }

    private Outbreak(int route, Slot slot, SpeciesTiming speciesTiming)
        => (Route, Slot, SpeciesTiming) = (route, slot, speciesTiming);
}
