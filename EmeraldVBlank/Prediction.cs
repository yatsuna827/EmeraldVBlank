using System.Collections.Immutable;

using EmeraldVBlank.Sound;

using PokemonPRNG.LCG32.StandardLCG;

namespace EmeraldVBlank;

public readonly record struct Candidate(Slot Slot, int Level, Individual Individual, int Occurrences);

public sealed record Prediction(ImmutableArray<Candidate> Candidates, ImmutableArray<int> VBlankCounts, int EarlyMargin, int LateMargin)
{
    public const int Tolerance = 2;
    public const int MaxShift = 60;

    private static readonly ImmutableArray<int> _soundDmaStarts = [13845, 13846];

    public bool IsStable => Candidates.Length == 1;

    public static Prediction Predict(uint initialSeed, int advances, Lead lead, Spot spot, SaveState save, Startup startup)
    {
        var sound = SoundTiming.Calculate(spot.Song, spot.Area.Place, advances, startup.FramesToBgm, startup.FramesFromLogoToOpening);
        var seed = initialSeed;
        for (var i = 0; i < advances; i++) seed.Advance();

        var results = _soundDmaStarts
            .Select(start => Enumerable.Range(-MaxShift, 2 * MaxShift + 1)
                .ToDictionary(shift => shift, shift => RunAllPhases(seed, lead, spot, save, sound, start, shift)))
            .ToArray();

        var calculated = results.SelectMany(x => x[0]).ToArray();
        var candidates = results
            .SelectMany(x => Enumerable.Range(-Tolerance, 2 * Tolerance + 1).SelectMany(shift => x[shift]))
            .Select(x => (x.Slot, x.Level, x.Individual))
            .Distinct()
            .Select(x => new Candidate(x.Slot, x.Level, x.Individual, calculated.Count(y => (y.Slot, y.Level, y.Individual) == x)))
            .OrderByDescending(x => x.Occurrences);

        return new(
            [.. candidates],
            [.. calculated.Select(x => x.VBlankTimes.Count).Distinct().Order()],
            results.Min(x => CountMargin(x, -1)),
            results.Min(x => CountMargin(x, 1)));
    }

    private static GenerationResult[] RunAllPhases(uint seed, Lead lead, Spot spot, SaveState save, SoundUpdates sound, int soundDmaStart, int shift)
        => [.. Enumerable.Range(0, Timing.VBlank.Phases.Length)
            .Select(phase => Generation.Run(seed, lead, spot, save, sound, soundDmaStart, phase, shift))];

    private static int CountMargin(Dictionary<int, GenerationResult[]> results, int direction)
    {
        var individuals = results[0].Select(x => (x.Slot, x.Level, x.Individual)).ToHashSet();
        return Enumerable.Range(1, MaxShift)
            .TakeWhile(i => individuals.SetEquals(results[i * direction].Select(x => (x.Slot, x.Level, x.Individual))))
            .Count();
    }
}
