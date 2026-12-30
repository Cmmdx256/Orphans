using System;

internal static class AttemptThrottleTests
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    internal static void Run()
    {
        var start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var throttle = new AttemptThrottle(2, TimeSpan.FromMinutes(1));
        Check(throttle.TryAcquire("192.0.2.1", start), "first request should be allowed");
        Check(throttle.TryAcquire("192.0.2.1", start.AddSeconds(30)), "second request should be allowed");
        Check(!throttle.TryAcquire("192.0.2.1", start.AddSeconds(31)), "per-IP limit should reject the third request");
        Check(throttle.TryAcquire("192.0.2.2", start.AddSeconds(31)), "other IPs should have independent limits");
        Check(throttle.TryAcquire("192.0.2.1", start.AddMinutes(1)), "window should reset");
        throttle.Prune(start.AddMinutes(2));
        Check(throttle.TryAcquire("192.0.2.1", start.AddMinutes(2)), "pruned entries should be reusable");
        Console.WriteLine("PASS sign-in per-IP attempt throttling");
    }
}
