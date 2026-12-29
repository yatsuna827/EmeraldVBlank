using System.Numerics;

namespace EmeraldVBlank.Sound.Generate;

sealed class Cpu<TClock>(GbaMemory memory, TClock clock) where TClock : struct, ICpuClock
{
    private const int Sp = 13;
    private const int Lr = 14;
    private const int Pc = 15;

    private readonly record struct Shifted(uint Value, uint Carry);

    public TClock Clock = clock;
    public AccessLog? Log;

    private uint _negative;
    private uint _zero;
    private uint _carry;
    private uint _overflow;
    private bool _isThumb;
    private bool _isJumped;
    private uint _next;

    public uint[] Registers { get; } = new uint[16];
    public uint Address { get; private set; }

    private NotSupportedException CreateUnsupported(string kind, uint value) => new($"対応していない命令 {kind} {value:X} {Address:X8}");

    private int InstructionSize => _isThumb ? 2 : 4;

    public void StartThumb(uint address)
    {
        (_negative, _zero, _carry, _overflow) = (0, 0, 0, 0);
        _isThumb = true;
        _isJumped = true;
        Address = address;
    }

    public CpuState SaveThumb()
    {
        var registers = new RegisterValues();
        Registers.AsSpan(..RegisterValues.Count).CopyTo(registers);
        return new(Address, _isJumped ? 1u : 0, new(_negative, _zero, _carry, _overflow), registers);
    }

    public void LoadThumb(in CpuState state)
    {
        StartThumb(state.Address);
        _isJumped = state.IsJumped != 0;
        (_negative, _zero, _carry, _overflow) = state.Flags;
        var registers = state.Registers;
        ((ReadOnlySpan<uint>)registers).CopyTo(Registers);
    }

    public void PassRefill()
    {
        if (_isJumped) Clock.Refill(Address, InstructionSize);
        _isJumped = false;
    }

    public void Execute()
    {
        var size = InstructionSize;
        var instruction = memory.Read(Address, size);
        Registers[Pc] = Address + 2 * (uint)size;
        _next = Address + (uint)size;
        Clock.Fetch(Address, size);
        if (_isThumb) ExecuteThumb(instruction);
        else ExecuteArm(instruction);
        Address = _next;
    }

    private void Jump(uint address)
    {
        _next = address & (_isThumb ? ~1u : ~3u);
        _isJumped = true;
    }

    private void JumpAndExchange(uint address)
    {
        _isThumb = (address & 1) != 0;
        Jump(address);
    }

    private uint Load(uint address, int size, bool isSequential = false)
    {
        address &= ~(uint)(size - 1);
        Clock.Access(address, size, isSequential);
        Log?.AddRead(address, size);
        return memory.Read(address, size);
    }

    private void Store(uint address, int size, uint value, bool isSequential = false)
    {
        address &= ~(uint)(size - 1);
        Clock.Access(address, size, isSequential);
        Log?.AddWrite(address, size);
        memory.Write(address, size, value);
    }

    private void SetNegativeAndZero(uint value) => (_negative, _zero) = (value >> 31, value == 0 ? 1u : 0);

    private uint Add(uint left, uint right, uint carry = 0, bool setsFlags = true)
    {
        var sum = (ulong)left + right + carry;
        var result = (uint)sum;
        if (setsFlags)
        {
            _carry = (uint)(sum >> 32);
            _overflow = (~(left ^ right) & (left ^ result)) >> 31;
            SetNegativeAndZero(result);
        }
        return result;
    }

    private uint Subtract(uint left, uint right, uint carry = 1, bool setsFlags = true) => Add(left, ~right, carry, setsFlags);

    private bool IsSatisfied(uint condition) => condition switch
    {
        0 => _zero != 0,
        1 => _zero == 0,
        2 => _carry != 0,
        3 => _carry == 0,
        4 => _negative != 0,
        5 => _negative == 0,
        6 => _overflow != 0,
        7 => _overflow == 0,
        8 => _carry != 0 && _zero == 0,
        9 => _carry == 0 || _zero != 0,
        10 => _negative == _overflow,
        11 => _negative != _overflow,
        12 => _zero == 0 && _negative == _overflow,
        13 => _zero != 0 || _negative != _overflow,
        14 => true,
        _ => throw CreateUnsupported("条件", condition),
    };

