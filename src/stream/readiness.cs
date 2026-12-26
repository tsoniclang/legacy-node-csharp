namespace tsonic.node_csharp;
using System.Threading.Tasks;

public static partial class stream_native
{
    private static async Task PollAsync(Adoption port, short events)
    {
        var ending = ProgramDispatch.End(ProgramDispatch.Current);
        while (!ended(port) && port.Paused) await port.State.Changed.Task.WaitAsync(ending);
        if (ended(port)) return;
        int fd = port.State.Descriptor ?? throw Closed();
        if (DescriptorWait.Ready(fd, events)) return;
        var wake = new DescriptorWait();
        var waits = port.State.Waits ??= [];
        waits.Add(wake);
        try
        {
            await wake.WaitAsync(fd, events, port.State.OwnedFd);
            ending.ThrowIfCancellationRequested();
        }
        finally { waits.Remove(wake); }
    }
}
