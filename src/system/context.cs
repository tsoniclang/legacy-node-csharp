namespace tsonic.node_csharp;
using System;

public static class system_context
{
    public static int workerIdentity() => WorkerIdentity.Identity();
    public static int takeWorkerChannel() => WorkerIdentity.Take();
    public static string workingFolder() => Environment.CurrentDirectory;
    public static string? variable(string name) => ProcessEnvironment.Get(name);
}
