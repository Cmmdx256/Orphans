using System;
using System.Linq;
using System.Net;

namespace Orphans;

internal enum RoomKind { Direct, Local, Relay }
internal enum PasteResult { Invite, Address, Empty, InvalidInvite, InvalidAddress, Multiple, OtherVersion }

internal static class InviteText
{
    public const string Prefix = "ORPHANS-R-";
    public const string PasswordPrefix = "ORPHANS-S-";
    const int PayloadLength = 88;
    public static int Length => Prefix.Length + PayloadLength;

    public static RoomKind KindFor(IPAddress adapter) => adapter.Equals(IPAddress.None)
        ? RoomKind.Relay : adapter.Equals(IPAddress.Any) ? RoomKind.Direct : RoomKind.Local;

    public static bool Decode(string code, out byte[] data)
    {
        data = null;
        if (code == null || code.Length != Length) return false;
        bool password = code.StartsWith(PasswordPrefix, StringComparison.Ordinal);
        if (!password && !code.StartsWith(Prefix, StringComparison.Ordinal)) return false;
        byte[] raw = new byte[password ? 65 : 64];
        if (!Convert.TryFromBase64String(code.Substring(Prefix.Length), raw, out int size) || size != raw.Length ||
            password && raw[64] > 1) return false;
        data = raw;
        return true;
    }

    public static bool RequiresPassword(byte[] raw) => raw != null && raw.Length > 64 && raw[64] != 0;

    // Only the user-selected, optional destination is shared. The underlying
    // room token keeps the 0.8.0 wire format and can still be copied separately.
    public static string Format(string code, RoomKind kind, string shared, int hostPort = DirectAddress.DefaultPort)
    {
        if (!Decode(code, out var raw) || (kind == RoomKind.Relay) != raw.Take(16).Any(x => x != 0))
            throw new FormatException();
        string suffix = kind.ToString().ToUpperInvariant();
        if (!string.IsNullOrWhiteSpace(shared))
        {
            if (!TryShare(kind, shared, out string address, hostPort)) throw new FormatException();
            suffix += " " + address;
        }
        return code + " [" + suffix + "]";
    }

    public static bool TryAddress(RoomKind kind, string value, out string normalized)
    {
        normalized = "";
        if (kind == RoomKind.Relay) return ServiceAddress.TryNormalize(value, out normalized);
        if (kind != RoomKind.Direct || !DirectAddress.TryParse(value, out string host, out int port)) return false;
        normalized = host + ":" + port;
        return true;
    }

    public static bool TryShare(RoomKind kind, string value, out string normalized, int hostPort = DirectAddress.DefaultPort)
    {
        if (kind == RoomKind.Direct && !string.IsNullOrWhiteSpace(value))
        {
            value = value.Trim();
            if (value.StartsWith("tcp://", StringComparison.OrdinalIgnoreCase)) value = value.Substring(6);
            if (!value.Contains(':')) value += ":" + hostPort;
        }
        if (!TryAddress(kind, value, out normalized)) return false;
        var uri = new Uri("tcp://" + normalized);
        return !uri.IsLoopback && uri.Host != "0.0.0.0" && uri.Host != "[::]" && uri.Host != "255.255.255.255";
    }

    public static PasteResult Read(string text, out string code, out RoomKind kind, out string shared) =>
        Read(text, out code, out kind, out shared, out _);

