namespace EmeraldVBlank.Sound.Generate;

static class Verifier
{
    private const int FramesFromLogoToOpening = 3;
    private const int UpdatesOfBgmAtZeroAdvances = 40;

    public static int CountMismatches(byte[] rom, SongSettings settings, IReadOnlyCollection<int> targets, int framesToBgm)
    {
        var driver = new SoundDriver(rom, settings.Song);
        var timer = new SoundTimer();
        var ranges = DmaRanges.Get(settings);
        var bgm = new GbaMemory(rom);
        var expected = targets.Order().ToDictionary(x => x, x => SoundTiming.Calculate(settings.Song, settings.Place, x - UpdatesOfBgmAtZeroAdvances, framesToBgm, FramesFromLogoToOpening));

        var (_, first) = expected.First();
        var updatesBeforeFirst = expected.Keys.First() - 1;
        driver.Memory.Iwram[SoundDriver.CounterOffset] = (byte)((GetCounter(first.UpdateCount) + updatesBeforeFirst) % UpdateSimulator.CounterCount);
        driver.PassVSync(usesMemo: false);

        var mismatches = 0;
        var updates = 1;
        foreach (var (target, table) in expected)
        {
            for (; updates < target - settings.Lead; updates++) PassUpdate(() => PlayMenuSound(updates));

            bgm.CopyFrom(driver.Memory);
            for (var lead = settings.Lead; lead > 0; lead--) PassUpdate(() => driver.PlayScene(settings, lead, usesMemo: false));
            for (var frame = 0; frame < TableRow.FrameCount; frame++)
            {
                var updateCount = table.UpdateCount + frame;
                if (driver.Memory.Iwram[SoundDriver.CounterOffset] != GetCounter(updateCount)) throw new InvalidOperationException("カウンタが想定と違う");

                var beforeMeasurement = new GbaMemory(rom);
                beforeMeasurement.CopyFrom(driver.Memory);
                var mixingCycles = driver.MeasureMainWithoutMemo(isBeforeGeneration: frame == 0);
                var frameRanges = frame == 0 ? ranges.First : ranges.Later;
                var timings = timer.Measure(driver.Events, mixingCycles, frameRanges);
                if (!IsSame(table.Frames[frame], table.IsLong(frame) ? timings.Long : timings.Short, frameRanges))
                {
                    mismatches++;
                    Console.WriteLine($"不一致 φ{target} フレーム{frame} BGMまで{framesToBgm}フレーム");
                }
                driver.Memory.CopyFrom(beforeMeasurement);
                PassUpdate(() => driver.PlayScene(settings, -frame, usesMemo: false));
            }
            driver.Memory.CopyFrom(bgm);
        }
        return mismatches;

        void PassUpdate(Action play)
        {
            play();
            driver.PassMainWithoutMemo();
            driver.PassVSync(usesMemo: false);
        }

        void PlayMenuSound(int update)
        {
            if (settings.MenuSounds.TryGetValue(update - 1, out var sound)) driver.PlaySound(sound);
        }
    }

    private static int GetCounter(int updateCount) => UpdateSimulator.CounterCount - 1 - (updateCount + UpdateSimulator.CounterCount - 2) % UpdateSimulator.CounterCount;

    private static bool IsSame(SoundFrame frame, Timing timing, IReadOnlyList<DmaRange> ranges)
    {
        if (frame.Cycles != timing.Cycles) return false;

        var offsets = ranges.SelectMany(x => Enumerable.Range(x.Start, x.Length));
        var delays = timing.DmaDelays?.Select(x => (int)SoundTimer.ToDelay(x)) ?? offsets.Select(_ => SoundTimer.DefaultDmaDelay);
        return offsets.Select(frame.GetDmaDelay).SequenceEqual(delays);
    }
}
