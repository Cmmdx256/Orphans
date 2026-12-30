using System;

namespace Orphans;

internal sealed partial class Game
{
    public void Escape(byte route)
    {
        if (room.Host) EscapeEvent(0, route);
        else room.Send(new Change(Op.End, route));
    }

    // The front door and the tunnels. The car reports to nobody: the host drives it.
    void EscapeEvent(int src, byte route)
    {
        var f = room.State;
        if (!room.Host || f.Stage != Phase.Play || !f.Alive(src) || (down & (1 << src)) != 0 || route is not (1 or 3)) return;
        Leave(f, (ushort)(1 << src), route, false);
    }

    void Leave(Frame f, ushort leaving, byte route, bool withoutGranny)
    {
        ushort escaped = (ushort)(f.Escaped | (leaving & f.Active & ~down));
        uint routes = f.Routes;
        for (int i = 0; i < Frame.MaxPlayers; i++)
            if (((escaped & ~f.Escaped) & (1 << i)) != 0) routes |= (uint)route << (2 * i);
        bool won = (f.Active & ~escaped) == 0;
        room.Publish(f with
        {
            Stage = won ? Phase.Won : Phase.Play, Exit = route, CarWithoutGranny = withoutGranny,
            Escaped = escaped, Routes = routes, Car = f.Car.Keep(~leaving),
            QuietCar = (ushort)(f.QuietCar | (withoutGranny ? leaving & escaped : 0))
        });
        nextFrame = 0;
    }
}
