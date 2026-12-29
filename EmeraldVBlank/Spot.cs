using EmeraldVBlank.Sound;

namespace EmeraldVBlank;

public sealed record Spot
{
    public Area Area { get; }
    public Song Song { get; }
    public TileSet TileSet { get; }
    public int NearbyObjects { get; }

    public Spot(Area area, Song song, TileSet tileSet, int nearbyObjects)
    {
        if (!area.Songs.Contains(song))
            throw new ArgumentException($"{area} では {song} が流れない", nameof(song));
        if (!area.TileSets.Contains(tileSet))
            throw new ArgumentException($"{area} に、野生のポケモンが出る {tileSet} のタイルがない", nameof(tileSet));
        ArgumentOutOfRangeException.ThrowIfNegative(nearbyObjects);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(nearbyObjects, area.ObjectCount);

        (Area, Song, TileSet, NearbyObjects) = (area, song, tileSet, nearbyObjects);
    }
}
