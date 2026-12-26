namespace tsonic.node_csharp;
using System;
public static class OsProbe
{
    public static void Main()
    {
        if (os.processors() == 0 || os.totalMemory() <= 0 || os.freeMemory() < 0) throw new Exception("host information");
        if (os.systemName().Length == 0 || os.loadAverages().Length != 3 || os.systemUptime() < 0) throw new Exception("system status");
        if (OperatingSystem.IsMacOS() && os.systemUptime() % 1 != 0) throw new Exception("Darwin uptime precision");
        if (process.memoryLimit() < 0 || process.availableBytes() < 0) throw new Exception("memory limits");
        using var user = os.accountDetails();
        if (user.username().Length == 0 || user.home().Length == 0) throw new Exception("account");
        using var machines = os.networkSnapshot();
        foreach (var row in machines.rows())
            if (row.owner() >= machines.names().Length) throw new Exception("network owner");
        using var page = os.cpuSnapshot();
        string[] models = page.models();
        uint[] speeds = page.speeds();
        double[] times = page.times();
        if (models.Length == 0 || speeds.Length != models.Length || times.Length != models.Length * 5) throw new Exception("CPU records");
    }
}
