using System;
using System.Numerics;
using Orphans;

internal static class CarTests
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }

    public static void Run()
    {
        var empty = default(CarState);
        Check(empty.Riders == 0 && empty.Driver == 255 && empty.Free == 4 && empty.SeatOf(0) == -1, "A new car is not empty");

        // The first one in drives, whatever door they came through. The others sit where they got in.
        var car = empty.Board(7, 3);
        Check(car.SeatOf(7) == 0 && car.Driver == 7, "Nobody drives");
        car = car.Board(2, 3);
        Check(car.SeatOf(2) == 3 && car.Driver == 7, "The seat at the door was not given");
        car = car.Board(11, 0);
        Check(car.SeatOf(11) == 2, "The other seat on the same side was free");
        car = car.Board(0, 2);
        Check(car.SeatOf(0) == 1 && car.Free == 0 && car.Riders == ((1 << 7) | (1 << 2) | (1 << 11) | 1), "The last seat");
        Check(car.Board(5, 1) == car && car.Board(7, 1) == car, "A fifth rider or somebody twice");
        Console.WriteLine("PASS four players get four different seats and the first one drives");

        // Nobody is moved when somebody else leaves.
        var left = car.Leave(2);
        Check(left.SeatOf(7) == 0 && left.SeatOf(11) == 2 && left.SeatOf(0) == 1 && left.SeatOf(2) == -1 && left.Free == 1, "Seats moved");
        var wheel = car.Leave(7);
        Check(wheel.Driver == 255 && wheel.SeatOf(0) == 1, "The wheel was handed to a passenger who did not ask");
        Check(wheel.Change(0).Driver == 0 && wheel.Change(0).SeatOf(0) == 0, "A passenger cannot take the free wheel");
        Check(car.Change(0) == car && empty.Change(0) == empty && empty.Leave(3) == empty, "Changed to a taken seat");
        Check(wheel.Board(9, 3).Driver == 9, "The free wheel goes to the next one in");
        var alone = empty.Board(4, 0).Change(4);
        Check(alone.SeatOf(4) == 1 && alone.Change(4).SeatOf(4) == 0, "The free wheel comes first");
        // With somebody at the wheel a passenger goes round through the free seats.
        var two = empty.Board(4, 0).Board(6, 1);
        foreach (int seat in new[] { 2, 3, 1 }) { two = two.Change(6); Check(two.SeatOf(6) == seat && two.Driver == 4, "Seat order"); }
        Console.WriteLine("PASS a rider keeps the seat, and a free wheel can be taken over");

        // The engine belongs to the wheel.
        Check(!car.Start(2, true).Engine && !car.Start(7, false).Engine && !empty.Start(7, true).Engine, "Started without a driver or parts");
        var on = car.Start(7, true);
        Check(on.Engine && on.Start(7, true) == on, "The engine");
        Check(on.Leave(2).Engine && !on.Leave(7).Engine && !on.Leave(2).Change(7).Engine, "The engine runs without a driver");
        Check(on.Drive(2, false, true) == on && on.Drive(7, true, true) == on && car.Drive(7, false, true) == car, "Who may drive, and which way first");

        // S, W, S, W, S, W: two hits crack the wall, the third goes through.
        var run = on.Drive(7, false, true);
        Check(run.Run == CarRun.Reverse && run.Turn == on.Turn + 1 && run.Moving && !run.Reversed, "The first reverse");
        Check(run.Board(5, 1) == run && run.Change(7) == run && run.Leave(2) == run && run.Drive(7, true, true) == run, "The doors of a moving car");
        run = run.Finish(true);
        Check(run.Run == CarRun.None && run.Back && run.Reversed && run.Hits == 0 && run.Engine, "Behind");
        for (int hit = 1; hit <= 2; hit++)
        {
            run = run.Drive(7, true, true);
            Check(run.Run == CarRun.Forward, "Forward " + hit);
            run = run.Finish(true);
            Check(run.Hits == hit && !run.Back && run.Fronted, "Hit " + hit);
            run = run.Drive(7, false, true).Finish(true);
            Check(run.Back && run.Hits == hit, "Back again " + hit);
        }
        var blocked = run.Drive(7, true, false);
        Check(blocked.Run == CarRun.Forward, "A closed door after two hits");
        blocked = blocked.Finish(false);
        Check(!blocked.Gone && blocked.Hits == 2 && blocked.Seats == run.Seats && !blocked.Back, "Stopped at the door");
        run = blocked.Drive(7, false, false).Finish(false).Drive(7, true, true);
        var shut = run.Finish(false);
        Check(!shut.Gone && shut.Hits == 2 && shut.Seats == run.Seats && !shut.Back, "The door shut before impact");
        Check(run.Run == CarRun.Escape, "The way out");
        var gone = run.Finish(true);
        Check(gone.Gone && gone.Riders == 0 && !gone.Engine && gone.Board(3, 0) == gone, "A car that is gone");
        // Against the closed garage door nothing breaks.
        var closed = on.Drive(7, false, false).Finish(false).Drive(7, true, false).Finish(false);
        Check(closed.Hits == 0 && !closed.Back && closed.Fronted, "The closed garage");
        Console.WriteLine("PASS the car needs three runs at the open garage to get out");

        // Whoever is caught or loses the connection is out at once, the run still ends.
        var lost = on.Drive(7, false, true).Keep(1 << 2 | 1);
        Check(lost.SeatOf(7) == -1 && lost.SeatOf(11) == -1 && lost.SeatOf(2) == 3 && lost.Run == CarRun.Reverse && lost.Engine, "A run without its driver");
        lost = lost.Finish(true);
        Check(lost.Back && !lost.Engine && lost.Driver == 255, "The engine after losing the driver");
        Check(!on.Keep(1 << 2).Engine && on.Keep(ushort.MaxValue) == on, "Keep");
        Console.WriteLine("PASS a caught or disconnected driver leaves a car the others can use");

        // On the wire: everything survives, nonsense does not get in.
        foreach (var s in new[] { empty, car, on, run, gone, lost, wheel.Change(0).Start(0, true), closed })
            Check(CarState.TryRead(s.Seats, s.Bits, s.Turn, out var same) && same == s, "The wire " + s);
        Check(!CarState.TryRead(0x000D, 0, 0, out _) && !CarState.TryRead(0x0011, 0, 0, out _) && !CarState.TryRead(0x3103, 0, 0, out _), "Bad or double seats");
        Check(!CarState.TryRead(0, 3 << 4, 0, out _) && !CarState.TryRead(0, 1 << 15, 0, out _), "Bad bits");
        for (int n = 0; n < 4096; n++)
        {
            var any = CarState.TryRead((ushort)Random.Shared.Next(65536), (ushort)Random.Shared.Next(65536), (byte)n, out var s);
            if (any) Check(BitOperations.PopCount((uint)s.Riders) == 4 - s.Free && (s.Driver == 255 || s.SeatOf(s.Driver) == 0), "Seats and riders disagree");
        }
        var f = Frame.Empty with { Stage = Phase.Play, Active = 4095, Capacity = 12, Car = on };
        f = Frame.Parse(f.Pack());
        Check(f.Car == on && f.Riders == on.Riders && f.Driver == 7, "The car of a frame");
        Console.WriteLine("PASS seats, engine and hits travel with every frame");

        // Which seat belongs to the door somebody stands at. +z is the driver's side.
        Check(CarState.Door(.5f, 2.7f) == 0 && CarState.Door(.5f, -3) == 1 && CarState.Door(-1.8f, 2.6f) == 2 && CarState.Door(-1.8f, -2.6f) == 3, "Doors");
        Check(CarState.Door(0, 0) == -1 && CarState.Door(5, 2.7f) == -1 && CarState.Door(-4, 2.7f) == -1 && CarState.Door(.5f, 5) == -1 && CarState.Door(.5f, -5) == -1, "Too far from a door");
        Console.WriteLine("PASS every door leads to its own seat");
    }
}
