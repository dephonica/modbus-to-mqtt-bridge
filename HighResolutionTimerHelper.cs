using System.Diagnostics;

namespace M2mBridge;

internal static class HighResolutionTimerHelper
{
    public static long MillisecondsToHrTicks(this long milliseconds)
    {
        return milliseconds * (Stopwatch.Frequency / 1000);
    }

    public static long MillisecondsToHrTicks(this int milliseconds)
    {
        return milliseconds * (Stopwatch.Frequency / 1000);
    }

    public static long HrTicksToMilliseconds(this long hrTicks)
    {
        return hrTicks * 1000 / Stopwatch.Frequency;
    }
}
