using System.Collections.Immutable;

namespace EmeraldVBlank.Sound;

public sealed record SoundUpdates(int UpdateCount, ImmutableArray<SoundFrame> Frames)
{
    public bool IsLong(int frame) => IsLongUpdate(UpdateCount + frame);

    internal static bool IsLongUpdate(int updateCount) => updateCount % 7 == 0;
}
