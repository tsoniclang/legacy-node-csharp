namespace tsonic.node_csharp;
using System;
using System.Collections;
using System.Collections.Generic;

internal static class ProcessEnvironment
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, string> Values = ReadInitial();

    private static Dictionary<string, string> ReadInitial()
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
            if (entry.Key is string key && entry.Value is string value)
                result[key] = value;
        return result;
    }

    internal static string? Get(string name)
    {
        lock (Gate) return Values.GetValueOrDefault(name);
    }

    internal static string[] Names()
    {
        lock (Gate) return [.. Values.Keys];
    }

    internal static Dictionary<string, string> Snapshot()
    {
        lock (Gate) return new Dictionary<string, string>(Values, StringComparer.Ordinal);
    }

    internal static void Change(string name, string? value)
    {
        lock (Gate)
        {
            if (value is null) Values.Remove(name);
            else Values[name] = value;
        }
    }
}
