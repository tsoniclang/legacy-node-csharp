namespace tsonic.node_csharp;
using System;
using System.IO;
using System.Runtime.InteropServices;

public static partial class streams_compression
{
    [StructLayout(LayoutKind.Sequential)]
    private struct ZStream
    {
        public IntPtr NextIn;
        public uint AvailIn;
        public nuint TotalIn;
        public IntPtr NextOut;
        public uint AvailOut;
        public nuint TotalOut;
        public IntPtr Message, State, Alloc, Free, Opaque;
        public int DataType;
        public nuint Adler, Reserved;
    }
    private static partial class Linux
    {
        [LibraryImport("libz.so.1", EntryPoint = "crc32")] internal static partial nuint Crc(nuint value, ReadOnlySpan<byte> data, uint size);
        [LibraryImport("libz.so.1", EntryPoint = "zlibVersion")] internal static partial IntPtr Version();
        [LibraryImport("libz.so.1", EntryPoint = "inflateInit2_")] internal unsafe static partial int InflateInit(ZStream* s, int window, IntPtr version, int size);
        [LibraryImport("libz.so.1", EntryPoint = "deflateInit2_")] internal unsafe static partial int DeflateInit(ZStream* s, int level, int method, int window, int memory, int strategy, IntPtr version, int size);
        [LibraryImport("libz.so.1", EntryPoint = "inflate")] internal unsafe static partial int Inflate(ZStream* s, int flush);
        [LibraryImport("libz.so.1", EntryPoint = "deflate")] internal unsafe static partial int Deflate(ZStream* s, int flush);
        [LibraryImport("libz.so.1", EntryPoint = "inflateSetDictionary")] internal unsafe static partial int InflateDictionary(ZStream* s, byte* data, uint length);
        [LibraryImport("libz.so.1", EntryPoint = "deflateSetDictionary")] internal unsafe static partial int DeflateDictionary(ZStream* s, byte* data, uint length);
        [LibraryImport("libz.so.1", EntryPoint = "inflateReset")] internal unsafe static partial int Reset(ZStream* s);
        [LibraryImport("libz.so.1", EntryPoint = "inflateEnd")] internal unsafe static partial int InflateEnd(ZStream* s);
        [LibraryImport("libz.so.1", EntryPoint = "deflateEnd")] internal unsafe static partial int DeflateEnd(ZStream* s);
    }
    private static partial class Mac
    {
        [LibraryImport("libz.1.dylib", EntryPoint = "crc32")] internal static partial nuint Crc(nuint value, ReadOnlySpan<byte> data, uint size);
        [LibraryImport("libz.1.dylib", EntryPoint = "zlibVersion")] internal static partial IntPtr Version();
        [LibraryImport("libz.1.dylib", EntryPoint = "inflateInit2_")] internal unsafe static partial int InflateInit(ZStream* s, int window, IntPtr version, int size);
        [LibraryImport("libz.1.dylib", EntryPoint = "deflateInit2_")] internal unsafe static partial int DeflateInit(ZStream* s, int level, int method, int window, int memory, int strategy, IntPtr version, int size);
        [LibraryImport("libz.1.dylib", EntryPoint = "inflate")] internal unsafe static partial int Inflate(ZStream* s, int flush);
        [LibraryImport("libz.1.dylib", EntryPoint = "deflate")] internal unsafe static partial int Deflate(ZStream* s, int flush);
        [LibraryImport("libz.1.dylib", EntryPoint = "inflateSetDictionary")] internal unsafe static partial int InflateDictionary(ZStream* s, byte* data, uint length);
        [LibraryImport("libz.1.dylib", EntryPoint = "deflateSetDictionary")] internal unsafe static partial int DeflateDictionary(ZStream* s, byte* data, uint length);
        [LibraryImport("libz.1.dylib", EntryPoint = "inflateReset")] internal unsafe static partial int Reset(ZStream* s);
        [LibraryImport("libz.1.dylib", EntryPoint = "inflateEnd")] internal unsafe static partial int InflateEnd(ZStream* s);
        [LibraryImport("libz.1.dylib", EntryPoint = "deflateEnd")] internal unsafe static partial int DeflateEnd(ZStream* s);
    }
    private static class Zlib
    {
        private static bool Darwin => OperatingSystem.IsMacOS();
        private static nint Version() => Darwin ? Mac.Version() : Linux.Version();
        internal unsafe static int Dictionary(ZStream* s, byte* data, uint length, bool decode) =>
            decode ? (Darwin ? Mac.InflateDictionary(s, data, length) : Linux.InflateDictionary(s, data, length))
                   : (Darwin ? Mac.DeflateDictionary(s, data, length) : Linux.DeflateDictionary(s, data, length));
        internal unsafe static int Reset(ZStream* s) => Darwin ? Mac.Reset(s) : Linux.Reset(s);
        internal unsafe static int Inflate(ZStream* s, int mode) => Darwin ? Mac.Inflate(s, mode) : Linux.Inflate(s, mode);
        internal unsafe static int Deflate(ZStream* s, int mode) => Darwin ? Mac.Deflate(s, mode) : Linux.Deflate(s, mode);
        internal unsafe static int InflateEnd(ZStream* s) => Darwin ? Mac.InflateEnd(s) : Linux.InflateEnd(s);
        internal unsafe static int DeflateEnd(ZStream* s) => Darwin ? Mac.DeflateEnd(s) : Linux.DeflateEnd(s);
        internal unsafe static int InflateInit(ZStream* s, int window) =>
            Darwin ? Mac.InflateInit(s, window, Version(), sizeof(ZStream))
                   : Linux.InflateInit(s, window, Version(), sizeof(ZStream));

