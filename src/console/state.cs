namespace tsonic.node_csharp;
using System;
using System.Collections.Generic;

public static class console_state
{
    public sealed class ConsoleState
    {
        private uint currentDepth;
        private readonly Dictionary<string, long> counts = new(StringComparer.Ordinal);
        private readonly Dictionary<string, long> starts = new(StringComparer.Ordinal);
        public uint depth() => currentDepth;
        public void setDepth(uint value) => currentDepth = value;
        public long? count(string label) => counts.TryGetValue(label, out long value) ? value : null;
        public void setCount(string label, long value) => counts[label] = value;
        public long? start(string label) => starts.TryGetValue(label, out long value) ? value : null;
        public void setStart(string label, long? value)
        {
            if (value is long start) starts[label] = start;
            else starts.Remove(label);
        }
    }

    [ThreadStatic] private static ConsoleState? current;
    public static ConsoleState defaultState() => current ??= new ConsoleState();
}
