namespace tsonic.node_csharp;
using System;

public static class @net_options
{
    [ThreadStatic] private static bool? automatic;
    [ThreadStatic] private static uint? limit;
    public static bool defaultFamily() => automatic ?? true;
    public static void selectFamily(bool value) => automatic = value;
    public static uint? defaultLimit() => limit;
    public static void setLimit(uint value) => limit = value;
}
