using System;
using UnityEngine;

namespace Orphans;

internal sealed partial class Game
{
    // Car is not used any more: the host drives it. The numbers of the others stay.
    enum Strike : byte { None, Gun, Arrow, Pepper, Car, Mother, Attic, Santa }
    readonly float[] nextStrike = new float[Frame.MaxPlayers];
    bool atticWasDead, motherWasHit;
    LittleSantaController littleSanta;
    void InitializeWeapons()
    {
        littleSanta = UnityEngine.Object.FindObjectOfType<LittleSantaController>(true);
        atticWasDead = atticSpider && atticSpider.spiderDead;
        motherWasHit = mother && mother.getShot;
    }

    // Guest AI is disabled, so its Update can't consume the original
    // shootGun / arrowHit / PepperSprayHit flags. Forward their rising edge
    // to the sole active native AI. Never synthesize despawn or respawn times.
    void SyncWeapons(Frame f)
    {
        if (room.Host) return;
        bool live = f.Alive(room.Slot) && !requested && reaction == Hit.None && !observing;
        void Send(Strike kind, Transform target)
        {
            if (!live || !target || !target.gameObject.activeInHierarchy) return;
            room.Send(new Change(Op.Strike, (uint)day, At(target, (byte)kind)));
        }
        if (brain.hitByGun) { Send(Strike.Gun, brain.transform); brain.hitByGun = false; }
        if (brain.hitByArrow) { Send(Strike.Arrow, brain.transform); brain.hitByArrow = false; }
        if (brain.hitByPepper || brain.hitByPepperStart)
        {
            Send(Strike.Pepper, brain.transform);
            brain.hitByPepper = brain.hitByPepperStart = false;
        }
        brain.hitByCar = false; // The host drives the car and hits her with it.
        if (littleSanta && littleSanta.getHit)
        {
            Send(Strike.Santa, littleSanta.transform);
            littleSanta.getHit = false;
        }
        if (mother)
        {
            if (mother.getShot && !motherWasHit) Send(Strike.Mother, mother.transform);
            motherWasHit = mother.getShot;
        }
        if (atticSpider)
        {
            if (atticSpider.spiderDead && !atticWasDead) Send(Strike.Attic, atticSpider.transform);
            atticWasDead = atticSpider.spiderDead;
        }
    }

    void ReceiveStrike(int sender, Change e)
    {
        var f = room.State;
        if (!room.Host || sender <= 0 || !f.Alive(sender) || f.Stage != Phase.Play ||
            (down & (1 << sender)) != 0 || Now < nextStrike[sender]) return;
        var who = f.Players[sender];
        var kind = (Strike)e.Data.Flags;
        if (!who.Ready || who.Away || kind is < Strike.Gun or > Strike.Santa or Strike.Car) return;
        bool gun = house.OwnsWeapon(sender, "OldShotgunHand") || Grandpa.Current?.Rifle?.Armed(sender) == true;
        bool bow = house.OwnsWeapon(sender, "ArmborstHand");
        if (!(kind switch
        {
            Strike.Gun => gun,
            Strike.Arrow => bow,
            Strike.Pepper => house.OwnsWeapon(sender, "PepperSprayHand"),
            Strike.Mother or Strike.Attic or Strike.Santa => gun || bow,
            _ => false
        })) return;
        var target = kind == Strike.Santa ? (littleSanta ? littleSanta.transform : null) :
            kind == Strike.Mother ? (mother ? mother.transform : null) :
            kind == Strike.Attic ? (atticSpider ? atticSpider.transform : null) : brain.transform;
        if (!target || !target.gameObject.activeInHierarchy || Dist(Vec(e.Data), target.position) > 5) return;
        if (Dist(Vec(who), target.position) > (kind == Strike.Pepper ? 8 : 65)) return;
        nextStrike[sender] = Now + .28f;
        if (kind == Strike.Santa)
        {
            if (!littleSanta.getHit) littleSanta.GetHit = true;
            return;
        }
        if (kind == Strike.Mother)
        {
            if (!f.NoSewerSpider) mother.getShot = true;
            return;
        }
        if (kind == Strike.Attic)
        {
            if (!atticSpider.spiderDead) atticSpider.spiderIsDead();
            return;
        }
        if (!brain.animationHolder.activeInHierarchy || brain.hitByGun || brain.hitByCar || brain.hitByArrow) return;
        switch (kind)
        {
            case Strike.Gun: brain.hitByGun = true; break;
            case Strike.Arrow: brain.hitByArrow = true; break;
            case Strike.Pepper: brain.hitByPepper = true; break;
        }
    }
}
