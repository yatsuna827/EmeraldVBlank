namespace EmeraldVBlank.Sound;

public static class SoundTiming
{
    private const int BgmUpdatesBeforeAdvances = 40;

    public static SoundUpdates Calculate(Song song, Place place, int advances, int framesToBgm, int framesFromLogoToOpening)
    {
        var table = SoundTable.Get(song, place);
        var minAdvances = table.Start - BgmUpdatesBeforeAdvances;
        if (advances < minAdvances) throw new NotImplementedException($"指定されたマップと曲で対応している消費数よりも少ない消費数 {advances} が指定されました。{minAdvances} 以上を指定してください。");

        var updatesOfBgm = advances + BgmUpdatesBeforeAdvances;
        var updateCount = 1762 + framesToBgm - framesFromLogoToOpening + 3 - 1545 + updatesOfBgm;
        return new(updateCount, table.GetFrames(updatesOfBgm, updateCount));
    }
}
