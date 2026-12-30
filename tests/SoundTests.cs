using System;
using System.IO;
using Orphans;

internal static class SoundTests
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    internal static void Run()
    {
        Memory();
        Thuds();
        Held();
        Wire();
        Pipe();
    }

    // The steel pipe rings when his arm arrives, and for a bullet as soon as whoever it hit goes down.
    static void Pipe()
    {
        Check(!PipeRules.Rings(false, true, .1f) && PipeRules.Rings(false, true, PipeRules.Shot), "A bullet is not heard when it hits");
        Check(!PipeRules.Rings(true, false, .5f) && PipeRules.Rings(true, false, GrandpaPose.Meets), "A blow is not heard at its contact");
        // He shot and missed, and strikes right after: the arm decides.
        Check(!PipeRules.Rings(true, true, .5f), "A blow was taken for a shot");
        // Neither was seen yet: wait a moment, but never for good.
        Check(!PipeRules.Rings(false, false, .2f) && PipeRules.Rings(false, false, PipeRules.Doubt), "A hit nobody saw stays silent");
        Console.WriteLine("PASS the steel pipe rings for a blow and for a bullet, each at its contact");
    }

    static void Memory()
    {
        // A player opens a locker; the host's own game plays nothing, so the report is heard.
        var memory = new SoundMemory();
        Check(memory.Reported(7, 0, 1, 2, 3, 10, 2), "A reported sound was lost");
        Check(!memory.Reported(7, 0, 1.5f, 2, 3, 10.1f, 3), "A second computer's report doubled a sound");
        Check(memory.Reported(7, 0, 1, 2, 3, 10.3f, 2), "The same player doing it again was silenced");
        Check(memory.Reported(8, 0, 1, 2, 3, 10.3f, 4), "Another clip was swallowed");
        Check(memory.Reported(7, 0, 30, 2, 3, 10.3f, 4), "The same clip far away was swallowed");

        // Report first, own door script a frame later: once.
        memory = new SoundMemory();
        Check(memory.Reported(7, 0, 0, 0, 0, 1, 0), "report");
        Check(!memory.Own(7, 0, 1, 0, 0, 1.02f), "The door played again after its report");
        Check(memory.Own(7, 0, 1, 0, 0, 1.6f), "A later opening was silenced");

        // Own game first, report afterwards: once.
        memory = new SoundMemory();
        Check(memory.Own(7, 0, 0, 0, 0, 1), "own");
        Check(!memory.Reported(7, 0, 0, 0, 0, 1.15f, 0), "A report doubled an own sound");
        Check(memory.Own(7, 0, 0, 0, 0, 1.3f), "The game's own repeat was silenced");
        Check(memory.Reported(7, 0, 0, 0, 0, 1 + SoundMemory.Window + 1, 0), "An old sound still counted");

        // A box picks one of several clips; the place and the box decide.
        memory = new SoundMemory();
        Check(memory.Own(11, 99, 0, 0, 0, 1), "own box");
        Check(!memory.Reported(12, 99, 0, 0, 0, 1.1f, 0), "Another clip of the same box doubled it");
        Check(memory.Reported(12, 0, 0, 0, 0, 1.1f, 0), "An unrelated clip was taken for the box");

        // A flood cannot grow the list without end.
        memory = new SoundMemory();
        for (uint i = 0; i < 1000; i++) memory.Reported(i, 0, 0, 0, 0, 1, 0);
        Check(memory.Reported(1, 0, 0, 0, 0, 1, 0), "Old entries were kept beyond the limit");
        Console.WriteLine("PASS a shared sound is heard once, whoever reports it");
    }

    static void Thuds()
    {
        Check(DropThud.Fall(0) == 0 && Math.Abs(DropThud.Fall(1.23f) - .5f) < .01f && DropThud.Fall(500) == 2.5f &&
            DropThud.Fall(float.NaN) == 1, "Fall time");

        // The game's own thud arrives: nothing is added.
        var thud = new DropThud(10, 1.2f);
        Check(thud.Allow(), "The first thud was refused");
        Check(!thud.Allow(), "Rattling down the stairs made a second thud");
        for (float t = 10.5f; t < 14; t += .05f) Check(!thud.Missing(t), "A thud was added after the game's own");
        Check(!thud.Over(12.5f) && thud.Over(10 + DropThud.Landing + .1f), "The watch ends too early or never");

        // Nothing is heard: once, and only after the landing.
        thud = new DropThud(10, 1.2f);
        Check(!thud.Missing(10.3f), "Thud before it landed");
        int added = 0;
        for (float t = 10; t < 15; t += .02f) if (thud.Missing(t)) added++;
        Check(added == 1, "A silent drop must be heard exactly once");
        Check(!thud.Allow(), "The late game thud doubled ours");

        // The game's thud came before the drop was noticed.
        thud = new DropThud(10, 1, 9.9f);
        Check(thud.Heard && !thud.Missing(20) && !thud.Allow(), "An early thud was forgotten");
        Check(!new DropThud(10, 1, 2).Heard, "A thud of long ago counted");
        Console.WriteLine("PASS a dropped thing thuds once, even when the game stays silent");
    }

    static void Held()
    {
        // The winch turns for six seconds. Reports leave on the next house tick, one in four
        // is lost and the others arrive up to 100 ms late. It must not stutter at the watcher.
        const float tick = .05f;
        var arrivals = new System.Collections.Generic.List<float>();
        float next = 0, last = 0;
        int sent = 0;
        for (float t = 0; t < 6; t += tick)
        {
            if (t < next) continue;
            next = t + HeldSound.Every;
            last = t;
            if (sent++ % 4 != 3) arrivals.Add(t + .02f * (sent % 6));
        }
        float until = arrivals[0] + HeldSound.Keep;
        foreach (var at in arrivals.GetRange(1, arrivals.Count - 1))
        {
            Check(at <= until, "A lost report made a gap in a held sound");
            until = at + HeldSound.Keep;
        }
        Check(until - last < 1.25f, "A held sound runs on long after it was let go");
        Console.WriteLine("PASS a held sound survives a lost report and ends soon after");
    }

    static void Wire()
    {
        using var wire = new MemoryStream();
        var sound = new Change(Op.Sound, 123, new Pose(1, 2, 3, 0, 11) { LampPower = 200, Held = uint.MaxValue, HeadHeight = 1 });
        sound.Write(new BinaryWriter(wire));
        wire.Position = 0;
        Check(Change.Read(new BinaryReader(wire)) == sound, "Sound on the wire");
        Check(BoundedChangeQueue.IsContinuous(Op.Sound), "A sound must give way when a peer falls behind");
        Console.WriteLine("PASS sound reports on the wire");
    }
}
