using System.Diagnostics;

public static class NetTime
{
    private static readonly Stopwatch Clock = Stopwatch.StartNew();

    public static long NowMs { get { return Clock.ElapsedMilliseconds; } }
}
