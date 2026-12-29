using System.Runtime.CompilerServices;

namespace EmeraldVBlank.Sound.Generate;

[InlineArray(Count)]
struct RegisterValues
{
    public const int Count = 15;

    private uint _first;
}

readonly record struct CpuFlags(uint Negative, uint Zero, uint Carry, uint Overflow);

readonly record struct CpuState(uint Address, uint IsJumped, CpuFlags Flags, RegisterValues Registers)
{
    public const int Size = 4 * (2 + 4 + RegisterValues.Count);
}
