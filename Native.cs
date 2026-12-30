using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Orphans;

internal static class Native
{
    static bool registered;

    internal static void Register()
    {
        if (registered) return;
        try { NativeLibrary.SetDllImportResolver(typeof(Native).Assembly, Resolve); }
        catch (Exception) { }
        registered = true;
    }

    static IntPtr Resolve(string name, Assembly assembly, DllImportSearchPath? path)
    {
        if (name is not ("steam_api64" or "steam_api")) return IntPtr.Zero;
        foreach (string root in Roots())
        {
            string candidate = Path.Combine(root, "Granny_Data", "Plugins", "x86_64", "steam_api64.dll");
            if (!File.Exists(candidate)) continue;
            try { return NativeLibrary.Load(candidate); }
            catch (Exception) { }
        }
        return IntPtr.Zero;
    }

    static System.Collections.Generic.IEnumerable<string> Roots()
    {
        yield return Directory.GetCurrentDirectory();
        string directory = Path.GetDirectoryName(typeof(Native).Assembly.Location);
        if (!string.IsNullOrEmpty(directory))
        {
            yield return Path.GetFullPath(Path.Combine(directory, "..", ".."));
            yield return Path.GetFullPath(Path.Combine(directory, "..", "..", ".."));
        }
        yield return AppContext.BaseDirectory;
    }
}
