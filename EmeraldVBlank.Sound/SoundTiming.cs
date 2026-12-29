namespace EmeraldVBlank.Sound;

public static class SoundTiming
{
    public static SoundUpdates Calculate(Song song, Place place, int advances, int framesToBgm, int framesFromLogoToOpening)
    {
        var updatesOfBgm = advances + 40;
        var updateCount = 1762 + framesToBgm - framesFromLogoToOpening + 3 - 1545 + updatesOfBgm;
        return new(updateCount, SoundTable.Get(song, place).GetFrames(updatesOfBgm, updateCount));
    }
}
