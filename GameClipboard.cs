using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace Orphans;

internal static class GameClipboard
{
    const uint UnicodeText = 13, Moveable = 2;
    [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr window);
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("user32.dll")] static extern bool EmptyClipboard();
    [DllImport("user32.dll")] static extern IntPtr GetClipboardData(uint format);
    [DllImport("user32.dll")] static extern IntPtr SetClipboardData(uint format, IntPtr data);
    [DllImport("user32.dll")] static extern IntPtr GetActiveWindow();
    [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr memory);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr memory);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr memory);
    [DllImport("kernel32.dll")] static extern UIntPtr GlobalSize(IntPtr memory);

    static bool ReadWindows(out string text)
    {
        text = "";
        if (!OpenClipboard(IntPtr.Zero)) return false;
        try
        {
            IntPtr data = GetClipboardData(UnicodeText);
            if (data == IntPtr.Zero) return false;
            ulong bytes = GlobalSize(data).ToUInt64();
            int chars = (int)Math.Min(bytes / 2, 4096UL);
            if (chars == 0) return false;
            IntPtr ptr = GlobalLock(data);
            if (ptr == IntPtr.Zero) return false;
            try { text = (Marshal.PtrToStringUni(ptr, chars) ?? "").Split('\0')[0]; }
            finally { GlobalUnlock(data); }
            return true;
        }
        finally { CloseClipboard(); }
    }

    static bool WriteWindows(string text)
    {
        IntPtr window = GetActiveWindow();
        if (window == IntPtr.Zero)
        {
            using var process = Process.GetCurrentProcess();
            window = process.MainWindowHandle;
        }
        if (window == IntPtr.Zero || !OpenClipboard(window)) return false;
        IntPtr memory = IntPtr.Zero;
        try
        {
            byte[] bytes = Encoding.Unicode.GetBytes(text + "\0");
            memory = GlobalAlloc(Moveable, (UIntPtr)(uint)bytes.Length);
            if (memory == IntPtr.Zero) return false;
            IntPtr ptr = GlobalLock(memory);
            if (ptr == IntPtr.Zero) return false;
            try { Marshal.Copy(bytes, 0, ptr, bytes.Length); }
            finally { GlobalUnlock(memory); }
            if (!EmptyClipboard() || SetClipboardData(UnicodeText, memory) == IntPtr.Zero) return false;
            memory = IntPtr.Zero;
            return true;
        }
        finally
        {
            if (memory != IntPtr.Zero) GlobalFree(memory);
            CloseClipboard();
        }
    }

    public static string Read()
    {
        try { if (OperatingSystem.IsWindows() && ReadWindows(out string text)) return text; }
        catch (Exception) { }
        try { return GUIUtility.systemCopyBuffer ?? ""; }
        catch (Exception) { return ""; }
    }

    public static bool Write(string text)
    {
        try { if (OperatingSystem.IsWindows() && WriteWindows(text)) return true; }
        catch (Exception) { }
        try { GUIUtility.systemCopyBuffer = text; return Read() == text; }
        catch (Exception) { return false; }
    }
}
