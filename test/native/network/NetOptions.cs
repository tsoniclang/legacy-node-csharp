namespace tsonic.node_csharp;
using System;
public static class NetOptionsProbe
{
    public static void Main()
    {
        if (!net_options.defaultFamily() || net_options.defaultLimit() is not null) throw new Exception("defaults");
        net_options.selectFamily(false); net_options.setLimit(16);
        if (net_options.defaultFamily() || net_options.defaultLimit() != 16) throw new Exception("setters");
    }
}
