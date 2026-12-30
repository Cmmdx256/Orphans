# Orphans 0.7.7: Tailscale and lobby test

**English** · [Türkçe](TAILSCALE-TEST.tr.md)

## Result

Two Granny 1.3.5 processes on the same Windows computer opened an encrypted session over the device's Tailscale IPv4 address and TCP 38641. The Windows connection table confirmed that the guest's target address matched the Tailscale address. Both games ran on one computer, so this test does not verify a connection from a remote device, network permissions, internet delay or a Steam session.

## Trials

- The host created a direct IP room and added the address to the invitation. The guest read the invitation, address, port and password requirement correctly. Real invitations and IP addresses are not kept in this report.
- In the first trial the host could not start before the guest was ready. When the guest got ready with F8, the host went to the settings with F1. Difficulty and theme were locked for the guest. When the host changed the difficulty and changed it back, the guest saw the same order.
- In the first round the intro ended at its normal time. In the second round test code moved the host to the house scene and the guest followed. In both rounds two players reached the playing stage in the house with the same settings. The measurements do not claim to be simultaneous to the frame.
- The local pause panel was opened on each side in turn. The game clock went on, the room kept two people and the panel closed. When the guest used the game's main menu button, the host kept playing in the house.
- In the third round `clickSkipButton` became active in both processes about 6 seconds after the intro began. The [other mod](https://github.com/Qubovskyy/Granny-Multiplayer-Mod/blob/a0d76dd733bfdffec7d50fc89d3cef838890071d/src/Sync/GameFlow.cs#L228-L240) switches this component off for the guest. Orphans did not have the same limit. Whether the guest can really skip the scene was not tried with the key.

## Method and limits

The Orphans sources were built with test input in a separate copy of the game. Room.cs, which handles the network, was not changed. The test used a temporary file instead of the system clipboard. Key actions and the pause panel were triggered by a program. The physical Esc key, the real clipboard and a friend's computer were not tested. The installed game files, Tailscale and the firewall settings were not changed.

## Comparison with the shared repository

- The [Granny MP connection code](https://github.com/Qubovskyy/Granny-Multiplayer-Mod/blob/a0d76dd733bfdffec7d50fc89d3cef838890071d/src/Net/Session.cs#L140-L156) can carry game data over Steam. The [default port of its direct connection is UDP 27777](https://github.com/Qubovskyy/Granny-Multiplayer-Mod/blob/a0d76dd733bfdffec7d50fc89d3cef838890071d/src/Core/Cfg.cs#L100).
- In Orphans 0.7.7 the [Steam lobby](SteamMenu.cs) handles discovery and invitations, and opening a Steam room needs a relay. [Direct IP](Room.cs) uses TCP. Tailscale does not need the Orphans Service. All players should use the same Orphans version.
- In the [other mod's F1 menu](https://github.com/Qubovskyy/Granny-Multiplayer-Mod/blob/a0d76dd733bfdffec7d50fc89d3cef838890071d/src/UI/LobbyUI.cs#L1087-L1102) the Start button confirms the host's settings. In Orphans 0.7.7, F1 or F9 first opens the game settings. When the host presses Continue, the guests move on automatically.