        internal unsafe static int DeflateInit(ZStream* s, int window, DeflateSettings options) =>
            Darwin ? Mac.DeflateInit(s, options.Level, 8, window, options.Memory, options.Strategy, Version(), sizeof(ZStream))
                   : Linux.DeflateInit(s, options.Level, 8, window, options.Memory, options.Strategy, Version(), sizeof(ZStream));
    }

    internal readonly record struct DeflateSettings(int Level, int Memory, int Strategy);
    internal readonly record struct CodecOptions(int Window, DeflateSettings Deflate, int Flush, int Finish, int Chunk);

    public sealed class NativeCodec : IDisposable
    {
        // zlib retains this address across calls. Pin both windows until the step ends.
        private unsafe ZStream* stream;
        private readonly bool decode, strict;
        private bool members, detect;
        private readonly CodecInput input = new();
        private readonly int chunk;
        private byte[]? block;
        private readonly byte[]? dictionary;
        private readonly int flushMode, finishMode;
        private bool boundary, padding, disposed = true;
        internal NativeCodec(int window, bool decode, bool members)
            : this(new CodecOptions(window, new(-1, 8, 0), 0, 4, 65536), decode, members, null, true) { }

        internal NativeCodec(CodecOptions options, bool decode, bool members, byte[]? dictionary, bool strict = false)
        {
            var (window, deflate, flush, finish, chunk) = options;
            var (level, memory, strategy) = deflate;
            if (chunk <= 0 || level < -1 || level > 9 || memory < 1 || memory > 9 || strategy < 0 || strategy > 4 || flush < 0 || flush > 5 || finish < 0 || finish > 5)
                throw new ArgumentOutOfRangeException(nameof(chunk));
            this.strict = strict; this.chunk = chunk; this.dictionary = dictionary; flushMode = flush; finishMode = finish;
            if (members && (!decode || window < 16 || window > 31)) throw new ArgumentException("Multiple members require a gzip decoder");
            this.decode = decode; this.members = members; detect = decode && window >= 32 && window <= 47;
            // zlib records the address of this structure between calls.
            unsafe { stream = (ZStream*)NativeMemory.AllocZeroed((nuint)sizeof(ZStream)); }
            try
            {
                unsafe
                {
                    int status = decode ? Zlib.InflateInit(stream, window)
                                        : Zlib.DeflateInit(stream, window, deflate);
                    if (status != 0) throw new InvalidDataException($"Z_STREAM_ERROR: zlib initialization failed: {status}");
                }
                disposed = false;
                if (dictionary is { Length: > 0 } && ((!decode && window <= 15) || (decode && window < 0))) SetDictionary();
            }
            catch
            {
                if (!disposed) { unsafe { if (decode) Zlib.InflateEnd(stream); else Zlib.DeflateEnd(stream); } }
                disposed = true;
                unsafe
                {
                    NativeMemory.Free(stream);
                    stream = null;
                }
                throw;
            }
        }

