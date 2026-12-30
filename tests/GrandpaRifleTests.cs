using System;
using System.Numerics;
using Orphans;

internal static class GrandpaRifleTests
{
    static void Check(bool ok, string what)
    {
        if (!ok) throw new Exception("FAIL Grandpa's rifle: " + what);
    }

    static Pose Word(byte owner, byte shells, ushort revision = 0, float x = 0) =>
        new(x, 0, 0, 0, 0) { LightFlags = owner, LampPower = shells, Prompt = revision };

    public static void Run()
    {
        Book();
        Wire();
        Debt();
        Reach();
        foreach (var (w, h) in new[] { (640f, 480f), (1280f, 720f), (3440f, 1440f) })
        {
            Box a = RifleHud.Shell(w, h, 0, 2), b = RifleHud.Shell(w, h, 1, 2);
            Check(a.X + a.W < b.X && b.X + b.W < w && a.X > w * .7f && a.Y == b.Y && a.Y + a.H < h * .85f, "the shells stand side by side at the edge");
        }
    }

    static void Book()
    {
        var book = new RifleBook();
        Check(book.Owner == RifleBook.His && !book.Take(1, 0, true, 1) && !book.Fire(1, 10), "his rifle is nobody's");
        book.PutDown();
        ushort seen = book.Revision;
        Check(book.Owner == RifleBook.Floor && book.Shells == 2, "loaded when it first falls");
        Check(!book.Take(1, (ushort)(seen - 1), true, 1), "an old revision takes nothing");
        Check(!book.Take(1, seen, false, 1), "a hidden or dead player takes nothing");
        Check(!book.Take(1, seen, true, 9.1f) && !book.Take(1, seen, true, float.NaN), "too far away");
        Check(!book.Take(-1, seen, true, 1) && !book.Take(Frame.MaxPlayers, seen, true, 1), "no such player");
        Check(book.Take(1, seen, true, 9), "taken from the floor");
        Check(!book.Take(2, seen, true, 1) && !book.Take(2, book.Revision, true, 1), "only one holds it");
        Check(!book.TakeBack() && book.Owner == 1, "he cannot take it out of a hand");
        Check(!book.MayDrop(2, 1) && !book.MayDrop(1, 15) && !book.MayDrop(1, float.NaN) && book.MayDrop(1, 14), "only the holder drops it, near himself");
        Check(!book.Fire(2, 10) && !book.Fire(-1, 10) && !book.Fire(99, 10), "only the holder shoots");
        Check(book.Fire(1, 10) && book.Shells == 1, "one shell");
        Check(!book.Fire(1, 10.1f), "cadence");
        Check(book.Fire(1, 10.4f) && book.Shells == 0 && !book.Fire(1, 12), "empty");
        Check(book.Armed(1, 11) && !book.Armed(1, 12) && !book.Armed(2, 11), "the last shell still hits for a moment");
        book.PutDown();
        Check(book.Shells == 0 && book.Owner == RifleBook.Floor, "a later drop keeps what is left");
        Check(book.Take(3, book.Revision, true, 1) && !book.Armed(3, 20), "an empty rifle is carried, not shot");
        book.PutDown();
        Check(book.TakeBack() && book.Owner == RifleBook.His && book.TakeBack(), "he takes it back");
        seen = book.Revision;
        book.NewDay();
        Check(book.Owner == RifleBook.His && book.Revision != seen && !book.Armed(1, 10.5f), "a new day");
        book.PutDown();
        Check(book.Shells == 2, "out of his hands it is loaded again");
        book.NewDay();
        Check(book.Owner == RifleBook.Floor && book.Shells == 2, "overnight it stays on the floor, nobody brings it back to him");
        Check(!book.Armed(-1, 0) && !book.Armed(Frame.MaxPlayers, 0), "no such shooter");
        Check(!book.Load(1, 20) && book.Take(1, book.Revision, true, 1) && !book.Load(1, 20), "no third shell, none on the floor");
        Check(book.Fire(1, 21) && !book.Load(2, 22) && !book.Load(-1, 22) && book.Load(1, 22) && book.Shells == 2, "one of the game's shells is one shot");
        Check(book.Fire(1, 23) && book.Fire(1, 24) && book.Load(1, 25) && !book.Load(1, 25.2f) && book.Load(1, 26.2f), "one shell after the other");
        var other = new RifleBook();
        other.Copy(1, 0, 4);
        Check(!other.Copy(1, 1, 4) && other.Shells == 1, "a loaded shell is no shot");
    }

