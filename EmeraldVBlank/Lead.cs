namespace EmeraldVBlank;

public enum LeadAbility
{
    Other,
    Synchronize,
}

public sealed record Lead
{
    public static readonly Lead Egg = new();

    public uint? Pid { get; }
    public LeadAbility Ability { get; }
    public int AbilityNumber { get; }

    private Lead() { }

    public Lead(uint pid, LeadAbility ability, int abilityNumber)
    {
        if (abilityNumber is not (0 or 1))
            throw new ArgumentOutOfRangeException(nameof(abilityNumber));
        if (abilityNumber == 1 && pid % 2 == 0)
            throw new ArgumentException("性格値が偶数のポケモンは2つ目の特性にならない", nameof(abilityNumber));
        if (abilityNumber == 1 && ability == LeadAbility.Synchronize)
            throw new ArgumentException("2つ目の特性がシンクロのポケモンはいない", nameof(ability));

        (Pid, Ability, AbilityNumber) = (pid, ability, abilityNumber);
    }
}
