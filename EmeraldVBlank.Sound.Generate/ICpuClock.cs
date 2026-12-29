namespace EmeraldVBlank.Sound.Generate;

interface ICpuClock
{
    void Refill(uint address, int size);
    void Fetch(uint address, int size);
    void Access(uint address, int size, bool isSequential);
    void Idle(int cycles);
    void PassDivision();
    void PassMemoryCopy();
}
