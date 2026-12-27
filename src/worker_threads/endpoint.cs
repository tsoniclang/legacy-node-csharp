namespace tsonic.node_csharp;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

internal sealed class WorkerEndpoint : IDisposable
{
    private SafeFileHandle? socket;
    private readonly HashSet<DescriptorWait> waits = [];
    private bool writing, peerEnded;
    internal readonly long Key;
    internal bool Started, Closing;
    internal WorkerIncoming Incoming = new();
    internal readonly Queue<WorkerOutgoing> Output = new();
    internal WorkerEndpoint(SafeFileHandle handle, long key)
    {
        socket = handle;
        Key = key;
        worker_threads_native.Observe(this);
    }

    internal SafeFileHandle Open()
    {
        if (Closing || socket == null)
            throw new IOException("ERR_CLOSED_MESSAGE_PORT: Message port is closed");
        return socket;
    }

    internal async Task Wait(short events)
    {
        if (socket == null || (Closing && events == 1))
            return;
        var wait = new DescriptorWait();
        waits.Add(wait);
        try
        {
            await wait.WaitAsync(WorkerTransport.Number(socket), events, socket);
        }
        catch
        {
            Dispose();
            throw;
        }
        finally
        {
            waits.Remove(wait);
        }
    }

    internal bool Enqueue(WorkerOutgoing frame)
    {
        if (peerEnded)
        {
            frame.Dispose();
            return false;
        }

        Output.Enqueue(frame);
        return Resume();
    }

    // True starts exactly one writeMessages task. Other posts join the queue.
    internal bool Resume() => !writing && Output.Count != 0 && !Flush();
    internal bool Flush()
    {
        try
        {
            while (socket != null && Output.TryPeek(out var frame))
            {
                int result = frame.Flush(socket);
                if (result == 0)
                {
                    writing = true;
                    return false;
                }

                Output.Dequeue().Dispose();
                if (result < 0)
                {
                    peerEnded = true;
                    ClearOutput();
                    break;
                }
            }
        }
        catch
        {
            ClearOutput();
            if (Closing)
                Dispose();
            throw;
        }

        writing = false;
        if (Closing)
            Dispose();
        return true;
    }

    private void ClearOutput()
    {
        writing = false;
        while (Output.TryDequeue(out var value))
            value.Dispose();
    }

    private void StopReader()
    {
        Closing = true;
        foreach (var wait in waits)
            wait.Wake();
        if (!Incoming.Delivered)
        {
            Incoming.Dispose();
            Incoming = new();
        }
    }

    internal void Finish()
    {
        if (Closing)
            return;
        if (writing)
            StopReader();
        else
            Dispose();
    }

    public void Dispose()
    {
        if (socket == null)
            return;
        StopReader();
        ClearOutput();
        socket.Dispose();
        socket = null;
    }
}
