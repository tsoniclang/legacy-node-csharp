namespace tsonic.node_csharp;
using System;
using System.Buffers;
using System.IO;
using System.Threading.Tasks;

public static class zlib_native
{
    public sealed class Options : IDisposable
    {
        public void Dispose() { }
        internal readonly string Method;
        internal readonly int Chunk;
        internal readonly long Maximum;
        internal int? Level, Strategy, Window, Memory, Quality, Mode, Finish, Flush;
        public Options(string method, uint? chunk, long? maximum)
        {
            Method = method;
            if (chunk is 0 or > int.MaxValue) throw new ArgumentException("ERR_OUT_OF_RANGE: Invalid chunk size");
            Chunk = (int)(chunk ?? 16384);
            Maximum = Math.Clamp(maximum ?? uint.MaxValue, 0, uint.MaxValue);
        }
        public void tune(int? level, int? strategy, int? window, int? memory)
        { Level = level; Strategy = strategy; Window = window; Memory = memory; }
        public void framing(int? quality, int? mode, int? finish, int? flush)
        { Quality = quality; Mode = mode; Finish = finish; Flush = flush; }
    }
    public sealed class NativeCodec : IDisposable
    {
        private readonly streams_compression.NativeCodec? codec;
        private readonly CompressionFilter? filter;
        private static int Range(int value, int min, int max)
        {
            if (value < min || value > max)
                throw new ArgumentException($"ERR_OUT_OF_RANGE: Expected a number between {min} and {max}");
            return value;
        }
        private byte[]? output;
        public NativeCodec(Options options, bool supplied, byte[] dictionary)
        {
            codec = Open(options, supplied ? dictionary : null);
            if (codec is null) filter = new CompressionFilter(options);
        }
        internal static streams_compression.NativeCodec? Open(Options options, byte[]? dictionary)
        {
            if (options.Method is "brotliCompress" or "brotliDecompress" or "zstdCompress" or "zstdDecompress")
                return null;
            bool read = options.Method is "inflate" or "inflateRaw" or "gunzip" or "unzip";
            int bits = read && options.Method != "inflateRaw" && options.Window.GetValueOrDefault() == 0 ? 0 : Range(options.Window ?? 15, options.Method == "gzip" ? 9 : 8, 15);
            bits = options.Method switch
            {
                "deflateRaw" => -Math.Max(bits, 9), "inflateRaw" => -bits,
                "gzip" or "gunzip" => bits + 16, "unzip" => bits + 32,
                "deflate" or "inflate" => bits,
                _ => throw new ArgumentException("ERR_INVALID_ARG_VALUE: The compression method is not supported")
            };
            var deflate = new streams_compression.DeflateSettings(
                Range(options.Level ?? -1, -1, 9), Range(options.Memory ?? 8, 1, 9), Range(options.Strategy ?? 0, 0, 4));
            var settings = new streams_compression.CodecOptions(bits, deflate,
                Range(options.Flush ?? 0, 0, 5), Range(options.Finish ?? 4, 0, 5), options.Chunk);
            return new streams_compression.NativeCodec(settings, read, options.Method == "gunzip", dictionary);
        }
        internal void Advance(byte[]? data, bool final)
        {
            if (codec is not null)
            {
                if (data is not null) streams_compression.nativePut(codec, data, final);
                output = streams_compression.nativeNext(codec);
            }
            else
            {
                if (data is not null) filter!.Put(data, final);
                output = filter!.Next();
            }
        }
        public byte[]? take() { var value = output; output = null; return value; }
        public void Dispose() { codec?.Dispose(); filter?.Dispose(); }
    }
    public static byte[] sync(Options options, ReadOnlySpan<byte> data, bool supplied, ReadOnlySpan<byte> dictionary)
    {
        return Whole(options, data, supplied ? dictionary.ToArray() : null);
    }
    private static byte[] Whole(Options options, ReadOnlySpan<byte> data, byte[]? dictionary)
    {
        using var codec = NativeCodec.Open(options, dictionary);
        using var filter = codec is null ? new CompressionFilter(options) : null;
        if (codec != null) codec.BeginFinal(data);
        else filter!.BeginFinal();
        byte[] rented = ArrayPool<byte>.Shared.Rent(options.Chunk);
        try
        {
            var block = rented.AsSpan(0, options.Chunk);
            ArrayBufferWriter<byte>? output = null;
            while (true)
            {
                int count = codec != null ? codec.ReadBlock(data, block) : filter!.ReadBlock(data, block);
                if (count > options.Maximum - (output?.WrittenCount ?? 0))
                    throw new IOException("ERR_BUFFER_TOO_LARGE: The buffer exceeds maxOutputLength");
                bool more = codec?.Pending ?? filter!.Pending;
                if (output is null && !more) return block[..count].ToArray();
                output ??= new();
                output.Write(block[..count]);
                if (!more) return output.WrittenSpan.ToArray();
            }
        }
        finally { ArrayPool<byte>.Shared.Return(rented, clearArray: true); }
    }
    public static Task<byte[]> task(Options options, byte[] data, bool supplied, byte[] dictionary) =>
        Task.Run(() => { using (options) return Whole(options, data, supplied ? dictionary : null); });
    public static async Task<NativeCodec> step(NativeCodec state, byte[]? data, bool final)
    {
        try { await Task.Run(() => state.Advance(data, final)); return state; }
        catch { state.Dispose(); throw; }
    }
    public static uint crc32Native(ReadOnlySpan<byte> data, uint value) => streams_compression.crc32(data, value);
}
