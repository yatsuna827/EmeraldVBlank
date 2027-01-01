namespace EmeraldVBlank;

public abstract record Encounter;

public sealed record RoamerEncounter : Encounter;

public sealed record WildEncounter(Slot Slot, int Level, Individual Individual, bool IsOutbreak) : Encounter;