    public static PasteResult Read(string text, out string code, out RoomKind kind, out string shared, out bool passwordRequired)
    {
        code = shared = "";
        passwordRequired = false;
        kind = RoomKind.Direct;
        if (string.IsNullOrWhiteSpace(text)) return PasteResult.Empty;
        if (text.Length > 4096) return PasteResult.InvalidInvite;
        int start = text.IndexOf("ORPHANS-", StringComparison.OrdinalIgnoreCase);
        if (start < 0) return PasteResult.Address;
        if (text.Contains('.') && DirectAddress.TryParse(text, out _, out _)) return PasteResult.Address;
        for (int next = start + 8; next <= text.Length - Length; next += 8)
        {
            next = text.IndexOf("ORPHANS-", next, StringComparison.Ordinal);
            if (next < 0 || next > text.Length - Length) break;
            if (Decode(text.Substring(next, Length), out _)) return PasteResult.Multiple;
        }
        if (start + 10 <= text.Length && text[start + 9] == '-' && text[start + 8] is >= 'A' and <= 'Z')
        {
            string made = text.Substring(start, 10);
            if (made != Prefix && made != PasswordPrefix) return PasteResult.OtherVersion;
        }
        if (text.Length - start < Length) return PasteResult.InvalidInvite;
        string token = text.Substring(start, Length);
        if (!Decode(token, out var raw)) return PasteResult.InvalidInvite;
        passwordRequired = RequiresPassword(raw);
        bool relay = raw.Take(16).Any(x => x != 0);
        kind = relay ? RoomKind.Relay : RoomKind.Direct;
        string rest = text.Substring(start + Length).TrimStart();
        if (rest.StartsWith("[", StringComparison.Ordinal))
        {
            int end = rest.IndexOf(']');
            if (rest.StartsWith("[RELAY [", StringComparison.Ordinal) && end >= 0)
                end = rest.IndexOf(']', end + 1);
            if (end < 0) return PasteResult.InvalidInvite;
            string[] parts = rest.Substring(1, end - 1).Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return PasteResult.InvalidInvite;
            switch (parts[0])
            {
                case "DIRECT": kind = RoomKind.Direct; break;
                case "RELAY": kind = RoomKind.Relay; break;
                case "LOCAL": kind = RoomKind.Local; break;
                default: return PasteResult.InvalidInvite;
            }
            if (relay != (kind == RoomKind.Relay)) return PasteResult.InvalidInvite;
            if (parts.Length == 2 && !TryShare(kind, parts[1], out shared)) return PasteResult.InvalidAddress;
        }
        code = token;
        return PasteResult.Invite;
    }
}

// Retain validated input across failed connections only while the join form
// is open. Neither an invite nor an address supplied by it is auto-saved.
internal sealed class JoinDraft
{
    public string Code { get; private set; } = "";
    public RoomKind Kind { get; private set; } = RoomKind.Direct;
    public string Address = "";
    public bool Ready => Code.Length != 0;
    public bool PasswordRequired { get; private set; }
    string imported = "";
    public void ClearInvite() => Reset(Address == imported || Kind != RoomKind.Direct ? "" : Address);
    public void Reset(string address = "")
    {
        Code = imported = "";
        Address = address;
        Kind = RoomKind.Direct;
        PasswordRequired = false;
    }

    public PasteResult Paste(string text, string relayDefault = "")
    {
        var result = InviteText.Read(text, out string code, out RoomKind kind, out string shared, out bool passwordRequired);
        if (result == PasteResult.Address)
        {
            if (!InviteText.TryAddress(Kind, text, out string address)) return PasteResult.InvalidAddress;
            Address = address;
            imported = "";
        }
        if (result != PasteResult.Invite) return result;
        PasswordRequired = passwordRequired;
        if (shared.Length > 0) Address = shared;
        else if (kind != Kind || Address == imported) Address = kind == RoomKind.Relay ? relayDefault : "";
        imported = shared;
        Code = code;
        Kind = kind;
        return result;
    }

    public bool Connect(Room room, string password = null)
    {
        if (!Ready) return false;
        switch (Kind)
        {
            case RoomKind.Local: room.Join(Code, password: password); break;
            case RoomKind.Relay:
                if (!ServiceAddress.TryNormalize(Address, out var relay)) return false;
                room.Join(Code, relayAddress: relay, password: password);
                break;
            default:
                if (!DirectAddress.TryParse(Address, out var host, out int port)) return false;
                room.Join(Code, host, port, password: password);
                break;
        }
        return true;
    }
}
