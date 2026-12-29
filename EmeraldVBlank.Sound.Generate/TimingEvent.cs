namespace EmeraldVBlank.Sound.Generate;

enum TimingEvent : byte
{
    Fetch,
    Jump,
    JumpToNextFetch,
    Idle1,
    Idle2,
    Idle3,
    Idle4,
    AccessIwram,
    AccessEwram16,
    AccessEwram32,
    AccessRom16,
    AccessRom32,
    Division,
    MemoryCopy,
    MultiplyHigh,
}