    private Shifted ShiftByImmediate(uint type, uint value, int amount) => amount != 0 ? Shift(type, value, amount) : type switch
    {
        0 => new(value, _carry),
        3 => new(_carry << 31 | value >> 1, value & 1),
        _ => Shift(type, value, 32),
    };

    private Shifted ShiftByRegister(uint type, uint value, byte amount) => amount == 0 ? new(value, _carry) : Shift(type, value, amount);

    private static Shifted Shift(uint type, uint value, int amount) => type switch
    {
        0 => amount < 32 ? new(value << amount, value >> (32 - amount) & 1) : new(0, amount == 32 ? value & 1 : 0),
        1 => amount < 32 ? new(value >> amount, value >> (amount - 1) & 1) : new(0, amount == 32 ? value >> 31 : 0),
        2 => amount < 32 ? new((uint)((int)value >> amount), value >> (amount - 1) & 1) : new((uint)((int)value >> 31), value >> 31),
        _ => RotateRight(value, amount),
    };

    private static Shifted RotateRight(uint value, int amount)
    {
        var rotated = BitOperations.RotateRight(value, amount);
        return new(rotated, rotated >> 31);
    }

    private static int GetSignedMultiplyCycles(uint multiplier)
    {
        var value = (int)multiplier;
        return GetUnsignedMultiplyCycles((uint)(value ^ (value >> 31)));
    }

    private static int GetUnsignedMultiplyCycles(uint multiplier) => multiplier switch
    {
        < 1 << 8 => 1,
        < 1 << 16 => 2,
        < 1 << 24 => 3,
        _ => 4,
    };

    private static uint SignExtend(uint value, int bits) => (uint)((int)(value << (32 - bits)) >> (32 - bits));

    private void ExecuteThumb(uint instruction)
    {
        switch (instruction >> 11)
        {
            case 0 or 1 or 2: ExecuteThumbShift(instruction); break;
            case 3: ExecuteThumbAddition(instruction); break;
            case 4 or 5 or 6 or 7: ExecuteThumbImmediate(instruction >> 11 & 3, GetHighField(instruction), instruction & 0xFF); break;
            case 8 when (instruction >> 10 & 1) == 0:
                ExecuteThumbArithmetic(instruction >> 6 & 15, GetField(instruction, 0), Registers[GetField(instruction, 3)]);
                break;
            case 8:
                ExecuteThumbHighRegister(instruction >> 8 & 3, GetField(instruction, 0) | (int)(instruction >> 4 & 8), Registers[instruction >> 3 & 15]);
                break;
            case 9: LoadThumb(GetHighField(instruction), (Registers[Pc] & ~3u) + (instruction & 0xFF) * 4, 4); break;
            case 10 or 11:
                ExecuteThumbRegisterOffset(instruction >> 9 & 7, GetField(instruction, 0), Registers[GetField(instruction, 3)] + Registers[GetField(instruction, 6)]);
                break;
            case 12: Store(GetThumbAddress(instruction, 4), 4, Registers[GetField(instruction, 0)]); break;
            case 13: LoadThumb(GetField(instruction, 0), GetThumbAddress(instruction, 4), 4); break;
            case 14: Store(GetThumbAddress(instruction, 1), 1, Registers[GetField(instruction, 0)]); break;
            case 15: LoadThumb(GetField(instruction, 0), GetThumbAddress(instruction, 1), 1); break;
            case 16: Store(GetThumbAddress(instruction, 2), 2, Registers[GetField(instruction, 0)]); break;
            case 17: LoadThumb(GetField(instruction, 0), GetThumbAddress(instruction, 2), 2); break;
            case 18: Store(Registers[Sp] + (instruction & 0xFF) * 4, 4, Registers[GetHighField(instruction)]); break;
            case 19: LoadThumb(GetHighField(instruction), Registers[Sp] + (instruction & 0xFF) * 4, 4); break;
            case 20: Registers[GetHighField(instruction)] = (Registers[Pc] & ~3u) + (instruction & 0xFF) * 4; break;
            case 21: Registers[GetHighField(instruction)] = Registers[Sp] + (instruction & 0xFF) * 4; break;
            case 22 when instruction >> 8 == 0xB0:
                var size = (instruction & 0x7F) * 4;
                Registers[Sp] += (instruction & 0x80) != 0 ? 0 - size : size;
                break;
            case 22 when (instruction >> 9 & 3) == 2: Push(instruction & 0xFF | (instruction >> 8 & 1) << Lr); break;
            case 23 when (instruction >> 9 & 3) == 2: Pop(instruction & 0xFF | (instruction >> 8 & 1) << Pc); break;
            case 24 or 25: TransferMultipleThumb((instruction >> 11 & 1) != 0, GetHighField(instruction), instruction & 0xFF); break;
            case 27 when (instruction >> 8 & 15) == 15: CallBios(instruction & 0xFF); break;
            case 26 or 27:
                if (IsSatisfied(instruction >> 8 & 15)) Jump(Registers[Pc] + SignExtend(instruction & 0xFF, 8) * 2);
                break;
            case 28: Jump(Registers[Pc] + SignExtend(instruction, 11) * 2); break;
            case 30: Registers[Lr] = Registers[Pc] + (SignExtend(instruction, 11) << 12); break;
            case 31:
                var destination = Registers[Lr] + (instruction & 0x7FF) * 2;
                Registers[Lr] = Address + 2 | 1;
                Jump(destination);
                break;
            default:
                throw CreateUnsupported("Thumb", instruction);
        }
    }

