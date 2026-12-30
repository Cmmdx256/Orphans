using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using BepInEx;
using UnityEngine;

namespace Orphans
{
    // Two releases can share Application.version while their IL2CPP layouts
    // differ. Only enable co-op on the assembly/metadata pair tested together.
    internal static class Compatibility
    {
        const string Version = "1.3.5";
        const string Code = "9F7AA2A1663A4209AD2D892D84575E791B5F8761848D8E7ED47D7A6AEB0490E4";
        const string Metadata = "A103D5D4B6EF508C138BAE8CBE51EB1C8C57E8B8054B9DCCAA4E2F480AB72977";
        static Task<bool> check;
        internal static bool Checking => check is { IsCompleted: false };
        internal static bool Supported => check is { IsCompletedSuccessfully: true, Result: true };
        internal static void Begin()
        {
            if (Application.version != Version) return;
            var directory = Paths.GameRootPath;
            check = Task.Run(() =>
            {
                try
                {
                    return Matches(Path.Combine(directory, "GameAssembly.dll"), Code)
                        && Matches(Path.Combine(directory, "Granny_Data", "il2cpp_data", "Metadata", "global-metadata.dat"), Metadata);
                }
                catch (Exception) { return false; }
            });
        }

        static bool Matches(string path, string expected)
        {
            using var stream = File.OpenRead(path);
            using var sha = SHA256.Create();
            return Convert.ToHexString(sha.ComputeHash(stream)) == expected;
        }
    }
}

// The generated Unity interop exposes a stripped NullableAttribute without constructors.
namespace System.Runtime.CompilerServices
{
    [System.AttributeUsage(System.AttributeTargets.All)]
    internal sealed class NullableAttribute : System.Attribute
    {
        public NullableAttribute(byte value) { }
        public NullableAttribute(byte[] values) { }
    }
}
