namespace EmeraldVBlank;

static class Division
{
    public static void Collect(uint value, uint divisor, DivisionTiming timing, List<Segment> segments)
    {
        if (value < divisor)
        {
            segments.Add(timing.Immediate);
            return;
        }

        var (by4, by1) = CountShifts(value, divisor);
        segments.Add(timing.Starts[(by4, by1)]);

        var rest = value;
        for (var shift = 4 * by4 + by1; ; shift -= 4)
        {
            var quotientBits = 0;
            for (var i = 0; i < 4; i++)
            {
                var subtrahend = shift >= i ? (ulong)divisor << (shift - i) : divisor >> (i - shift);
                if (rest < subtrahend) continue;
                rest -= (uint)subtrahend;
                quotientBits |= 8 >> i;
            }

            if (rest == 0 || shift < 4)
            {
                segments.Add(timing.Ends[new(shift < 4 ? shift : null, quotientBits, rest == 0)]);
                return;
            }
            segments.Add(timing.Groups[quotientBits]!);
        }
    }

    private static (int By4, int By1) CountShifts(uint value, uint divisor)
    {
        ulong shifted = divisor;
        var by4 = 0;
        while (shifted < 0x10000000 && shifted < value) { shifted <<= 4; by4++; }
        var by1 = 0;
        while (shifted < 0x80000000 && shifted < value) { shifted <<= 1; by1++; }
        return (by4, by1);
    }
}