    private static int GetField(uint instruction, int shift) => (int)(instruction >> shift & 7);

    private static int GetHighField(uint instruction) => GetField(instruction, 8);

    private uint GetThumbAddress(uint instruction, uint size) => Registers[GetField(instruction, 3)] + (instruction >> 6 & 31) * size;

    private void ExecuteThumbShift(uint instruction)
    {
        (var result, _carry) = ShiftByImmediate(instruction >> 11 & 3, Registers[GetField(instruction, 3)], (int)(instruction >> 6 & 31));
        Registers[GetField(instruction, 0)] = result;
        SetNegativeAndZero(result);
    }

    private void ExecuteThumbAddition(uint instruction)
    {
        var left = Registers[GetField(instruction, 3)];
        var right = (instruction >> 10 & 1) != 0 ? instruction >> 6 & 7 : Registers[GetField(instruction, 6)];
        Registers[GetField(instruction, 0)] = (instruction >> 9 & 1) != 0 ? Subtract(left, right) : Add(left, right);
    }

    private void ExecuteThumbImmediate(uint operation, int target, uint immediate)
    {
        switch (operation)
        {
            case 0:
                Registers[target] = immediate;
                SetNegativeAndZero(immediate);
                break;
            case 1: Subtract(Registers[target], immediate); break;
            case 2: Registers[target] = Add(Registers[target], immediate); break;
            default: Registers[target] = Subtract(Registers[target], immediate); break;
        }
    }

    private void ExecuteThumbArithmetic(uint operation, int target, uint right)
    {
        var left = Registers[target];
        switch (operation)
        {
            case 0: SetLogical(left & right); break;
            case 1: SetLogical(left ^ right); break;
            case 2 or 3 or 4 or 7:
                (var shifted, _carry) = ShiftByRegister(operation == 7 ? 3 : operation - 2, left, (byte)right);
                SetLogical(shifted);
                Clock.Idle(1);
                break;
            case 5: Registers[target] = Add(left, right, _carry); break;
            case 6: Registers[target] = Subtract(left, right, _carry); break;
            case 8: SetNegativeAndZero(left & right); break;
            case 9: Registers[target] = Subtract(0, right); break;
            case 10: Subtract(left, right); break;
            case 11: Add(left, right); break;
            case 12: SetLogical(left | right); break;
            case 13:
                SetLogical(left * right);
                Clock.Idle(GetSignedMultiplyCycles(left));
                break;
            case 14: SetLogical(left & ~right); break;
            default: SetLogical(~right); break;
        }

        void SetLogical(uint value)
        {
            Registers[target] = value;
            SetNegativeAndZero(value);
        }
    }

