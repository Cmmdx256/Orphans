using System;
using System.Runtime.CompilerServices;

// A failed check is an unhandled exception. Report it and exit with code 1
// instead of letting Windows open an application error window.
internal static class Quiet
{
    [ModuleInitializer]
    internal static void Install() => AppDomain.CurrentDomain.UnhandledException += (_, e) =>
    {
        Console.Error.WriteLine("FAIL " + e.ExceptionObject);
        Environment.Exit(1);
    };
}
