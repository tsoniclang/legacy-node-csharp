namespace tsonic.node_csharp;
using System;
using System.Globalization;
using System.IO;

// Only the controller hierarchy visible to the calling process applies.
internal static class MemoryController
{
    private static string Unescape(string path) => path.Replace(@"\040", " ").Replace(@"\011", "\t")
        .Replace(@"\012", "\n").Replace(@"\134", "\\");

    private static bool Memory(string controllers) => Array.IndexOf(controllers.Split(','), "memory") >= 0;

    private static long Read(string path, bool optional)
    {
        string text;
        try { text = File.ReadAllText(path).Trim(); }
        catch (Exception e) when (optional && e is FileNotFoundException or DirectoryNotFoundException)
        { return long.MaxValue; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        { throw fs.Translate(e, path); }
        if (optional && text == "max") return long.MaxValue;
        if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long value))
            throw HostError.Failure(5, path);
        return value;
    }

    private static long Amount(string path, bool unified, bool remaining)
    {
        long max = Read(Path.Join(path, unified ? "memory.max" : "memory.limit_in_bytes"), true);
        long high = Read(Path.Join(path, unified ? "memory.high" : "memory.soft_limit_in_bytes"), true);
        long limit = Math.Min(max, high);
        // v1 rounds an unlimited byte count down to a whole number of pages.
        if (limit == long.MaxValue || !unified && limit >= 0x7ffffffffffff000L) return long.MaxValue;
        if (!remaining) return limit;
        long used = Read(Path.Join(path, unified ? "memory.current" : "memory.usage_in_bytes"), false);
        return Math.Max(0, limit - used);
    }

    internal static long Hierarchy(string[] groups, string[] mounts, bool remaining)
    {
        string? v1 = null, v2 = null;
        foreach (string record in groups)
        {
            string[] parts = record.Split(':', 3);
            if (parts.Length != 3) continue;
            if (parts[0] == "0" && parts[1].Length == 0) v2 = Unescape(parts[2]);
            else if (Memory(parts[1])) v1 = Unescape(parts[2]);
        }

        long bound = long.MaxValue;
        foreach (string line in mounts)
        {
            int at = line.IndexOf(" - cgroup", StringComparison.Ordinal);
            if (at < 0) continue;
            string[] type = line[(at + 3)..].Split(' ');
            bool unified = type[0] == "cgroup2";
            if (!unified && (type[0] != "cgroup" || type.Length < 3 || !Memory(type[2]))) continue;
            string? group = unified ? v2 : v1;
            if (group is null || !group.StartsWith('/') || Array.IndexOf(group.Split('/'), "..") >= 0) continue;
            string[] parts = line[..at].Split(' ', 6);
            if (parts.Length < 5) throw HostError.Failure(5, "/proc/self/mountinfo");
            string root = Unescape(parts[3]).TrimEnd('/');
            if (root.Length > 0 && group != root && !group.StartsWith(root + "/", StringComparison.Ordinal)) continue;
            string mount = Unescape(parts[4]);
            string path = Path.Join(mount, group[root.Length..].Trim('/'));
            while (true)
            {
                bound = Math.Min(bound, Amount(path, unified, remaining));
                if (path == mount) break;
                path = Path.GetDirectoryName(path) ?? throw HostError.Failure(5, "/proc/self/mountinfo");
            }
        }
        return bound;
    }

    internal static long Limit(bool remaining) =>
        Hierarchy(File.ReadAllLines("/proc/self/cgroup"), File.ReadAllLines("/proc/self/mountinfo"), remaining);
}
