namespace tsonic.node_csharp;
using System;
using System.IO;

internal static class Command
{
    public static void Main()
    {
        var temp = Directory.CreateTempSubdirectory();
        var dir = Path.Join(temp.FullName, "one");
        var file = Path.Join(dir, "source");
        var link = Path.Join(dir, "link");
        if (fs.makeFolder(dir, true) != dir || fs.makeFolder(dir, true) != null) throw new Exception();
        fs.writeText(file, "a😀", false);
        fs.makeLink("source", link);
        if ((fs.statNumbers(link, false)[0] & 61440) != 40960 || fs.statNumbers(link, true)[1] != 5) throw new Exception();
        if (fs.readText(link, "utf8") != "a😀" || fs.fullPath(link) != fs.fullPath(file)) throw new Exception();
        if (fs.listFolder(dir)[0] != "link" || process.programArguments()[2] != "check") throw new Exception();
    }
}
