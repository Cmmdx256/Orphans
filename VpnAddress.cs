using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;

namespace Orphans;

// Only examine local adapters on explicit request. An address prefix alone
// does not identify a VPN. Never fall back to the default internet interface.
internal readonly record struct VpnAddress(string Provider, string Address)
{
    internal readonly record struct Adapter(string Name, string Description, bool Up, IPAddress Ip);

    static string ProviderFor(string name, string description)
    {
        string label = name + " " + description;
        bool Has(string value) => label.Contains(value, StringComparison.OrdinalIgnoreCase);
        if (Has("Tailscale")) return "Tailscale";
        if (Has("Radmin VPN") || Has("RadminVPN")) return "Radmin VPN";
        if (Has("Hamachi")) return "Hamachi";
        if (Has("ZeroTier")) return "ZeroTier";
        if (Has("NetBird")) return "NetBird";
        if (Has("SoftEther") || Has("VPN Client Adapter")) return "SoftEther";
        if (Has("WireGuard")) return "WireGuard";
        if (Has("OpenVPN") || Has("TAP-Windows")) return "OpenVPN";
        return null;
    }

    static IEnumerable<Adapter> LocalAdapters()
    {
        NetworkInterface[] interfaces;
        try { interfaces = NetworkInterface.GetAllNetworkInterfaces(); }
        catch (NetworkInformationException) { yield break; }
        foreach (var nic in interfaces)
        {
            if (nic.OperationalStatus != OperationalStatus.Up ||
                ProviderFor(nic.Name, nic.Description) == null) continue;
            UnicastIPAddressInformationCollection unicast;
            try { unicast = nic.GetIPProperties().UnicastAddresses; }
            catch (NetworkInformationException) { continue; }
            foreach (var item in unicast)
                yield return new Adapter(nic.Name, nic.Description, true, item.Address);
        }
    }

    internal static VpnAddress[] Available(IEnumerable<Adapter> adapters = null)
    {
        var matches = new List<VpnAddress>();
        foreach (var adapter in adapters ?? LocalAdapters())
        {
            if (!adapter.Up || adapter.Ip == null) continue;
            var provider = ProviderFor(adapter.Name, adapter.Description);
            var ip = adapter.Ip.GetAddressBytes();
            if (provider == null || ip.Length != 4 || ip[0] is 0 or 127 or >= 224 ||
                ip[0] == 169 && ip[1] == 254) continue;
            if (provider == "Tailscale" && !(ip[0] == 100 && ip[1] is >= 64 and <= 127)) continue;
            matches.Add(new VpnAddress(provider, adapter.Ip.ToString()));
        }
        return matches.OrderBy(a => a.Provider == "Tailscale" ? 0 : 1)
            .ThenBy(a => a.Provider, StringComparer.Ordinal)
            .ThenBy(a => a.Address, StringComparer.Ordinal)
            .DistinctBy(a => a.Address).ToArray();
    }

    internal static int Next(VpnAddress[] choices, string draft)
    {
        if (choices.Length == 0) return -1;
        if (!DirectAddress.TryParse(draft, out var current, out _)) return 0;
        return (Array.FindIndex(choices, a => a.Address == current) + 1) % choices.Length;
    }
}
