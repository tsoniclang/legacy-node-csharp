using System;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

public static partial class network_socket
{
    // Bind with an endpoint whose cleanup we own. The framework's Unix endpoint
    // removes by name alone and could remove a replacement after a rename.
    internal sealed partial class BoundPath(UnixDomainSocketEndPoint endpoint, string path) : EndPoint
    {
        private readonly string fullPath = Path.GetFullPath(path);
        private (ulong Device, ulong Inode) identity;

        public override AddressFamily AddressFamily => AddressFamily.Unix;
        public override SocketAddress Serialize() => endpoint.Serialize();
        public override EndPoint Create(SocketAddress address) => endpoint.Create(address);

        [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
        private static unsafe partial int lstat(string path, ulong* info);

        private unsafe (ulong, ulong)? Identity()
        {
            // Linux x64 and Darwin arm64 use 144-byte stat records, with different mode offsets.
            ulong* info = stackalloc ulong[18];
            if (lstat(fullPath, info) != 0) return null;
            bool mac = OperatingSystem.IsMacOS();
            ulong mode = mac ? info[0] >> 32 : info[3];
            if ((mode & 0xf000) != 0xc000) return null;
            return (mac ? info[0] & uint.MaxValue : info[0], info[1]);
        }

        internal void Remember() => identity = Identity() ??
            throw new IOException("ENOTSOCK: Bound pathname is no longer a socket");

        internal void Release()
        {
            if (Identity() != identity) return;
            try { File.Delete(fullPath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