    private void ExecuteThumbHighRegister(uint operation, int target, uint value)
    {
        switch (operation)
        {
            case 0: SetRegister(target, Registers[target] + value); break;
            case 1: Subtract(Registers[target], value); break;
            case 2: SetRegister(target, value); break;
            default: JumpAndExchange(value); break;
        }
    }

    private void ExecuteThumbRegisterOffset(uint operation, int target, uint address)
    {
        switch (operation)
        {
            case 0: Store(address, 4, Registers[target]); break;
            case 1: Store(address, 2, Registers[target]); break;
            case 2: Store(address, 1, Registers[target]); break;
            case 3: LoadThumb(target, address, 1, isSigned: true); break;
            case 4: LoadThumb(target, address, 4); break;
            case 5: LoadThumb(target, address, 2); break;
            case 6: LoadThumb(target, address, 1); break;
            default: LoadThumb(target, address, 2, isSigned: true); break;
        }
    }

    private void SetRegister(int target, uint value)
    {
        if (target == Pc) Jump(value);
        else Registers[target] = value;
    }

    private void LoadThumb(int target, uint address, int size, bool isSigned = false)
    {
        var value = Load(address, size);
        Registers[target] = isSigned ? SignExtend(value, size * 8) : value;
        Clock.Idle(1);
    }

    private void Push(uint registers)
    {
        Registers[Sp] -= 4 * (uint)BitOperations.PopCount(registers);
        StoreMultiple(registers, Registers[Sp]);
    }

    private void Pop(uint registers)
    {
        var address = Registers[Sp];
        Registers[Sp] += 4 * (uint)BitOperations.PopCount(registers);
        LoadMultiple(registers, address);
    }

    private void TransferMultipleThumb(bool isLoad, int baseRegister, uint registers)
    {
        var address = Registers[baseRegister];
        var end = address + 4 * (uint)BitOperations.PopCount(registers);
        if (isLoad)
        {
            Registers[baseRegister] = end;
            LoadMultiple(registers, address);
        }
        else
        {
            StoreMultiple(registers, address);
            Registers[baseRegister] = end;
        }
    }

    private void LoadMultiple(uint registers, uint address)
    {
        for (var (rest, isSequential) = (registers, false); rest != 0; rest &= rest - 1, isSequential = true)
        {
            SetRegister(BitOperations.TrailingZeroCount(rest), Load(address, 4, isSequential));
            address += 4;
        }
        Clock.Idle(1);
    }

    private void StoreMultiple(uint registers, uint address)
    {
        for (var (rest, isSequential) = (registers, false); rest != 0; rest &= rest - 1, isSequential = true)
        {
            Store(address, 4, GetStoredValue(BitOperations.TrailingZeroCount(rest)), isSequential);
            address += 4;
        }
    }

    private uint GetStoredValue(int register) => register == Pc ? Address + 12 : Registers[register];

    private void CallBios(uint number)
    {
        switch (number)
        {
            case 6:
                var (dividend, divisor) = ((int)Registers[0], (int)Registers[1]);
                var quotient = dividend / divisor;
                (Registers[0], Registers[1], Registers[3]) = ((uint)quotient, (uint)(dividend % divisor), (uint)Math.Abs(quotient));
                Clock.PassDivision();
                break;
            case 11 or 12:
                CopyMemory(isFast: number == 12);
                Clock.PassMemoryCopy();
                break;
            default:
                throw CreateUnsupported("BIOS", number);
        }
    }

    private void CopyMemory(bool isFast)
    {
        var (source, destination, control) = (Registers[0], Registers[1], Registers[2]);
        var size = isFast || (control >> 26 & 1) != 0 ? 4 : 2;
        var isFill = (control >> 24 & 1) != 0;
        for (var rest = control & 0x1FFFFF; rest > 0; rest--)
        {
            Store(destination, size, Load(source, size));
            destination += (uint)size;
            if (!isFill) source += (uint)size;
        }
    }

