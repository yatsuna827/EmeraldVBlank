using EmeraldVBlank.Sound;

namespace EmeraldVBlank;

readonly record struct GenerationResult(Encounter Encounter, IReadOnlyList<int> VBlankTimes, int EndTime);

static class Generation
{
    private const int ScannedSlots = 12;
    private const int OutbreakProbability = 50;

    private static readonly int[] _slotThresholds = [20, 40, 50, 60, 70, 80, 85, 90, 94, 98, 99, 100];
    private static readonly int[] _waterSlotThresholds = [60, 90, 95, 99, 100];

    public static GenerationResult Run(uint seed, Lead lead, Spot spot, SaveState save, SoundUpdates sound, int soundDmaStart, int phase, int shift)
    {
        var area = spot.Area;
        var clock = new GenerationClock(seed, spot, save, sound, soundDmaStart, phase, shift);

        PassSearch();
        if (PassRoamer()) return new(new RoamerEncounter(), clock.VBlankTimes, clock.Time);

        var isOutbreak = !area.IsWater && PassOutbreak();
        var (slot, species, level) = isOutbreak
            ? (save.Outbreak!.Slot, save.Outbreak.SpeciesTiming, save.Outbreak.Slot.MinLevel)
            : PassSlotAndLevel();
        var isCuteCharm = lead.Pid is not null && species.FixedGender == FixedGender.None && PassCuteCharm();
        var nature = PassNature();
        var pid = isCuteCharm ? PassPidWithCuteCharm(species.GenderRatio) : PassPid();
        PassAccepted(pid);

        var individual = Individual.Create(pid, clock.Reads & 0xFFFF, clock.LastRand);
        return new(new WildEncounter(slot, level, individual, isOutbreak), clock.VBlankTimes, clock.Time);

        void PassSearch()
        {
            clock.Pass(Timing.Search.Start);
            foreach (var (i, isSameGroup) in area.IsSameGroupHeaders.Index()) clock.Pass(Timing.Search.Headers[i == 0 ? 0 : 1][isSameGroup ? 1 : 0]!);
            clock.Pass(Timing.Search.Tiles[area.GetTileKey(spot.TileSet)]);
        }

        bool PassRoamer()
        {
            var match = area.CompareRoamer(save.Roamer);
            clock.Pass((area.IsWater ? Timing.Roamer.Water : Timing.Roamer.Land)[match]);
            return match == MapMatch.Same && clock.LastRand % 4 == 0;
        }

        bool PassOutbreak()
        {
            var match = area.CompareOutbreak(save.Outbreak);
            clock.Pass(Timing.Outbreak.Checks[match]);
            if (match != MapMatch.Same) return false;

            var value = clock.LastRand;
            clock.Divide(value, 100, Timing.Division);
            var appears = value % 100 < OutbreakProbability;
            clock.Pass(!appears ? Timing.Outbreak.Fails : lead.Pid is null ? Timing.Outbreak.AppearsWithEgg : Timing.Outbreak.AppearsWithLead);
            return appears;
        }

        (Slot, SpeciesTiming, int) PassSlotAndLevel()
        {
            var begin = lead.Pid is null ? Timing.Egg.Begin : Timing.Lead.Begin;
            clock.Pass(area.IsWater ? begin.Water : begin.Land);
            var slot = (lead.Pid is null ? null : PassSlotAbilities()) ?? PassSlot();
            return (area.Slots[slot], area.SpeciesTimings[slot], PassLevel(area.Slots[slot], area.SpeciesTimings[slot].FixedGender));
        }

        int? PassSlotAbilities()
        {
            if (!area.IsWater && PassAbilityCheck(AbilityCheck.MagnetPull, Timing.Lead.LastSteps[lead.AbilityNumber][0]))
            {
                if (clock.LastRand % 2 == 1) clock.Pass(Timing.Lead.MagnetPullFails);
                else if (PassScan(SlotType.Steel, Timing.Lead.Scan.MagnetPullEmpty) is { } slot) return slot;
            }

            var lastSteps = area.IsWater ? Timing.Lead.WaterLastSteps[lead.AbilityNumber] : Timing.Lead.LastSteps[lead.AbilityNumber][1];
            if (!PassAbilityCheck(AbilityCheck.Static, lastSteps)) return null;
            if (clock.LastRand % 2 == 0) return PassScan(SlotType.Electric, area.IsWater ? Timing.Lead.Scan.StaticOnWaterEmpty : Timing.Lead.Scan.StaticEmpty);

            clock.Pass(area.IsWater ? Timing.Lead.StaticOnWaterFails : Timing.Lead.StaticFails);
            return null;
        }

        int? PassScan(SlotType type, Segment?[] empty)
        {
            var scan = Timing.Lead.Scan;
            var matches = new int[ScannedSlots];
            foreach (var (i, x) in area.SpeciesTimings.Index()) matches[i] = x.FirstType == type ? 1 : x.SecondType == type ? 2 : 0;
            var slots = Enumerable.Range(0, ScannedSlots).Where(i => matches[i] != 0).ToArray();

            clock.Pass(scan.Start);
            for (var i = 0; i < ScannedSlots - 1; i++) clock.Pass(scan.Slots[i == 0 ? 0 : 1][matches[i]]!);
            if (slots.Length is 0 or ScannedSlots)
            {
                clock.Pass(empty[matches[^1]]!);
                return null;
            }

            clock.Pass(scan.Found[matches[^1]]!);
            var value = clock.LastRand;
            clock.Divide(value, (uint)slots.Length, Timing.SignedDivision);
            clock.Pass(scan.Chosen);
            return slots[value % slots.Length];
        }

        int PassSlot()
        {
            var value = clock.LastRand;
            clock.Divide(value, 100, Timing.Division);
            var slot = Array.FindIndex(area.IsWater ? _waterSlotThresholds : _slotThresholds, t => value % 100 < t);
            clock.Pass((area.IsWater ? Timing.WaterSlots : Timing.Slots)[slot]);
            return slot;
        }

        int PassLevel(Slot slot, FixedGender fixedGender)
        {
            var value = clock.LastRand;
            var range = (uint)(slot.MaxLevel - slot.MinLevel + 1);
            clock.Divide(value, range, Timing.SignedDivision);
            var level = slot.MinLevel + (int)(value % range);

            if (lead.Pid is null)
            {
                clock.Pass(Timing.Egg.Levels[(int)fixedGender]);
                return level;
            }

            clock.Pass(Timing.Lead.Level);
            var lastSteps = fixedGender == FixedGender.None
                ? Timing.Lead.LastSteps[lead.AbilityNumber][2]
                : Timing.Lead.FixedGenderLastSteps[lead.AbilityNumber][(int)fixedGender - 1];
            if (!PassAbilityCheck(AbilityCheck.Level, lastSteps)) return level;

            var (timing, changed) = clock.LastRand % 2 == 0 ? (0, slot.MaxLevel) : level == slot.MinLevel ? (1, level) : (2, level - 1);
            clock.Pass(Timing.Lead.LevelAbility[timing][(int)fixedGender]!);
            return changed;
        }

        bool PassCuteCharm()
        {
            if (!PassAbilityCheck(AbilityCheck.CuteCharm, Timing.Lead.LastSteps[lead.AbilityNumber][3])) return false;

            var value = clock.LastRand;
            clock.Divide(value, 3, Timing.Division);
            if (value % 3 == 0)
            {
                clock.Pass(Timing.Lead.CuteCharm.Failed);
                return false;
            }

            clock.Pass(Timing.Lead.CuteCharm.Succeeded);
            PassSteps(Timing.Lead.CuteCharm.GenderSteps, Timing.Lead.CuteCharm.LastGenderSteps[lead.IsFemaleWithCuteCharm ? 1 : 0]);
            return true;
        }

        uint PassNature()
        {
            if (lead.Pid is { } leadPid && PassAbilityCheck(AbilityCheck.Synchronize, Timing.Lead.LastSteps[lead.AbilityNumber][4]))
            {
                var fails = clock.LastRand % 2;
                clock.Pass(Timing.Lead.Synchronize[fails]);
                if (fails == 0)
                {
                    clock.Divide(leadPid, 25, Timing.Division);
                    return leadPid % 25;
                }
            }

            var value = clock.LastRand;
            clock.Divide(value, 25, Timing.Division);
            return value % 25;
        }

        uint PassPid()
        {
            clock.Pass(Timing.Nature);
            while (true)
            {
                var pid = clock.Reads;
                clock.Divide(pid, 25, Timing.Division);
                if (pid % 25 == nature)
                {
                    clock.Pass(Timing.Accept.First);
                    return pid;
                }
                clock.Pass(Timing.Retry);
            }
        }

        uint PassPidWithCuteCharm(int genderRatio)
        {
            var timing = Timing.Lead.CuteCharm;
            var leadGender = lead.IsFemaleWithCuteCharm ? 1 : 0;
            clock.Pass(timing.Nature);
            while (true)
            {
                var pid = clock.Reads;
                clock.Divide(pid, 25, Timing.Division);
                var gender = (pid & 0xFF) < genderRatio ? 1 : 0;
                if (pid % 25 == nature && gender != leadGender)
                {
                    clock.Pass(timing.First[leadGender]);
                    return pid;
                }
                clock.Pass(pid % 25 == nature ? timing.RetryGender[leadGender] : timing.Retry);
            }
        }

        bool PassAbilityCheck(AbilityCheck check, Segment[]?[] lastSteps)
        {
            var isEffective = lead.EffectiveCheck == check;
            PassSteps(
                Timing.Lead.Steps[lead.AbilityNumber][(int)check],
                isEffective ? Timing.Lead.OwnLastSteps[(lead.Ability, lead.AbilityNumber)] : lastSteps);
            return isEffective;
        }

        void PassSteps(Segment[][]?[] steps, Segment[]?[] lastSteps)
        {
            var order = lead.Pid!.Value % 24;
            foreach (var step in steps[order]!) PassStep(step);
            PassStep(lastSteps[order]!);
        }

        void PassStep(Segment[] step)
        {
            clock.Divide(lead.Pid!.Value, 24, Timing.Division);
            foreach (var segment in step) clock.Pass(segment);
        }

        void PassAccepted(uint pid)
        {
            var accept = Timing.Accept;
            var order = pid % 24;
            var division = new List<Segment>(10);
            Division.Collect(pid, 24, Timing.Division, division);

            for (var i = 1; i <= 4 * accept.Bodies.Length; i++)
            {
                foreach (var segment in division) clock.Pass(segment);
                if (i % 4 != 0)
                {
                    clock.Pass(accept.Between[i % 4 - 1][order]);
                    continue;
                }
                clock.Pass(accept.Orders[order]);
                clock.Pass(i == 4 ? accept.Species[species.Cycles] : accept.Bodies[i / 4 - 1]!);
            }
        }
    }
}