    static void Wire()
    {
        Check(RifleBook.TryRead(Word(254, 2, 7), out int owner, out int shells, out ushort revision) && owner == RifleBook.His && shells == 2 && revision == 7, "his");
        Check(RifleBook.TryRead(Word(255, 0), out owner, out _, out _) && owner == RifleBook.Floor, "floor");
        Check(RifleBook.TryRead(Word(11, 1), out owner, out _, out _) && owner == 11, "last slot");
        foreach (byte bad in new byte[] { 12, 100, 253 }) Check(!RifleBook.TryRead(Word(bad, 1), out _, out _, out _), "owner " + bad);
        Check(!RifleBook.TryRead(Word(1, 3), out _, out _, out _) && !RifleBook.TryRead(Word(1, 255), out _, out _, out _), "too many shells");
        Check(!RifleBook.TryRead(Word(1, 1, 0, float.NaN), out _, out _, out _), "no place");
        foreach (int who in new[] { RifleBook.His, RifleBook.Floor, 0, 11 })
            Check(RifleBook.TryRead(Word(RifleBook.Code(who), 1), out owner, out _, out _) && owner == who, "round trip " + who);

        var copy = new RifleBook();
        Check(!copy.Copy(RifleBook.Floor, 2, 1), "a fall is no shot");
        Check(!copy.Copy(4, 2, 2), "a take is no shot");
        Check(copy.Copy(4, 1, 2) && copy.Shells == 1, "a shot");
        Check(!copy.Copy(4, 1, 2), "the same word again is none");
        Check(!copy.Copy(RifleBook.Floor, 0, 3), "nor is a drop");
    }

    static void Debt()
    {
        var debt = new RifleDebt();
        Check(debt.Left(2, 100) == 2, "nothing open");
        debt.Shot(100);
        debt.Shot(100.4f);
        Check(debt.Left(2, 100.5f) == 0, "two shots on their way");
        debt.Counted(1);
        Check(debt.Left(1, 100.6f) == 0, "one counted");
        debt.Counted(1);
        Check(debt.Left(0, 100.7f) == 0, "both counted");
        debt.Counted(-2);
        Check(debt.Left(2, 100.8f) == 2, "more shells than before open nothing");
        debt.Shot(101);
        Check(debt.Left(2, 105) == 2, "a refused shot is forgotten");
        debt.Shot(106);
        debt.Clear();
        Check(debt.Left(2, 106) == 2, "a new owner owes nothing");
    }

    static void Reach()
    {
        var feet = new Vector3(0, 0, 10);
        float Ray(Vector3 from, Vector3 to, float length = 100) => GrandpaReach.Ray(from, Vector3.Normalize(to - from), length, feet);
        Check(Math.Abs(Ray(new(0, 2, 0), new(0, 2, 10)) - 9.45f) < .001f, "straight on");
        Check(Ray(new(.5f, 2, 0), new(.5f, 2, 10)) > 0 && Ray(new(.6f, 2, 0), new(.6f, 2, 10)) < 0, "his width");
        Check(Ray(new(0, 4.3f, 0), new(0, 4.3f, 10)) > 0 && Ray(new(0, 4.5f, 0), new(0, 4.5f, 10)) < 0, "his height");
        Check(Ray(new(0, 2, 0), new(0, 2, -10)) < 0, "behind");
        Check(Ray(new(0, 2, 0), new(0, 2, 10), 9) < 0, "out of range");
        Check(Math.Abs(Ray(new(0, 10, 10), new(0, 0, 10)) - 5.6f) < .001f, "from above");
        Check(Ray(new(0, 2, 10), new(0, 2, 20)) == 0, "from inside");
        Check(GrandpaReach.Segment(new(-3, 2, 10), new(3, 2, 10), feet) > 0, "an arrow that passed through between two frames");
        Check(GrandpaReach.Segment(new(-3, 2, 10), new(-1, 2, 10), feet) < 0, "an arrow not there yet");
        Check(GrandpaReach.Segment(new(3, 2, 10), new(3, 2, 10), feet) < 0, "an arrow that lies still");

        var eye = new Vector3(0, 3, 0);
        var thing = new Vector3(0, .1f, 3);
        var at = Vector3.Normalize(thing - eye);
        Check(GrandpaReach.LooksAt(eye, at, thing), "looked at");
        Check(GrandpaReach.LooksAt(eye, at, thing + new Vector3(.55f, 0, 0)), "close beside the line");
        Check(!GrandpaReach.LooksAt(eye, at, thing + new Vector3(1.2f, 0, 0)), "beside it");
        Check(!GrandpaReach.LooksAt(eye, -at, thing), "looking away");
        Check(!GrandpaReach.LooksAt(eye, Vector3.Normalize(new Vector3(0, .1f, 6) - eye), new(0, .1f, 6)), "too far");

        var forward = Vector3.UnitZ;
        Check(GrandpaReach.Sprayed(eye, forward, new(0, 0, 5)), "in the spray");
        Check(!GrandpaReach.Sprayed(eye, forward, new(0, 0, 6)), "past the spray");
        Check(!GrandpaReach.Sprayed(eye, -forward, new(0, 0, 3)), "behind the spray");
        Check(!GrandpaReach.Sprayed(eye, forward, new(3, 0, 3)), "outside the cone");
        Console.WriteLine("PASS Grandpa's rifle rules and reach");
    }
}
