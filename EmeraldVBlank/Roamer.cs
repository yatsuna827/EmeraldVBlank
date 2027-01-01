namespace EmeraldVBlank;

public sealed record Roamer
{
    public static readonly Roamer Route110 = new(110);
    public static readonly Roamer Route111 = new(111);
    public static readonly Roamer Route117 = new(117);
    public static readonly Roamer Route118 = new(118);
    public static readonly Roamer Route119 = new(119);
    public static readonly Roamer Route120 = new(120);
    public static readonly Roamer Route121 = new(121);
    public static readonly Roamer Route122 = new(122);
    public static readonly Roamer Route123 = new(123);
    public static readonly Roamer Route124 = new(124);
    public static readonly Roamer Route125 = new(125);
    public static readonly Roamer Route126 = new(126);
    public static readonly Roamer Route127 = new(127);
    public static readonly Roamer Route128 = new(128);
    public static readonly Roamer Route129 = new(129);
    public static readonly Roamer Route130 = new(130);
    public static readonly Roamer Route131 = new(131);
    public static readonly Roamer Route132 = new(132);
    public static readonly Roamer Route133 = new(133);
    public static readonly Roamer Route134 = new(134);

    public int Route { get; }

    private Roamer(int route) => Route = route;
}
