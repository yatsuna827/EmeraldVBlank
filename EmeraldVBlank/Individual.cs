namespace EmeraldVBlank;

public readonly record struct Individual(uint Pid, uint HP, uint Attack, uint Defense, uint SpAttack, uint SpDefense, uint Speed)
{
    public static Individual Create(uint pid, uint iv1, uint iv2)
        => new(pid, iv1 & 31, iv1 >> 5 & 31, iv1 >> 10 & 31, iv2 >> 5 & 31, iv2 >> 10 & 31, iv2 & 31);

    public override string ToString() => $"{Pid:X8} {HP}-{Attack}-{Defense}-{SpAttack}-{SpDefense}-{Speed}";
}
