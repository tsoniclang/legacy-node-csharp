namespace tsonic.node_csharp;
using System;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;

// Build beside src/system/{DescriptorWait,Dispatch,HostError}.cs.
internal sealed class Interrupt : SynchronizationContext, IServiceProvider
{
    private readonly CancellationTokenSource stop = new();
    public object GetService(Type type) => stop.Token;

    public static void Main()
    {
        using var pipe = new AnonymousPipeServerStream(PipeDirection.In);
        var handle = pipe.SafePipeHandle;
        int fd = checked((int)handle.DangerousGetHandle());
        var loop = new Interrupt();
        SetSynchronizationContext(loop);
        try
        {
            var quiet = new DescriptorWait();
            Task indefinite = quiet.WaitAsync(fd, 1, handle);
            for (int i = 0; i < 1000; i++)
            {
                var first = new DescriptorWait();
                var second = new DescriptorWait();
                var third = new DescriptorWait();
                Task a = first.WaitAsync(fd, 1, handle);
                Task b = second.WaitAsync(fd, 1, handle);
                second.Wake();
                Task c = third.WaitAsync(fd, 1, handle);
                first.Wake();
                third.Wake();
                if (!Task.WaitAll([a, b, c], 2000) || indefinite.IsCompleted)
                    throw new Exception("Lost or spurious wake in round " + i);
            }
            var timed = new DescriptorWait();
            if (!timed.WaitAsync([new() { Fd = fd, Events = 1 }], 5, handle).Wait(2000))
                throw new Exception("Deadline not delivered");
            loop.stop.Cancel();
            try { indefinite.GetAwaiter().GetResult(); throw new Exception("Shutdown not observed"); }
            catch (OperationCanceledException) { }
        }
        finally
        {
            loop.stop.Cancel();
            loop.stop.Dispose();
            SetSynchronizationContext(null);
        }
    }
}
