namespace tsonic.node_csharp;
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

public static partial class network_socket
{
    // The framework's Unix endpoint removes by name alone. Keep the directory
    // alive across rename, and unlink only the socket we actually bound.
    internal sealed partial class BoundPath : EndPoint
    {
        private readonly UnixDomainSocketEndPoint endpoint;
        private readonly SafeFileHandle directory;
        private readonly string name;
        private (ulong Device, ulong Inode)? identity;

        internal BoundPath(UnixDomainSocketEndPoint point, string path)
        {
            endpoint = point;
            name = Path.GetFileName(path);
            string? folder = Path.GetDirectoryName(path);
            // O_DIRECTORY | O_CLOEXEC, plus O_PATH on Linux. No creation mode.
            int flags = OperatingSystem.IsMacOS() ? 0x1100000 : 0x290000;
            int fd = open(string.IsNullOrEmpty(folder) ? "." : folder, flags);
            if (fd < 0) throw HostError.Failure(Marshal.GetLastPInvokeError(), "open");
            directory = new SafeFileHandle(fd, ownsHandle: true);
        }

        public override AddressFamily AddressFamily => AddressFamily.Unix;
        public override SocketAddress Serialize()
        {
            // Bind needs the exact path. Accept reuses this endpoint as the
            // destination for a peer address, which can be longer than ours.
            if (identity == null) return endpoint.Serialize();
            var address = new SocketAddress(AddressFamily.Unix, SocketAddress.GetMaximumAddressSize(AddressFamily.Unix));
            var local = endpoint.Serialize();
            local.Buffer.Span[..local.Size].CopyTo(address.Buffer.Span);
            return address;
        }
        public override EndPoint Create(SocketAddress address) => endpoint.Create(address);

        [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
        private static partial int open(string folder, int flags);
        [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8)]
        private static unsafe partial int fstatat(SafeFileHandle folder, string name, ulong* info, int flags);
        [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8)]
        private static partial int unlinkat(SafeFileHandle folder, string name, int flags);

        private unsafe (ulong, ulong)? Identity()
        {
            // Both Linux x64 and Darwin arm64 use 144-byte stat records.
            ulong* info = stackalloc ulong[18];
            bool mac = OperatingSystem.IsMacOS();
            if (fstatat(directory, name, info, mac ? 0x20 : 0x100) != 0) return null;
            ulong mode = mac ? info[0] >> 32 : info[3];
            if ((mode & 0xf000) != 0xc000) return null;
            return (mac ? info[0] & uint.MaxValue : info[0], info[1]);
        }

        internal void Remember() => identity = Identity() ??
            throw new IOException("ENOTSOCK: Bound pathname is no longer a socket");

        internal void Release()
        {
            try
            {
                if (identity != null && Identity() == identity) _ = unlinkat(directory, name, 0);
            }
            finally { directory.Dispose(); }
        }
    }
}
