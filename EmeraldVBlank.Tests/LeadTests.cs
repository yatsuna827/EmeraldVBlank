namespace EmeraldVBlank.Tests;

public class LeadTests
{
    [Theory]
    [InlineData(0x00000002u, LeadAbility.Other, 1)]
    [InlineData(0x00000003u, LeadAbility.Synchronize, 1)]
    [InlineData(0x00000003u, LeadAbility.VitalSpirit, 1)]
    [InlineData(0x00000003u, LeadAbility.CuteCharm, 1)]
    [InlineData(0x00000003u, LeadAbility.MagnetPull, 0)]
    public void 存在しない特性の組み合わせは例外になる(uint pid, LeadAbility ability, int abilityNumber)
        => Assert.Throws<ArgumentException>(() => new Lead(pid, ability, abilityNumber));
}
