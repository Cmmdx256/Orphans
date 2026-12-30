# Review of the Granny Multiplayer Mod

**English** · [Türkçe](REPO-INCELEMESI.md)

I read the menu, lobby, shared settings, world and spectator code of the [reviewed source version](https://github.com/Qubovskyy/Granny-Multiplayer-Mod/tree/a0d76dd733bfdffec7d50fc89d3cef838890071d). I did not run the other mod. No code or assets from that repository were added to the Orphans package.

## Comparison with Orphans 0.9.1

Compared with the [user guide of the reference mod](https://github.com/Qubovskyy/Granny-Multiplayer-Mod#how-to-play)

| Function | Orphans 0.9.1 |
| --- | --- |
| Steam room | Friends-only and public lobbies, password, ID, choosing friends, Steam link and launch parameter. The experimental Steam P2P uses the old interface that comes with the game. Verification with two accounts is still open. |
| Direct connection | TCP 38641 (or the chosen port), invitation and optional password. F5 switches between active Radmin VPN, Hamachi, Tailscale and ZeroTier IPv4 addresses, and an address can be typed by hand. Not compatible with the other mod's UDP 27777 protocol. |
| Shared settings | Ready check, following the host's menu, only the host skips the intro, local pause, field-of-view lock, the day changes on the first or the last death, and optional late joining. |
| Communication | Text chat with T, optional push-to-talk with V, microphone choice, volume and range. No open microphone, voice activation or device preview. |
| Appearance | Player labels, eight outfit colours, text size, resolution and screen mode. No external model files and no model editor. |
| Gameplay | Shared survival run by the local game. No PvP role and no special rules for hiding places were added. |
| Language and access | Turkish and English. The key pairs T/V and Y/X, and a separate choice of keys in the configuration file. No Polish interface. |

0.9.1 should only be tried with trusted players. Account identities, administrator rights and game assets of another project are not added to the package.

## Decisions that went into the Orphans 0.7.7 menu

- The [start screen](https://github.com/Qubovskyy/Granny-Multiplayer-Mod/blob/a0d76dd733bfdffec7d50fc89d3cef838890071d/src/UI/LobbyUI.cs#L840-L849) separates hosting and joining. These two actions also stand out on the Orphans main screen. Address, password and connection settings open on the screen they belong to.
- The [lobby condition](https://github.com/Qubovskyy/Granny-Multiplayer-Mod/blob/a0d76dd733bfdffec7d50fc89d3cef838890071d/src/Net/Session.cs#L590) treats the host as ready. The [start check](https://github.com/Qubovskyy/Granny-Multiplayer-Mod/blob/a0d76dd733bfdffec7d50fc89d3cef838890071d/src/Sync/GameFlow.cs#L392-L409) looks at readiness again before the game starts. Orphans already had a ready check, but the guest's counter only read the local list. Guests now see the player list sent by the host. Taking readiness back hides Start again.
- The [connection options](https://github.com/Qubovskyy/Granny-Multiplayer-Mod/blob/a0d76dd733bfdffec7d50fc89d3cef838890071d/README.md#how-to-play) differ. The other mod's direct connection uses UDP. Orphans uses TCP for direct connections and asks for a room invitation. Even in the same private network the invitations of the two mods cannot be swapped. Everybody in a Tailscale group should install the same Orphans version.

## In-game comparison and further tests

- [Shared settings](https://github.com/Qubovskyy/Granny-Multiplayer-Mod/blob/a0d76dd733bfdffec7d50fc89d3cef838890071d/src/Sync/MenuOptions.cs#L90-L122) send the theme, difficulty, lighting, lock and intro choices of the host to the guest's menu. For Orphans it is useful to test together: going back from the settings, starting again with another theme, and keeping the local preferences at the end of the session.
- [World animations](https://github.com/Qubovskyy/Granny-Multiplayer-Mod/blob/a0d76dd733bfdffec7d50fc89d3cef838890071d/src/Sync/World.cs#L739-L757) distinguish a clip that stopped halfway from one that reached its last frame. The matching test for Orphans is a door or drawer used by the host and then by the guest in the opposite direction before the movement ends. Position, collision and being usable again should match on all three screens.
- The [spectator side](https://github.com/Qubovskyy/Granny-Multiplayer-Mod/blob/a0d76dd733bfdffec7d50fc89d3cef838890071d/src/Sync/Spectator.cs#L543) has separate updates for the held item and the light. When switching between two players, it should be checked that the lamp, the hiding camera and the held object change at the same time.

These last three points are suggestions for tests. Behaviour in the house was not changed in this version.
