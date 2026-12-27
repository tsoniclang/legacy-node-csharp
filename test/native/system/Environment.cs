namespace tsonic.node_csharp;
using System;

internal static class EnvironmentProbe
{
    static void Main()
    {
        if (system_context.workerIdentity() != 0 || system_context.takeWorkerChannel() != -1)
            throw new Exception("Unexpected worker channel");
        if (system_context.workingFolder() != Environment.CurrentDirectory) throw new Exception();
        if (buffer.maxLengthNative() != (ulong)Array.MaxLength ||
            buffer.stringMaxLengthNative() != 0x3fffffdf) throw new Exception("Buffer bounds");
    }
}
