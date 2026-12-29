namespace EmeraldVBlank.Sound.Tests;

public class SoundTimingTests
{
    [Fact]
    public void サウンド処理の時間が命令単位の計算と一致する()
    {
        const string Digits = "0123456789abcdefghijklmnopqrstuvwxyz";
        var offsets = File.ReadLines("Data/ranges.csv").Skip(1).Select(x => x.Split(','))
            .ToLookup(x => (x[0], bool.Parse(x[1])), x => Enumerable.Range(int.Parse(x[2]), int.Parse(x[3])));
        var mismatches = new List<string>();
        foreach (var line in File.ReadLines("Data/sounds.csv").Skip(1))
        {
            var x = line.Split(',');
            var table = x[0].Split('-');

            var sound = SoundTiming.Calculate((Song)int.Parse(table[0]), table.Length > 1 ? Place.Outdoor : Place.Indoor, int.Parse(x[1]), int.Parse(x[2]), int.Parse(x[3]));

            var expected = x[4].Split(' ').Select(f => f.Split(':'));
            foreach (var (frame, values) in expected.Index())
            {
                var delays = offsets[(x[0], frame == 0)].SelectMany(r => r).Select(sound.Frames[frame].GetDmaDelay).ToArray();
                var expectedDelays = values is [_, var digits] ? digits.Select(d => Digits.IndexOf(d)) : delays.Select(_ => 18);
                if (sound.Frames[frame].Cycles != int.Parse(values[0]) || !delays.SequenceEqual(expectedDelays)) mismatches.Add($"{line} フレーム{frame}");
            }
        }

        Assert.Empty(mismatches);
    }

    [Theory]
    [InlineData(Song.Route101, Place.Outdoor, 38400)]
    [InlineData(Song.Route110, Place.Outdoor, 24000)]
    [InlineData(Song.Route120, Place.Outdoor, 230400)]
    [InlineData(Song.Surfing, Place.Indoor, 172800)]
    [InlineData(Song.Surfing, Place.Outdoor, 172800)]
    [InlineData(Song.FieryPath, Place.Indoor, 30240)]
    [InlineData(Song.FieryPath, Place.Outdoor, 30240)]
    [InlineData(Song.Route123, Place.Outdoor, 86400)]
    [InlineData(Song.MeteorFalls, Place.Indoor, 2592)]
    [InlineData(Song.Route104, Place.Outdoor, 9041)]
    [InlineData(Song.Route119, Place.Outdoor, 57600)]
    [InlineData(Song.Cycling, Place.Indoor, 67200)]
    [InlineData(Song.Cycling, Place.Outdoor, 67200)]
    [InlineData(Song.SeafloorCavern, Place.Indoor, 21600)]
    [InlineData(Song.Sandstorm, Place.Outdoor, 2400)]
    [InlineData(Song.Underwater, Place.Outdoor, 158400)]
    [InlineData(Song.Route113, Place.Outdoor, 4050)]
    [InlineData(Song.SafariZone, Place.Outdoor, 86400)]
    [InlineData(Song.MagmaHideout, Place.Indoor, 144000)]
    [InlineData(Song.VictoryRoad, Place.Indoor, 180000)]
    [InlineData(Song.MtPyre, Place.Indoor, 3200)]
    [InlineData(Song.MtPyreExterior, Place.Outdoor, 124800)]
    [InlineData(Song.AbnormalWeather, Place.Outdoor, 6400)]
    [InlineData(Song.BattlePyramid, Place.Indoor, 208800)]
    [InlineData(Song.BattlePike, Place.Indoor, 3150)]
    [InlineData(Song.AlteringCave, Place.Indoor, 16568)]
    public void 曲が1周した後も同じ時間になる(Song song, Place place, int period)
    {
        var expected = SoundTiming.Calculate(song, place, 5200, 1548, 3);

        var actual = SoundTiming.Calculate(song, place, 5200 + period, 1548 + 105 * 40 - period % 105, 3);

        Assert.Equal(expected.Frames.Select(f => f.Cycles), actual.Frames.Select(f => f.Cycles));
    }
}
