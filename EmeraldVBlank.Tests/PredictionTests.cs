using EmeraldVBlank.Sound;

namespace EmeraldVBlank.Tests;

public class PredictionTests
{
    private static readonly SaveState _save = new(IsLButtonA: true, Roamer: Roamer.Route110, Outbreak: null);

    [Fact]
    public void 実機で出た個体が候補に入る()
    {
        var misses = File.ReadLines("Data/records.csv").Skip(1).AsParallel().WithDegreeOfParallelism(3).Where(line =>
        {
            var x = line.Split(',');
            var area = x[0] switch { "VictoryRoad1F" => Area.VictoryRoad1F, "FieryPath" => Area.FieryPath, _ => Area.MtPyre1F };
            var y = x[1].Split(' ');
            var lead = y[0] == "Egg" ? Lead.Egg : new Lead(Convert.ToUInt32(y[0], 16), Enum.Parse<LeadAbility>(y[1]), int.Parse(y[2]));
            var advances = int.Parse(x[2]);
            var startup = new Startup(int.Parse(x[3]), int.Parse(x[4]));

            var prediction = Prediction.Predict(0x19ECD559, advances, lead, new Spot(area, area.Songs[0], area.TileSets[0], 0), _save, startup);

            return !prediction.Candidates.Any(c => x[6].Split('|').Contains(((WildEncounter)c.Encounter).Individual.ToString()));
        }).ToArray();

        Assert.Empty(misses);
    }

    [Fact]
    public void 割り込み境界付近を踏む条件では候補が複数になる()
    {
        var prediction = Prediction.Predict(0x19ECD559, 3979, new Lead(0x00037106, LeadAbility.Synchronize, 0), new Spot(Area.VictoryRoad1F, Song.VictoryRoad, TileSet.Secondary, 0), _save, new Startup(1548, 3));

        Assert.False(prediction.IsStable);
        Assert.Equal(
            ["58FE4772 26-25-26-21-30-26", "5A7269F3 10-2-7-19-23-24"],
            prediction.Candidates.Select(c => ((WildEncounter)c.Encounter).Individual.ToString()).Order());
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void 近くにある物の数がマップにある数の範囲外なら例外になる(int nearbyObjects)
        => Assert.Throws<ArgumentOutOfRangeException>(() => new Spot(Area.VictoryRoad1F, Song.VictoryRoad, TileSet.Secondary, nearbyObjects));

    [Fact]
    public void 徘徊ポケモンが同じ道路にいると候補に入る()
    {
        var spot = new Spot(Area.Get("0.33"), Area.Get("0.33").Songs[0], Area.Get("0.33").TileSets[0], 0);

        var encounters = Enumerable.Range(2000, 40)
            .Select(advances => Prediction.Predict(0x19ECD559, advances, Lead.Egg, spot, new SaveState(true, Roamer.Route118, null), new Startup(1548, 3)))
            .SelectMany(x => x.Candidates.Select(c => c.Encounter));

        Assert.Contains(new RoamerEncounter(), encounters);
    }

    [Fact]
    public void その場所で流れない曲なら例外になる()
        => Assert.Throws<ArgumentException>(() => new Spot(Area.VictoryRoad1F, Song.Route110, TileSet.Secondary, 0));

    [Fact]
    public void その場所にないタイルなら例外になる()
        => Assert.Throws<ArgumentException>(() => new Spot(Area.VictoryRoad1F, Song.VictoryRoad, TileSet.Primary, 0));

    [Fact]
    public void すべての場所と曲で生成の直前のVBlankの処理を計算できる()
    {
        var failures = new HashSet<string>();
        foreach (var area in Area.All)
        {
            foreach (var song in area.Songs)
            {
                for (var nearbyObjects = 0; nearbyObjects <= area.ObjectCount; nearbyObjects++)
                {
                    var spot = new Spot(area, song, area.TileSets[0], nearbyObjects);
                    for (var advances = 900; advances < 5000; advances += 37)
                    {
                        var frame = SoundTiming.Calculate(song, area.Place, advances, framesToBgm: 1548, framesFromLogoToOpening: 3).Frames[0];
                        foreach (var phase in Timing.VBlank.Phases)
                        {
                            foreach (var start in new[] { 13845, 13846 })
                            {
                                var dma = new DmaSchedule(start, area.IsDark);
                                try { Clock.PassFirstVBlank(spot, _save, frame, phase, ref dma); }
                                catch (NotImplementedException e) { failures.Add($"{area} {song} {nearbyObjects} {e.Message}"); }
                            }
                        }
                    }
                }
            }
        }

        Assert.Empty(failures);
    }

    [Fact]
    public void すべての場所と曲で予測できる()
    {
        var lead = new Lead(0x00037106, LeadAbility.Synchronize, 0);
        foreach (var area in Area.All)
        {
            foreach (var song in area.Songs)
            {
                foreach (var nearbyObjects in new[] { 0, area.ObjectCount }.Distinct())
                {
                    var spot = new Spot(area, song, area.TileSets[^1], nearbyObjects);

                    var prediction = Prediction.Predict(0x19ECD559, 2000, lead, spot, _save, new Startup(1548, 3));

                    Assert.NotEmpty(prediction.Candidates);
                }
            }
        }
    }
}
