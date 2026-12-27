using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Buffers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

static class NodeHand
{
    // Match node:zlib on both supported systems. GZipStream uses a different codec.
    static unsafe class Gzip
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Stream
        {
            public byte* Input;
            public uint AvailableIn;
            public nuint TotalIn;
            public byte* Output;
            public uint AvailableOut;
            public nuint TotalOut;
            public nint Message, State, Allocate, Free, Opaque;
            public int DataType;
            public nuint Adler, Reserved;
        }

        static readonly nint Library = NativeLibrary.Load(OperatingSystem.IsMacOS() ? "libz.1.dylib" : "libz.so.1");
        static readonly delegate* unmanaged[Cdecl]<nint> Version =
            (delegate* unmanaged[Cdecl]<nint>)NativeLibrary.GetExport(Library, "zlibVersion");
        static readonly delegate* unmanaged[Cdecl]<Stream*, int, int, int, int, int, nint, int, int> Init =
            (delegate* unmanaged[Cdecl]<Stream*, int, int, int, int, int, nint, int, int>)NativeLibrary.GetExport(Library, "deflateInit2_");
        static readonly delegate* unmanaged[Cdecl]<Stream*, nuint, nuint> Bound =
            (delegate* unmanaged[Cdecl]<Stream*, nuint, nuint>)NativeLibrary.GetExport(Library, "deflateBound");
        static readonly delegate* unmanaged[Cdecl]<Stream*, int, int> Deflate =
            (delegate* unmanaged[Cdecl]<Stream*, int, int>)NativeLibrary.GetExport(Library, "deflate");
        static readonly delegate* unmanaged[Cdecl]<Stream*, int> End =
            (delegate* unmanaged[Cdecl]<Stream*, int>)NativeLibrary.GetExport(Library, "deflateEnd");

        internal static byte[] Encode(byte[] data)
        {
            Stream stream = default;
            if (Init(&stream, 6, 8, 15 + 16, 8, 0, Version(), sizeof(Stream)) != 0)
                throw new InvalidDataException();
            try
            {
                int size = checked((int)Bound(&stream, (nuint)data.Length));
                byte[] buffer = ArrayPool<byte>.Shared.Rent(size);
                try
                {
                    fixed (byte* input = data, output = buffer)
                    {
                        stream.Input = input;
                        stream.AvailableIn = (uint)data.Length;
                        stream.Output = output;
                        stream.AvailableOut = (uint)size;
                        if (Deflate(&stream, 4) != 1) throw new InvalidDataException();
                    }
                    return buffer.AsSpan(0, (int)stream.TotalOut).ToArray();
                }
                finally { ArrayPool<byte>.Shared.Return(buffer, clearArray: true); }
            }
            finally { End(&stream); }
        }
    }

    static int Events()
    {
        int total = 0;
        var events = new Dictionary<string, Action<int>>(StringComparer.Ordinal);
        void First(int value) => total += value;
        void Second(int value) => total += value;
        events.Add("message", First);
        events["message"] += Second;
        for (int i = 0; i < 200000; i++)
        {
            if (!events.TryGetValue("message", out var listeners)) throw new InvalidOperationException();
            listeners(i % 7);
        }
        events.Remove("message");
        return total;
    }

    static int Digest(byte[] data, bool keyed)
    {
        var key = "sample key"u8;
        string expected = keyed ? "cdb208c11869d0a88351f64e1f883a1f276f997a754f0a147410f20474f675c1"
            : "d147c9d5f260f9e1991b277d145d31f04e04cab39b728d62ec210454351df5e3";
        Span<byte> digest = stackalloc byte[32];
        int total = 0;
        for (int i = 0; i < 2000; i++)
        {
            if (keyed) HMACSHA256.HashData(key, data, digest);
            else SHA256.HashData(data, digest);
            string value = Convert.ToHexStringLower(digest);
            if (value != expected) throw new InvalidDataException();
            total += value.Length;
        }
        return total;
    }

    static long Files(string name)
    {
        long total = 0;
        if (name == "whole")
            for (int i = 0; i < 64; ++i)
            {
                var data = File.ReadAllBytes("data");
                File.WriteAllBytes("written", data);
                total += data.Length;
            }
        else if (name == "stream")
            for (int i = 0; i < 32; ++i)
            {
                using var input = File.OpenRead("data");
                using var output = File.Create("written");
                input.CopyTo(output);
                total += output.Position;
            }
        else
            for (int i = 0; i < 128; ++i)
            {
                var entries = Directory.GetFileSystemEntries("tree", "*", SearchOption.AllDirectories);
                if (entries.Length != 264) throw new InvalidDataException();
                foreach (var path in entries) total += Encoding.UTF8.GetByteCount(path.AsSpan(5));
            }
        return total;
    }

    internal static (long, long) Bench(string name)
    {
        var data = File.ReadAllBytes("unicode");
        string text = File.ReadAllText("unicode");
        long total = 0;
        long start = Stopwatch.GetTimestamp();
        switch (name)
        {
            case "whole" or "stream" or "walk": total = Files(name); break;
            case "events": total = Events(); break;
            case "hash" or "hmac": total = Digest(data, name == "hmac"); break;
            case "buffer":
                for (int i = 0; i < 1000; ++i)
                {
                    var bytes = Encoding.UTF8.GetBytes(text);
                    if (bytes.Length != data.Length || bytes[i] != data[i]) throw new InvalidDataException();
                    total += bytes.Length;
                }
                break;
            case "gzip":
                for (int i = 0; i < 1000; ++i)
                {
                    byte[] bytes = Gzip.Encode(data);
                    if (bytes[0] != 31 || bytes[1] != 139) throw new InvalidDataException();
                    total += bytes.Length;
                }
                break;
            case "url" or "path":
                for (int i = 0; i < 50000; ++i)
                {
                    if (name == "path")
                    {
                        var path = Path.GetFullPath("/srv/site/../public//assets/./style.css");
                        if (path != "/srv/public/assets/style.css") throw new InvalidDataException();
                        total += Encoding.UTF8.GetByteCount(path);
                    }
                    else
                    {
                        var url = new Uri("https://example.org/docs/../guide/start?section=1#top");
                        if (url.Host != "example.org" || url.AbsolutePath != "/guide/start") throw new InvalidDataException();
                        total += Encoding.UTF8.GetByteCount(url.AbsolutePath);
                    }
                }
                break;
            default: throw new ArgumentException(name);
        }
        return ((long)Stopwatch.GetElapsedTime(start).TotalNanoseconds, total);
    }
}
