using EmeraldVBlank.Sound;

using PokemonPRNG.LCG32.StandardLCG;

namespace EmeraldVBlank;

readonly record struct GenerationResult(Slot Slot, int Level, Individual Individual, IReadOnlyList<int> VBlankTimes, int EndTime);

static class Generation
{
    private static readonly int[] _slotThresholds = [20, 40, 50, 60, 70, 80, 85, 90, 94, 98, 99, 100];
    private static readonly int[] _waterSlotThresholds = [60, 90, 95, 99, 100];

    public static GenerationResult Run(uint seed, Lead lead, Spot spot, SaveState save, SoundUpdates sound, int soundDmaStart, int phase, int shift)
    {
        var area = spot.Area;
        var dma = new DmaSchedule(soundDmaStart, area.IsDark);
        var time = Clock.PassFirstVBlank(spot, save, sound.Frames[0], Timing.VBlank.Phases[phase], ref dma);
        var vcountFrame = 0;
        var vblankTimes = new List<int>();
        var reads = 0u;
        var returnTime = 0;
        byte[]? delaysAfterReturn = [];
        var nextEvent = GetNextEvent();
        var division = new List<Segment>(10);

        PassSearch();
        if (lead.Pid is not null)
        {
            if (!area.IsWater) PassAbilityCheck(0, Timing.Lead.LastSteps[lead.AbilityNumber][0]);
            PassAbilityCheck(1, area.IsWater ? Timing.Lead.WaterLastSteps[lead.AbilityNumber] : Timing.Lead.LastSteps[lead.AbilityNumber][1]);
        }

        var slot = PassSlot();
        var species = area.SpeciesTimings[slot];
        var level = PassLevel();
        var nature = PassNature();

        Pass(Timing.Nature);
        while (true)
        {
            Divide(reads, 25, Timing.Division);
            if (reads % 25 == nature) break;
            Pass(Timing.Retry);
        }

        var pid = reads;
        Pass(Timing.Accept.First);
        PassAccepted(pid);

        return new(area.Slots[slot], level, Individual.Create(pid, reads & 0xFFFF, reads >> 16), vblankTimes, time);

        void PassSearch()
        {
            Pass(Timing.Search.Start);
            foreach (var (i, isSameGroup) in area.IsSameGroupHeaders.Index()) Pass(Timing.Search.Headers[i == 0 ? 0 : 1][isSameGroup ? 1 : 0]!);
            Pass(Timing.Search.Tiles[area.GetTileKey(spot.TileSet)]);
            var roamer = !save.HasRoamer ? 0 : area.IsInRoamerGroup ? 2 : 1;
            Pass(Timing.Search.Saves[$"{(lead.Pid is null ? "Egg" : "Lead")}/{(area.IsWater ? "Water" : "Land")}/{roamer}"]);
        }

        int PassSlot()
        {
            var value = reads >> 16;
            Divide(value, 100, Timing.Division);
            var slot = Array.FindIndex(area.IsWater ? _waterSlotThresholds : _slotThresholds, t => value % 100 < t);
            Pass((area.IsWater ? Timing.WaterSlots : Timing.Slots)[slot]);
            return slot;
        }

        int PassLevel()
        {
            var value = reads >> 16;
            var (_, min, max) = area.Slots[slot];
            var range = (uint)(max - min + 1);
            Divide(value, range, Timing.SignedDivision);

            if (lead.Pid is null)
            {
                Pass(Timing.Egg.Levels[(int)species.FixedGender]);
            }
            else
            {
                Pass(Timing.Lead.Level);
                PassAbilityCheck(2, species.FixedGender == FixedGender.None
                    ? Timing.Lead.LastSteps[lead.AbilityNumber][2]
                    : Timing.Lead.FixedGenderLastSteps[lead.AbilityNumber][(int)species.FixedGender - 1]);
                if (species.FixedGender == FixedGender.None) PassAbilityCheck(3, Timing.Lead.LastSteps[lead.AbilityNumber][3]);
            }
            return min + (int)(value % range);
        }

        uint PassNature()
        {
            if (lead.Pid is { } leadPid)
            {
                var isSynchronize = lead.Ability == LeadAbility.Synchronize;
                PassAbilityCheck(4, isSynchronize ? Timing.Lead.SynchronizeLastSteps : Timing.Lead.LastSteps[lead.AbilityNumber][4]);
                if (isSynchronize)
                {
                    var fails = (reads >> 16) % 2;
                    Pass(Timing.Lead.Synchronize[fails]);
                    if (fails == 0)
                    {
                        Divide(leadPid, 25, Timing.Division);
                        return leadPid % 25;
                    }
                }
            }

            var value = reads >> 16;
            Divide(value, 25, Timing.Division);
            return value % 25;
        }

        void PassAbilityCheck(int check, Segment[]?[] lastSteps)
        {
            var order = lead.Pid!.Value % 24;
            foreach (var step in Timing.Lead.Steps[lead.AbilityNumber][check][order]!) PassStep(step);
            PassStep(lastSteps[order]!);
        }

        void PassStep(Segment[] step)
        {
            Divide(lead.Pid!.Value, 24, Timing.Division);
            foreach (var segment in step) Pass(segment);
        }

        void PassAccepted(uint pid)
        {
            var accept = Timing.Accept;
            var order = pid % 24;
            division.Clear();
            Division.Collect(pid, 24, Timing.Division, division);

            for (var i = 1; i <= 4 * accept.Bodies.Length; i++)
            {
                foreach (var segment in division) Pass(segment);
                if (i % 4 != 0)
                {
                    Pass(accept.Between[i % 4 - 1][order]);
                    continue;
                }
                Pass(accept.Orders[order]);
                Pass(i == 4 ? accept.Species[species.Cycles] : accept.Bodies[i / 4 - 1]!);
            }
        }

        void Divide(uint value, uint divisor, DivisionTiming timing)
        {
            division.Clear();
            Division.Collect(value, divisor, timing, division);
            foreach (var segment in division) Pass(segment);
        }

        void Pass(Segment segment)
        {
            if (delaysAfterReturn is not null && nextEvent - time >= segment.Length)
            {
                foreach (var _ in segment.Reads) reads = seed.GetRand() << 16 | reads >> 16;
                time += segment.Length - segment.OverlapWithNext;
                return;
            }

            delaysAfterReturn ??= segment.DmaDelaysAfterInterrupt[0]!;
            foreach (var (load, store) in segment.Reads)
            {
                for (var n = Elapse(segment, load + 1); n > 0; n--) seed.Advance();
                reads = seed.GetRand() << 16 | reads >> 16;
                Elapse(segment, store + 1);
            }
            for (var n = Elapse(segment, segment.Length); n > 0; n--) seed.Advance();
            time += segment.Length - segment.OverlapWithNext;
            nextEvent = GetNextEvent();
        }

        int GetNextEvent()
            => Math.Min(dma.NextTime, Math.Min(Clock.GetVCountTime(vcountFrame, shift), Clock.GetVBlankTime(vblankTimes.Count, shift)));

        int Elapse(Segment segment, int end)
        {
            var vblanks = 0;
            while (delaysAfterReturn is not null)
            {
                var vcount = Clock.GetVCountTime(vcountFrame, shift);
                var vblank = Clock.GetVBlankTime(vblankTimes.Count, shift);
                var interrupt = Math.Min(vcount, vblank);
                if (interrupt - time >= segment.InterruptWaits.Length) interrupt = int.MaxValue;
                var next = Math.Min(dma.NextTime, interrupt);
                var offset = next - time;
                if (offset >= end) return vblanks;

                if (next == dma.NextTime)
                {
                    var elapsed = next - returnTime;
                    var isJustAfterReturn = elapsed < delaysAfterReturn.Length;
                    if (isJustAfterReturn && dma.NextKind != DmaKind.Sound)
                        throw new NotSupportedException("割り込みから戻った直後にHBlankのDMAが入る");

                    time += isJustAfterReturn ? delaysAfterReturn[elapsed] : segment.GetDmaDelay(dma.NextKind, offset);
                    dma.MoveNext();
                }
                else if (next == vcount)
                {
                    time += segment.InterruptDelays[offset] + Clock.GetVCountCycles(sound, vcountFrame);
                    vcountFrame++;
                }
                else
                {
                    if (vblankTimes.Count + 1 >= sound.Frames.Length)
                        throw new ArgumentException("サウンド処理の長さが、生成が終わるまでのフレーム数より少ない", nameof(sound));

                    var start = vblank + segment.InterruptWaits[offset];
                    vblankTimes.Add(start);
                    returnTime = Clock.PassLaterVBlank(start, area.IsDark, sound.Frames[vblankTimes.Count], ref dma);
                    delaysAfterReturn = segment.DmaDelaysAfterInterrupt[offset];
                    time += segment.InterruptDelays[offset] + returnTime - start;
                    vblanks++;
                }
            }
            return vblanks;
        }
    }
}
