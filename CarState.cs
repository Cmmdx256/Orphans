using System;
using System.Numerics;

namespace Orphans;

internal enum CarRun : byte { None, Reverse, Forward, Escape }
internal enum CarWish : byte { Leave, Board, Change, Start, Reverse, Forward }

// The shared car: who sits where, whether the engine runs and what the car is doing. Only the
// host changes it. Every computer, the host's too, plays what it says.
// Seats: 0 the wheel, 1 beside it, 2 behind the driver, 3 behind the passenger.
internal readonly record struct CarState
{
    public const int Places = 4;
    const int EngineBit = 1, BackBit = 2, ReversedBit = 4, FrontedBit = 8, HitUnit = 16, RunUnit = 64, GoneBit = 256;

    // Four bits for each seat: zero is empty, otherwise the player's slot plus one.
    public ushort Seats { get; private init; }
    public ushort Bits { get; private init; }
    public byte Turn { get; private init; } // Counts the runs, so that no computer plays one twice or misses one.

    public bool Engine => (Bits & EngineBit) != 0;
    public bool Back => (Bits & BackBit) != 0; // Stands at the rear wall, the next run goes forward.
    public bool Reversed => (Bits & ReversedBit) != 0; // Has lost the boot lid.
    public bool Fronted => (Bits & FrontedBit) != 0; // Has lost the bonnet.
    public bool Gone => (Bits & GoneBit) != 0;
    public int Hits => Bits / HitUnit & 3;
    public CarRun Run => (CarRun)(Bits / RunUnit & 3);
    public bool Moving => Run != CarRun.None;

    CarState With(int bit, bool on) => this with { Bits = (ushort)(on ? Bits | bit : Bits & ~bit) };
    CarState With(CarRun run) => this with { Bits = (ushort)(Bits & ~(3 * RunUnit) | (int)run * RunUnit) };
    CarState Put(int seat, int slot) => this with { Seats = (ushort)(Seats & ~(15 << 4 * seat) | (slot + 1) << 4 * seat) };

    public int At(int seat) => (Seats >> 4 * seat & 15) - 1;
    public int SeatOf(int slot)
    {
        for (int i = 0; i < Places; i++) if (slot >= 0 && At(i) == slot) return i;
        return -1;
    }
    public byte Driver => At(0) is >= 0 and var slot ? (byte)slot : byte.MaxValue;
    public ushort Riders
    {
        get
        {
            int mask = 0;
            for (int i = 0; i < Places; i++) if (At(i) is >= 0 and var slot) mask |= 1 << slot;
            return (ushort)mask;
        }
    }
    public int Free => Places - BitOperations.PopCount((uint)Riders);

    public CarState Board(int slot, int wish)
    {
        if ((uint)slot >= Frame.MaxPlayers || (uint)wish >= Places || Moving || Gone || Free == 0 || SeatOf(slot) >= 0) return this;
        if (At(0) < 0) return Put(0, slot);
        // Their own door, the other one on that side, then across.
        foreach (int seat in stackalloc[] { wish, wish ^ 2, wish ^ 1, wish ^ 3 })
            if (At(seat) < 0) return Put(seat, slot);
        return this;
    }

    public CarState Leave(int slot) => Moving ? this : Remove(slot);
    CarState Remove(int slot) => SeatOf(slot) is >= 0 and var seat ? Rest(Put(seat, -1)) : this;
    static CarState Rest(CarState car) => car.Moving || car.At(0) >= 0 ? car : car.With(EngineBit, false);

    // To the next free seat. A wheel nobody holds comes first.
    public CarState Change(int slot)
    {
        int seat = SeatOf(slot);
        if (seat < 0 || Moving) return this;
        if (seat > 0 && At(0) < 0) return Put(seat, -1).Put(0, slot);
        for (int i = 1; i < Places; i++)
            if (At((seat + i) % Places) < 0) return Rest(Put(seat, -1).Put((seat + i) % Places, slot));
        return this;
    }

    // Caught, escaped another way or disconnected: out at once, even while the car moves.
    public CarState Keep(int mask)
    {
        var car = this;
        for (int i = 0; i < Places; i++) if (At(i) is >= 0 and var slot && (mask & 1 << slot) == 0) car = car.Remove(slot);
        return car;
    }

    public CarState Start(int slot, bool ready) => ready && !Moving && !Gone && !Engine && SeatOf(slot) == 0 ? With(EngineBit, true) : this;

    public CarState Drive(int slot, bool forward, bool open)
    {
        if (!Engine || Moving || SeatOf(slot) != 0 || forward != Back) return this;
        return With(!forward ? CarRun.Reverse : open && Hits == 2 ? CarRun.Escape : CarRun.Forward) with { Turn = (byte)(Turn + 1) };
    }

    // The end of a run. Only an open garage door lets the car reach the wall behind it.
    public CarState Finish(bool open)
    {
        var car = With(CarRun.None);
        switch (Run)
        {
            case CarRun.Reverse: car = car.With(BackBit | ReversedBit, true); break;
            case CarRun.Forward:
                car = car.With(BackBit, false).With(FrontedBit, true);
                if (open && Hits < 2) car = car with { Bits = (ushort)(car.Bits + HitUnit) };
                break;
            case CarRun.Escape:
                if (!open) goto case CarRun.Forward;
                return car.With(BackBit | EngineBit, false).With(GoneBit | FrontedBit, true) with { Seats = 0 };
        }
        return Rest(car);
    }

    public static bool TryRead(ushort seats, ushort bits, byte turn, out CarState car)
    {
        car = new CarState { Seats = seats, Bits = bits, Turn = turn };
        if (bits >= GoneBit * 2 || car.Hits > 2) return false;
        int seen = 0;
        for (int i = 0; i < Places; i++)
        {
            int slot = car.At(i);
            if (slot < 0) continue;
            if (slot >= Frame.MaxPlayers || (seen & 1 << slot) != 0) return false;
            seen |= 1 << slot;
        }
        return true;
    }

    // The seat behind the door somebody stands at, measured from the middle of the car.
    // Forward is +x, the driver's side +z.
    public static int Door(float x, float z)
    {
        float side = Math.Abs(z);
        if (!(x is > -3 and < 2.6f) || !(side is > 1.3f and < 3.9f)) return -1;
        return (x > -.9f ? 0 : 2) + (z > 0 ? 0 : 1);
    }
}
