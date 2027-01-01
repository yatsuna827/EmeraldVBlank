namespace EmeraldVBlank;

public enum LeadAbility
{
    Other,
    Synchronize,
    MagnetPull,
    Static,
    Hustle,
    VitalSpirit,
    Pressure,
    CuteCharm,
}

enum AbilityCheck
{
    MagnetPull,
    Static,
    Level,
    CuteCharm,
    Synchronize,
}

public sealed record Lead
{
    private const int CuteCharmGenderRatio = 191;

    public static readonly Lead Egg = new();

    public uint? Pid { get; }
    public LeadAbility Ability { get; }
    public int AbilityNumber { get; }

    internal bool IsFemaleWithCuteCharm => (Pid & 0xFF) < CuteCharmGenderRatio;

    internal AbilityCheck? EffectiveCheck => Ability switch
    {
        LeadAbility.MagnetPull => AbilityCheck.MagnetPull,
        LeadAbility.Static => AbilityCheck.Static,
        LeadAbility.Hustle or LeadAbility.VitalSpirit or LeadAbility.Pressure => AbilityCheck.Level,
        LeadAbility.CuteCharm => AbilityCheck.CuteCharm,
        LeadAbility.Synchronize => AbilityCheck.Synchronize,
        _ => null,
    };

    private Lead() { }

    public Lead(uint pid, LeadAbility ability, int abilityNumber)
    {
        if (abilityNumber is not (0 or 1))
            throw new ArgumentOutOfRangeException(nameof(abilityNumber));
        if (abilityNumber == 1 && pid % 2 == 0)
            throw new ArgumentException("性格値が偶数のポケモンは2つ目の特性にならない", nameof(abilityNumber));
        if (abilityNumber == 1 && ability is (LeadAbility.Synchronize or LeadAbility.VitalSpirit or LeadAbility.CuteCharm))
            throw new ArgumentException($"2つ目の特性が {ability} のポケモンはいない", nameof(ability));
        if (abilityNumber == 0 && pid % 2 == 1 && ability == LeadAbility.MagnetPull)
            throw new ArgumentException("1つ目の特性がじりょくのポケモンは、性格値が奇数ならがんじょうになる", nameof(ability));

        (Pid, Ability, AbilityNumber) = (pid, ability, abilityNumber);
    }
}
