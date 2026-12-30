# Orphans service

**English** · [Türkçe](ACCOUNTS.tr.md)

With the published service archive, install the .NET 10 ASP.NET Core runtime and run `dotnet Orphans.Service.dll` from the extracted directory.

The relay is independent of the optional browser login endpoints. Build with the .NET 10 SDK. Running `dotnet run --project service` starts the relay on loopback port 38642 and the default ASP.NET web host. For a dedicated deployment, bind ORPHANS_BIND to the service interface, set ORPHANS_PORT to a TCP port between 1024 and 65535 and restrict its firewall to your group. Put the service hostname and port, for example `relay.example.org:38642`, in each player's cmmdx256/plugins/relay.txt. Use a separate machine from the players to avoid exposing a player's address. No direct Internet fallback is supported.

The relay and the mod must come from the same release. Version 0.11.0 changed the relay protocol, and relays from older versions do not work with it. Only the host that created a room can register it. For each guest, the relay gives the host a random-looking tag instead of an address. The tag lets the host limit password guesses and keep a removed player out. It changes when the relay restarts.

Room registration is an opaque rendezvous hash. A separate pinned TLS connection authenticates the host and carries the private ticket through the relay. A relay sees endpoint addresses, timing and traffic sizes. It can disrupt connections. The built-in connection and rate limits are suitable for a private test. Deploy behind appropriate network controls. Do not log bodies, headers, invite codes, cookies or query strings.

## Optional provider setup

Leave ORPHANS_ACCOUNTS_ORIGIN unset to disable account routes. Otherwise configure Kestrel with a trusted HTTPS certificate and HTTPS binding. The service checks the HTTPS scheme and authority directly. Set ORPHANS_ACCOUNTS_ORIGIN to the exact HTTPS origin without a path. Save this same origin in cmmdx256/plugins/accounts.txt. Players must trust this operator. Only the operator supplies app credentials using the server environment.

- [Epic web authorization](https://dev.epicgames.com/docs/web-api-ref/authentication) uses ORPHANS_EPIC_CLIENT_ID, ORPHANS_EPIC_CLIENT_SECRET and ORPHANS_EPIC_DEPLOYMENT_ID. Register the origin plus /accounts/epic as redirect URI and enable basic_profile.
- [Game Jolt signed requests](https://gamejolt.com/game-api/doc/construction) use ORPHANS_GAMEJOLT_GAME_ID and ORPHANS_GAMEJOLT_PRIVATE_KEY. The browser form accepts a username and game token. The service handles this token to perform the [authentication request](https://gamejolt.com/game-api/doc/users/auth). Never enter a password. Never place private keys in the mod.

The ephemeral attempt expires after three minutes. Sign-in starts are limited to 8 per IP per minute, with 64 active attempts globally and 8 active attempts per IP; expired attempts are pruned before admission. Only a sanitized display name passes to the mod. Room participants can choose nicknames, so account names confer no privileges. Provider logins and account ownership have not been verified against live applications. Epic friends and social invites are not implemented.