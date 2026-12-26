namespace tsonic.node_csharp;
using System;
using System.Runtime.InteropServices;
using System.Text;

public static partial class process_native
{
    public sealed class ReadStreamHandle
    {
        private readonly string_decoder.NativeDecoder decoder = new("utf8");
        public stream_native.NativeStream stream() => stream_native.standard(0);
        public string decodeWrite(ReadOnlySpan<byte> data) => decoder.read(data, false);
        public string decodeEnd() => decoder.read(ReadOnlySpan<byte>.Empty, true);
    }
    [StructLayout(LayoutKind.Sequential)] private struct Window { internal ushort Rows, Columns, X, Y; }
    [LibraryImport("System.Native", EntryPoint = "SystemNative_GetWindowSize")]
    private static unsafe partial int GetWindowSize(nint fd, Window* size);
    [LibraryImport("libc")] private static partial int isatty(int fd);
    [LibraryImport("libc", SetLastError = true)] private static unsafe partial nint write(int fd, byte* data, nuint size);
    public static stream_native.NativeStream outputStream(int fd) => stream_native.standard(fd);
    public static bool isTerminal(int fd) => isatty(fd) == 1;
    public static unsafe uint? terminalSize(int fd)
    {
        Window size = default;
        return GetWindowSize(fd, &size) == 0 ? (uint)size.Columns | ((uint)size.Rows << 16) : null;
    }
    public static unsafe void writeDescriptor(int fd, string text)
    {
        byte[] data = Encoding.UTF8.GetBytes(text);
        fixed (byte* p = data)
        {
            int offset = 0;
            while (offset < data.Length)
            {
                nint count = write(fd, p + offset, (nuint)(data.Length - offset));
                if (count < 0)
                {
                    int error = Marshal.GetLastPInvokeError();
                    if (error == 4) continue;
                    throw HostError.Failure(error, "write");
                }
                if (count == 0) throw new System.IO.IOException("write returned zero");
                offset += checked((int)count);
            }
        }
    }
}
