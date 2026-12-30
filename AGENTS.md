# Orphans multiplayer

**English** · [Türkçe](AGENTS.tr.md)

Rule of the shared world: the original single-player game components and events are the reference. A change one player makes in the shared world, including undoing it, must give the same result on the host, on all clients and for spectators. Check state, animation, sound, collision and visibility together.

Keep detection, hiding, traps, damage, death, escape and local controls per player. Preserve local graphics, language, pause menu and lighting. The host validates shared mutations and publishes authoritative results. A spectator never supplies gameplay input. Test with both a guest and a host initiating each change, including reversals, disconnects, and the next day. Record unverified cases. Never ship game assets, identifiers, account secrets or direct peer IP addresses.

Trusted-client alpha: the host checks wire structure, roster, phase and per-player state, but generic guest Flag/Active changes are not puzzle-legality checks. Use rooms only with trusted players. A hardened mode must add per-object proximity and puzzle-prerequisite validation before applying those changes; do not silently weaken the native-game synchronization rule to add cheating protection.

Documentation is kept in English and Turkish. Change both versions of a document together.
