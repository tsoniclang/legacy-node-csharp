namespace tsonic.node_csharp;
using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

public static partial class dns_native
{
    // Do not rely on a dispatcher continuation to destroy the native channel.
    // The program may already have shut down when poll completes.
    private static async Task Pump(Query q, Channel owner, GCHandle handle, CancellationToken stop)
    {
        try
        {
            while (!q.Cancelled && !stop.IsCancellationRequested && q.Status < 0 && q.Failure == null)
            {
                var interests = new DescriptorWait.Interest[q.Sockets.Count];
                int index = 0;
                foreach (var (fd, events) in q.Sockets)
                    interests[index++] = new() { Fd = fd, Events = events };
                await q.Interrupt.WaitAsync(interests, NextTimeout(owner.Pointer)).ConfigureAwait(false);
                if (q.Cancelled || stop.IsCancellationRequested) return;
                int input = -1, output = -1;
                foreach (var item in interests)
                {
                    if (item.Returned == 0) continue;
                    if ((item.Events & 1) != 0 && (item.Returned & ~4) != 0) input = item.Fd;
                    if ((item.Events & 4) != 0 && (item.Returned & ~1) != 0) output = item.Fd;
                    break;
                }
                unsafe { DnsCares.Process(owner.Pointer, input, output); }
            }
        }
        catch (Exception failure) { q.Failure = failure; }
        finally
        {
            owner.Dispose();
            handle.Free();
        }
    }
}
