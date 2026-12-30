using System;
using System.Linq;
using UnityEngine;
using U = UnityEngine.Object;

namespace Orphans;

// What makes Grandpa's rifle a thing of this game like any other: the game's own mark in the middle of the
// screen, its own line about dropping, and the hand that loads it.
internal sealed class RifleHands : IDisposable
{
    readonly InventoryController inventory;
    readonly PickUp pickUp;
    readonly soundEffects effects;
    readonly Transform hers;
    readonly GunMotion motion = new();
    GameObject shell, theirs;
    Vector3 place;
    Quaternion turn = Quaternion.identity;
    float length = 1;
    bool dropping;

    // Whether the mark in the middle is ours.
    internal bool Pointing { get; private set; }

    internal RifleHands(InventoryController inventory, PickUp pickUp, Transform hers)
    {
        this.inventory = inventory;
        this.pickUp = pickUp;
        this.hers = hers;
        effects = U.FindObjectsOfType<soundEffects>(true).FirstOrDefault();
    }

    internal void Prompt(bool look, bool held)
    {
        if (pickUp && (look || Pointing))
        {
            Show(pickUp.mittenRing, look);
            Show(pickUp.ShotgunText, look);
        }
        Pointing = look;
        var line = inventory ? inventory.dropObjectButton : null;
        if (held) { Show(line, true); dropping = true; }
        else if (dropping)
        {
            dropping = false;
            // The line may belong to a thing of the game by now.
            if (!InHand()) Show(line, false);
        }
    }

    internal void Mark() { if (Pointing && pickUp) Show(pickUp.mittenRing, true); }

    bool InHand()
    {
        foreach (var thing in House.Hands(inventory)) if (thing && thing.activeSelf) return true;
        return false;
    }

    static void Show(GameObject o, bool on) { if (o && o.activeSelf != on) o.SetActive(on); }

    // The same ray the game's pickup looks along.
    internal bool AtShell()
    {
        var eye = pickUp.SeeRay ? pickUp.SeeRay.transform : null;
        return eye && Physics.Raycast(eye.position, eye.forward, out var hit, 5, pickUp.layerMask) && hit.collider && hit.collider.gameObject.tag == "ammo";
    }

    // ---- In the hand ----

    internal void Hold(Transform hand, float size)
    {
        place = hand.localPosition;
        turn = hand.localRotation;
        length = size;
        if (!hers) return;
        var filter = hers.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f && f.sharedMesh);
        var look = filter ? filter.GetComponent<MeshRenderer>() : null;
        if (!look) return;
        shell = new GameObject("OrphansShell") { layer = hand.gameObject.layer };
        shell.transform.SetParent(hand.parent, false);
        var whole = hand.parent.lossyScale;
        var size3 = filter.transform.lossyScale;
        shell.transform.localScale = new Vector3(size3.x / whole.x, size3.y / whole.y, size3.z / whole.z);
        shell.transform.localRotation = Quaternion.Inverse(hand.parent.rotation) * filter.transform.rotation;
        shell.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
        shell.AddComponent<MeshRenderer>().sharedMaterials = look.sharedMaterials;
        shell.SetActive(false);
    }

    internal void Taken()
    {
        Rest();
        motion.Raise();
        if (effects) effects.loadedPickup();
    }
    internal void Load() => motion.Load();
    internal void Kick() => motion.Kick();
    internal void Rest() { motion.Rest(); if (shell) shell.SetActive(false); }

    internal void Move(Transform hand, float dt)
    {
        motion.Step(dt);
        var (at, facing) = Placed(motion);
        hand.localPosition = at;
        hand.localRotation = facing;
        if (!shell) return;
        Show(shell, motion.Shell);
        if (motion.Shell) shell.transform.localPosition = Fed(motion, at);
    }

    (Vector3 At, Quaternion Turn) Placed(GunMotion m) => (
        place + (Vector3.down * (m.Drop * .38f) + Vector3.left * m.Side + turn * Vector3.back * (m.Back * .09f)) * length,
        turn * Quaternion.Euler(m.Tilt, 0, m.Roll));
    Vector3 Fed(GunMotion m, Vector3 at) => at + turn * (Vector3.Lerp(new Vector3(-.4f, .05f, -.3f), new Vector3(0, .06f, -.1f), m.Way) * length);

    // The rifle in somebody else's hands, for whoever looks through their eyes. Held carries the picture of it as it
    // lies in the hand at rest.
    internal void Follow(GunMotion m, Transform held)
    {
        var (at, facing) = Placed(m);
        var by = facing * Quaternion.Inverse(turn);
        held.localRotation = by;
        held.localPosition = at - by * place;
        if (!shell || !m.Shell) { if (theirs) Show(theirs, false); return; }
        if (!theirs) theirs = U.Instantiate(shell, held, false);
        Show(theirs, true);
        var back = Quaternion.Inverse(by);
        theirs.transform.localPosition = back * (Fed(m, at) - held.localPosition);
        theirs.transform.localRotation = back * shell.transform.localRotation;
    }

    public void Dispose()
    {
        try { Prompt(false, false); } catch { }
        if (shell) U.Destroy(shell);
        if (theirs) U.Destroy(theirs);
        shell = theirs = null;
    }
}