        private void SetDictionary()
        {
            if (dictionary is null) throw new InvalidDataException("Z_NEED_DICT: Missing dictionary");
            unsafe
            {
                // A missing dictionary has distinct semantics from an input range.
                fixed (byte* p = dictionary)
                    if (Zlib.Dictionary(stream, p, (uint)dictionary.Length, decode) != 0)
                        throw new InvalidDataException("Z_NEED_DICT: Bad dictionary");
            }
        }
        ~NativeCodec() { Dispose(); }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            unsafe
            {
                if (decode) Zlib.InflateEnd(stream);
                else Zlib.DeflateEnd(stream);
                NativeMemory.Free(stream); stream = null;
            }
            GC.SuppressFinalize(this);
        }
        internal void Put(byte[] data, bool final)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            Detect(data);
            if (!padding && (strict || !input.Ended)) input.Begin(data, final);
        }
        private void Detect(ReadOnlySpan<byte> data)
        {
            if (detect && data.Length != 0) { members = data[0] == 31; detect = false; }
        }

        // A complete call borrows the same input span for every block.
        // Only an incremental write needs to retain a managed input array.
        internal void BeginFinal(ReadOnlySpan<byte> data)
        {
            Detect(data);
            input.Begin([], true);
        }
        internal bool Pending => input.Pending;
        internal int ReadBlock(ReadOnlySpan<byte> data, Span<byte> output)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (input.Failure is not null) throw new InvalidDataException(input.Failure);
            if (!input.Pending) return 0;
            try { return Pull(data, output); }
            catch (Exception error) { input.Fail(error.Message); throw; }
            finally { GC.KeepAlive(this); }
        }
        internal byte[]? Next()
        {
            block ??= GC.AllocateUninitializedArray<byte>(chunk);
            int count = ReadBlock(input.Data, block);
            return count == 0 ? null : block.AsSpan(0, count).ToArray();
        }
        private int Pull(ReadOnlySpan<byte> data, Span<byte> output)
        {
            if (boundary && data.Length == 0) { input.Consumed(true); return 0; }
            while (true)
            {
                if (boundary)
                {
                    if (data[input.Offset] == 0) { padding = true; input.Consumed(true); return 0; }
                    unsafe
                    {
                        int reset = Zlib.Reset(stream);
                        if (reset != 0) throw new InvalidDataException("Z_STREAM_ERROR: Cannot reset gzip inflater");
                    }
                    boundary = false;
                }
                int before = data.Length - input.Offset;
                int status;
                int mode = input.Final ? finishMode : flushMode;
                unsafe
                {
                    fixed (byte* source = data, target = output)
                    {
                        stream->NextIn = before == 0 ? IntPtr.Zero : (IntPtr)(source + input.Offset);
                        stream->AvailIn = (uint)before;
                        stream->NextOut = (IntPtr)target; stream->AvailOut = (uint)output.Length;
                        status = decode ? Zlib.Inflate(stream, mode) : Zlib.Deflate(stream, mode);
                        input.Offset += before - (int)stream->AvailIn;
                        stream->NextIn = IntPtr.Zero; stream->NextOut = IntPtr.Zero;
                    }
                    int count = output.Length - (int)stream->AvailOut;
                    int consumed = before - (int)stream->AvailIn;
                    if (status == 1)
                    {
                        if (stream->AvailIn != 0 && !members && strict) throw new InvalidDataException("Unexpected bytes after compressed data");
                        boundary = members;
                        if (!boundary || stream->AvailIn == 0) input.Consumed(!boundary || input.Final);
                    }
                    else if (status == 2) { SetDictionary(); continue; }
                    else if (status != 0 && status != -5) throw new InvalidDataException(strict ? $"Invalid compressed data: {status}" : status switch
                    {
                        -3 => "Z_DATA_ERROR: invalid compressed data",
                        -4 => "Z_MEM_ERROR: insufficient memory",
                        _ => "Z_STREAM_ERROR: invalid stream state"
                    });
                    else if (stream->AvailIn == 0 && mode != 4 && count < output.Length) input.Consumed(input.Final);
                    else if (consumed == 0 && count == 0) throw new InvalidDataException(strict ? "Incomplete compressed data" : "Z_BUF_ERROR: unexpected end of file");
                    if (count != 0) return count;
                }
                if (!input.Pending) return 0;
            }
        }
    }

    public static uint crc32(ReadOnlySpan<byte> data, uint value)
    {
        if (data.IsEmpty) return value;
        return (uint)(OperatingSystem.IsMacOS() ? Mac.Crc(value, data, (uint)data.Length) : Linux.Crc(value, data, (uint)data.Length));
    }

    public static NativeCodec nativeCodec(int window, bool decompress, bool members) => new(window, decompress, members);
    public static void nativePut(NativeCodec codec, byte[] data, bool finish) => codec.Put(data, finish);
    public static byte[]? nativeNext(NativeCodec codec) => codec.Next();
}