    private void ExecuteArm(uint instruction)
    {
        var condition = instruction >> 28;
        if (condition != 14 && !IsSatisfied(condition)) return;

        switch (instruction >> 25 & 7)
        {
            case 0 when (instruction & 0x90) == 0x90: ExecuteArmMultiplyOrHalfTransfer(instruction); break;
            case 0 when (instruction & 0x0FFFFFF0) == 0x012FFF10: JumpAndExchange(Registers[instruction & 15]); break;
            case 0 or 1: ExecuteArmArithmetic(instruction); break;
            case 2 or 3: ExecuteArmTransfer(instruction); break;
            case 4: ExecuteArmMultipleTransfer(instruction); break;
            case 5:
                if ((instruction >> 24 & 1) != 0) Registers[Lr] = Address + 4;
                Jump(Registers[Pc] + SignExtend(instruction, 24) * 4);
                break;
            default: throw CreateUnsupported("ARM", instruction);
        }
    }

    private void ExecuteArmMultiplyOrHalfTransfer(uint instruction)
    {
        if ((instruction & 0x60) != 0) ExecuteArmHalfTransfer(instruction);
        else if ((instruction & 0x0FC00000) == 0) ExecuteArmMultiply(instruction);
        else if ((instruction & 0x0F800000) == 0x00800000) ExecuteArmLongMultiply(instruction);
        else throw CreateUnsupported("ARM", instruction);
    }

    private void ExecuteArmMultiply(uint instruction)
    {
        var multiplier = Registers[instruction >> 8 & 15];
        var addsRegister = (instruction >> 21 & 1) != 0;
        var result = Registers[instruction & 15] * multiplier + (addsRegister ? Registers[instruction >> 12 & 15] : 0);
        Registers[instruction >> 16 & 15] = result;
        if ((instruction >> 20 & 1) != 0) SetNegativeAndZero(result);
        Clock.Idle(GetSignedMultiplyCycles(multiplier) + (addsRegister ? 1 : 0));
    }

    private void ExecuteArmLongMultiply(uint instruction)
    {
        var (multiplicand, multiplier) = (Registers[instruction & 15], Registers[instruction >> 8 & 15]);
        var (low, high) = (instruction >> 12 & 15, instruction >> 16 & 15);
        var isSigned = (instruction >> 22 & 1) != 0;
        var addsRegister = (instruction >> 21 & 1) != 0;
        var result = isSigned ? (ulong)((long)(int)multiplicand * (int)multiplier) : (ulong)multiplicand * multiplier;
        if (addsRegister) result += (ulong)Registers[high] << 32 | Registers[low];
        (Registers[low], Registers[high]) = ((uint)result, (uint)(result >> 32));
        if ((instruction >> 20 & 1) != 0) (_negative, _zero) = ((uint)(result >> 63), result == 0 ? 1u : 0);
        Clock.Idle(1 + (isSigned ? GetSignedMultiplyCycles(multiplier) : GetUnsignedMultiplyCycles(multiplier)) + (addsRegister ? 1 : 0));
    }

    private void ExecuteArmHalfTransfer(uint instruction)
    {
        var offset = (instruction >> 22 & 1) != 0 ? instruction >> 4 & 0xF0 | instruction & 15 : Registers[instruction & 15];
        var (size, isSigned) = (instruction >> 5 & 3) switch
        {
            1 => (2, false),
            2 => (1, true),
            _ => (2, true),
        };
        TransferArm(instruction, offset, size, isSigned, storeSize: 2);
    }

    private void ExecuteArmTransfer(uint instruction)
    {
        var offset = (instruction >> 25 & 1) != 0
            ? ShiftByImmediate(instruction >> 5 & 3, Registers[instruction & 15], (int)(instruction >> 7 & 31)).Value
            : instruction & 0xFFF;
        var size = (instruction >> 22 & 1) != 0 ? 1 : 4;
        TransferArm(instruction, offset, size, isSigned: false, size);
    }

