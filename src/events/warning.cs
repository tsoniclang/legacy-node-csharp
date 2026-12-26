namespace tsonic.node_csharp;
using System;

public static class events_warning
{
    internal sealed record Warning(string Message, string Name, string? Code, string? Detail);

    public static void reportWarning(events_registry.Owner owner, string message, string name, string? code, string? detail)
    {
        owner.Warnings.Enqueue(new(message, name, code, detail));
        if (owner.Warnings.Count == 1)
            owner.Loop.Post(static o => Flush((events_registry.Owner)o!), owner);
    }

    internal static void Flush(events_registry.Owner owner)
    {
        while (owner.Warnings.TryDequeue(out var item))
        {
            string prefix = item.Code == null ? "" : $"[{item.Code}] ";
            string extra = item.Detail == null ? "" : $"\n{item.Detail}";
            Console.Error.WriteLine($"(node:{Environment.ProcessId}) {prefix}{item.Name}: {item.Message}{extra}");
            try { owner.Notices(new(events_registry.Kind.Warning), item.Message, item.Name, item.Code, item.Detail); }
            catch (Exception error) { owner.Uncaught(error); }
        }
    }
}
