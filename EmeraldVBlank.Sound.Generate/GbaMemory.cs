using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace EmeraldVBlank.Sound.Generate;

sealed class GbaMemory(byte[] rom)
{
    public const int EwramSize = 0x40000;
    public const int IwramSize = 0x8000;
    public const int IoSize = 0x400;
    public const int IwramIndex = EwramSize;
    public const int IoIndex = IwramIndex + IwramSize;
    public const int RamSize = IoIndex + IoSize;

    public byte[] Rom { get; } = rom;
    public byte[] Ram { get; } = new byte[RamSize];
    public WritableArea? WritableArea { get; set; }

    public Span<ulong> RamWords => MemoryMarshal.Cast<byte, ulong>(Ram.AsSpan());
    public Span<byte> Iwram => Ram.AsSpan(IwramIndex, IwramSize);
    public Span<byte> Io => Ram.AsSpan(IoIndex, IoSize);

    public static bool IsRom(uint address) => address >> 24 is 8 or 9;

    public static int GetRamIndex(uint address)
    {
        switch (address >> 24)
        {
            case 2: return (int)(address % EwramSize);
            case 3: return IwramIndex + (int)(address % IwramSize);
            case 4: return IoIndex + (int)(address % IoSize);
            default:
                ThrowInvalidAccess("対応していないアドレス", address);
                return 0;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public uint Read(uint address, int size)
    {
        ref var source = ref IsRom(address) ? ref Rom[address & 0x1FFFFFF] : ref Ram[GetRamIndex(address)];
        return size switch
        {
            1 => source,
            2 => Unsafe.ReadUnaligned<ushort>(ref source),
            _ => Unsafe.ReadUnaligned<uint>(ref source),
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Write(uint address, int size, uint value)
    {
        if (IsRom(address)) ThrowInvalidAccess("ROMへの書き込み", address);
        if (WritableArea?.Contains(address) == false) ThrowInvalidAccess("状態として比べていない場所への書き込み", address);

        ref var destination = ref Ram[GetRamIndex(address)];
        switch (size)
        {
            case 1: destination = (byte)value; break;
            case 2: Unsafe.WriteUnaligned(ref destination, (ushort)value); break;
            default: Unsafe.WriteUnaligned(ref destination, value); break;
        }
    }

    public void CopyFrom(GbaMemory other) => other.Ram.CopyTo(Ram, 0);

    [DoesNotReturn]
    private static void ThrowInvalidAccess(string reason, uint address) => throw new InvalidOperationException($"{reason} {address:X8}");
}
