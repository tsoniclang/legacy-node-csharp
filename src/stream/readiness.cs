using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

public static partial class stream_native
{
    private static async Task PollAsync(Adoption port, short events)
    {
        var ending = ProgramDispatch.End(ProgramDispatch.Current);
        while (!ended(port) && port.Paused) await port.State.Changed.Task.WaitAsync(ending);
        if (ended(port)) return;
        int fd = port.State.Descriptor ?? throw Closed();
        if (DescriptorWait.Ready(fd, events)) return;
        SafeFileHandle? handle = port.State.OwnedFd;
        bool retained = false;
        var wake = new DescriptorWait();
        var waits = port.State.Waits ??= [];
        waits.Add(wake);
        try
        {
            handle?.DangerousAddRef(ref retained);
            await Task.Run(() =>
            {
                try
                {
                    using (wake)
                    using (ending.UnsafeRegister(static item => ((DescriptorWait)item!).Wake(), wake))
                        wake.Wait(fd, events);
                }
                finally
                {
                    if (retained) handle!.DangerousRelease();
                    retained = false;
                }
            });
            ending.ThrowIfCancellationRequested();
        }
        finally
        {
            waits.Remove(wake);
            wake.Dispose();
            if (retained) handle!.DangerousRelease();
        }
    }
}