    private void TransferArm(uint instruction, uint offset, int loadSize, bool isSigned, int storeSize)
    {
        var (target, baseRegister) = ((int)(instruction >> 12 & 15), instruction >> 16 & 15);
        var isPreIndexed = (instruction >> 24 & 1) != 0;
        var before = Registers[baseRegister];
        var after = (instruction >> 23 & 1) != 0 ? before + offset : before - offset;
        var address = isPreIndexed ? after : before;
        var writesBack = !isPreIndexed || (instruction >> 21 & 1) != 0;

        if ((instruction >> 20 & 1) != 0)
        {
            var value = Load(address, loadSize);
            if (isSigned) value = SignExtend(value, loadSize * 8);
            if (loadSize == 4) value = BitOperations.RotateRight(value, (int)(address & 3) * 8);
            Clock.Idle(1);
            if (writesBack) Registers[baseRegister] = after;
            SetRegister(target, value);
        }
        else
        {
            Store(address, storeSize, GetStoredValue(target));
            if (writesBack) Registers[baseRegister] = after;
        }
    }

    private void ExecuteArmMultipleTransfer(uint instruction)
    {
        var registers = instruction & 0xFFFF;
        var baseRegister = instruction >> 16 & 15;
        var isUp = (instruction >> 23 & 1) != 0;
        var isPreIndexed = (instruction >> 24 & 1) != 0;
        var writesBack = (instruction >> 21 & 1) != 0;
        var size = 4 * (uint)BitOperations.PopCount(registers);
        var before = Registers[baseRegister];
        var after = isUp ? before + size : before - size;
        var address = (isUp ? before : after) + (isUp == isPreIndexed ? 4u : 0);

        if ((instruction >> 20 & 1) != 0)
        {
            if (writesBack) Registers[baseRegister] = after;
            LoadMultiple(registers, address);
        }
        else
        {
            StoreMultiple(registers, address);
            if (writesBack) Registers[baseRegister] = after;
        }
    }

    private void ExecuteArmArithmetic(uint instruction)
    {
        var operation = instruction >> 21 & 15;
        var setsFlags = (instruction >> 20 & 1) != 0;
        var isCompare = operation is >= 8 and <= 11;
        if (isCompare && !setsFlags) throw CreateUnsupported("ARM", instruction);

        var target = (int)(instruction >> 12 & 15);
        if (target == Pc && setsFlags && !isCompare) throw CreateUnsupported("ARM", instruction);

        var (right, carry) = GetArmOperand(instruction);
        var left = Registers[instruction >> 16 & 15];
        var result = operation switch
        {
            0 or 8 => left & right,
            1 or 9 => left ^ right,
            2 or 10 => Subtract(left, right, 1, setsFlags),
            3 => Subtract(right, left, 1, setsFlags),
            4 or 11 => Add(left, right, 0, setsFlags),
            5 => Add(left, right, _carry, setsFlags),
            6 => Subtract(left, right, _carry, setsFlags),
            7 => Subtract(right, left, _carry, setsFlags),
            12 => left | right,
            13 => right,
            14 => left & ~right,
            _ => ~right,
        };

        var isLogical = operation is 0 or 1 or 8 or 9 or >= 12;
        if (isLogical && setsFlags)
        {
            SetNegativeAndZero(result);
            _carry = carry;
        }
        if (!isCompare) SetRegister(target, result);
    }

    private Shifted GetArmOperand(uint instruction)
    {
        if ((instruction >> 25 & 1) != 0)
        {
            var rotation = (int)(instruction >> 8 & 15) * 2;
            return rotation == 0 ? new(instruction & 0xFF, _carry) : Shift(3, instruction & 0xFF, rotation);
        }

        var type = instruction >> 5 & 3;
        if ((instruction >> 4 & 1) == 0) return ShiftByImmediate(type, Registers[instruction & 15], (int)(instruction >> 7 & 31));

        Registers[Pc] = Address + 12;
        Clock.Idle(1);
        return ShiftByRegister(type, Registers[instruction & 15], (byte)Registers[instruction >> 8 & 15]);
    }
}
