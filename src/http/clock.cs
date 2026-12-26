namespace tsonic.node_csharp;
using System;
using System.Globalization;

public static class http_clock
{
    [ThreadStatic] private static long cachedSecond;
    [ThreadStatic] private static string? cachedText;
    public static string httpDate()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        long second = now.ToUnixTimeSeconds();
        if (cachedText is null || second != cachedSecond)
        {
            cachedSecond = second;
            cachedText = now.ToString("R", CultureInfo.InvariantCulture);
        }
        return cachedText;
    }
}
