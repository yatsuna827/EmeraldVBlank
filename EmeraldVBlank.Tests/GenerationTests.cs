using EmeraldVBlank.Sound;

namespace EmeraldVBlank.Tests;

public class GenerationTests
{
    [Fact]
    public void 個体と割り込みの位置と終わりの位置が命令単位の計算と一致する()
    {
        var mismatches = new List<string>();
        foreach (var line in File.ReadLines("Data/timings.csv").Skip(1))
        {
            var x = line.Split(',');
            var area = x[0] switch
            {
                "VictoryRoad1F" => Area.VictoryRoad1F,
                "VictoryRoadB1F" => Area.VictoryRoadB1F,
                "FieryPath" => Area.FieryPath,
                "GraniteCaveB1F" => Area.GraniteCaveB1F,
                _ => Area.MtPyre1F,
            };
            var y = x[1].Split(' ');
            var lead = y[0] == "Egg" ? Lead.Egg : new Lead(Convert.ToUInt32(y[0], 16), Enum.Parse<LeadAbility>(y[1]), int.Parse(y[2]));
            var seed = Convert.ToUInt32(x[2], 16);
            var frames = x[6].Split(' ').Select(f => f.Split(':'))
                .Select(f => new SoundFrame(int.Parse(f[0]), f.Length > 1 ? [ReadDmaDelays(f[1])] : []));
            var sound = new SoundUpdates(1762 + int.Parse(x[4]) - int.Parse(x[5]) + 3 - 1545 + int.Parse(x[3]) + 40, [.. frames]);

            var save = new SaveState(x[13].Contains('L'), x[13].Contains('R') ? Roamer.Route110 : null, null);
            var spot = new Spot(area, area.Songs[0], area.TileSets[0], int.Parse(x[14]));

            var result = Generation.Run(seed, lead, spot, save, sound, int.Parse(x[7]), int.Parse(x[8]), int.Parse(x[9]));

            var encounter = (WildEncounter)result.Encounter;
            var actual = $"{encounter.Individual},{string.Join(' ', result.VBlankTimes)},{result.EndTime}";
            if (actual != $"{x[10]},{x[11]},{x[12]}") mismatches.Add($"{line} → {actual}");
        }

        Assert.Empty(mismatches);
    }

    [Fact]
    public void すべての場所で個体とレベルと割り込みの位置と終わりの位置が命令単位の計算と一致する()
    {
        var tested = new HashSet<(string, TileSet)>();
        var mismatches = new List<string>();
        foreach (var line in File.ReadLines("Data/areas.csv").Skip(1))
        {
            var x = line.Split(',');
            var area = Area.Get(x[0]);
            var spot = new Spot(area, Enum.Parse<Song>(x[1]), Enum.Parse<TileSet>(x[2]), int.Parse(x[3]));
            var y = x[4].Split(' ');
            var lead = y[0] == "Egg" ? Lead.Egg : new Lead(Convert.ToUInt32(y[0], 16), Enum.Parse<LeadAbility>(y[1]), int.Parse(y[2]));
            var seed = Convert.ToUInt32(x[5], 16);
            var frames = x[9].Split(' ').Select(f => f.Split(':'))
                .Select(f => new SoundFrame(int.Parse(f[0]), f.Length > 1 ? [ReadDmaDelays(f[1])] : []));
            var sound = new SoundUpdates(1762 + int.Parse(x[7]) - int.Parse(x[8]) + 3 - 1545 + int.Parse(x[6]) + 40, [.. frames]);
            var save = new SaveState(x[13].Contains('L'), x[13].Contains('R') ? Roamer.Route110 : null, null);

            var result = Generation.Run(seed, lead, spot, save, sound, int.Parse(x[10]), int.Parse(x[11]), int.Parse(x[12]));

            var encounter = (WildEncounter)result.Encounter;
            var actual = $"{encounter.Individual},{encounter.Slot.Species},{encounter.Level},{string.Join(' ', result.VBlankTimes)},{result.EndTime}";
            if (actual != string.Join(',', x[14..])) mismatches.Add($"{line} → {actual}");
            tested.Add((area.Id, spot.TileSet));
        }

        Assert.Empty(mismatches);
        var untested = Area.All.Where(a => !a.Id.StartsWith("24.106-")).SelectMany(a => a.TileSets.Select(t => (a.Id, t))).Except(tested);
        Assert.Empty(untested);
    }

    [Fact]
    public void 徘徊と大量発生と先頭の特性があるときも命令単位の計算と一致する()
    {
        var mismatches = new List<string>();
        foreach (var line in File.ReadLines("Data/encounters.csv").Skip(1))
        {
            var x = line.Split(',');
            var spot = new Spot(Area.Get(x[0]), Enum.Parse<Song>(x[1]), Enum.Parse<TileSet>(x[2]), int.Parse(x[3]));
            var y = x[4].Split(' ');
            var lead = y[0] == "Egg" ? Lead.Egg : new Lead(Convert.ToUInt32(y[0], 16), Enum.Parse<LeadAbility>(y[1]), int.Parse(y[2]));
            var frames = x[9].Split(' ').Select(f => f.Split(':'))
                .Select(f => new SoundFrame(int.Parse(f[0]), f.Length > 1 ? [ReadDmaDelays(f[1])] : []));
            var sound = new SoundUpdates(1762 + int.Parse(x[7]) - int.Parse(x[8]) + 3 - 1545 + int.Parse(x[6]) + 40, [.. frames]);
            var outbreak = x[15] switch
            {
                "102" => Outbreak.Route102Seedot,
                "114" => Outbreak.Route114Nuzleaf,
                "116" => Outbreak.Route116SkittyLv8,
                "117" => Outbreak.Route117Seedot,
                "120" => Outbreak.Route120Seedot,
                "RS102" => Outbreak.Route102Surskit,
                "RS114" => Outbreak.Route114Surskit,
                "RS116" => Outbreak.Route116SkittyLv15,
                "RS117" => Outbreak.Route117Surskit,
                "RS120" => Outbreak.Route120Surskit,
                _ => null,
            };
            var roamer = x[14] == "" ? null : (Roamer)typeof(Roamer).GetField($"Route{x[14]}")!.GetValue(null)!;
            var save = new SaveState(x[13] == "L", roamer, outbreak);

            var result = Generation.Run(Convert.ToUInt32(x[5], 16), lead, spot, save, sound, int.Parse(x[10]), int.Parse(x[11]), int.Parse(x[12]));

            var actual = result.Encounter is WildEncounter e
                ? $"{e.Individual},{e.Slot.Species},{e.Level},{string.Join(' ', result.VBlankTimes)},{result.EndTime}"
                : "Roamer,,,,";
            if (actual != string.Join(',', x[16..])) mismatches.Add($"{line} → {actual}");
        }

        Assert.Empty(mismatches);
    }

    private static DmaDelayRange ReadDmaDelays(string value)
    {
        var delays = Enumerable.Repeat((byte)18, 26800).ToArray();
        foreach (var range in value.Split('/'))
        {
            var x = range.Split('~');
            x[1].Select(Timing.ReadDelay).ToArray().CopyTo(delays, int.Parse(x[0]));
        }
        return new(0, [.. delays]);
    }
}
