namespace tsonic.node_csharp;
using System;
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
            if (options.Method is "brotliCompress" or "brotliDecompress" or "zstdCompress" or "zstdDecompress")
            {
                filter = new CompressionFilter(options);
                return;
            }
            bool read = options.Method is "inflate" or "inflateRaw" or "gunzip" or "unzip";
            int bits = read && options.Method != "inflateRaw" && options.Window.GetValueOrDefault() == 0 ? 0 : Range(options.Window ?? 15, options.Method == "gzip" ? 9 : 8, 15);
            bits = options.Method switch
            {
                "deflateRaw" => -Math.Max(bits, 9), "inflateRaw" => -bits,
                "gzip" or "gunzip" => bits + 16, "unzip" => bits + 32,
                "deflate" or "inflate" => bits,
                _ => throw new ArgumentException("ERR_INVALID_ARG_VALUE: The compression method is not supported")
            };
            codec = new streams_compression.NativeCodec(bits, read, options.Method == "gunzip",
                Range(options.Level ?? -1, -1, 9), Range(options.Memory ?? 8, 1, 9), Range(options.Strategy ?? 0, 0, 4), Range(options.Flush ?? 0, 0, 5),
                Range(options.Finish ?? 4, 0, 5), options.Chunk, supplied ? dictionary : null);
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
        return Whole(options, data.ToArray(), supplied, dictionary.ToArray());
    }
    private static byte[] Whole(Options options, byte[] data, bool supplied, byte[] dictionary)
    {
        using var state = new NativeCodec(options, supplied, dictionary);
        using var output = new MemoryStream();
        state.Advance(data, true);
        while (state.take() is byte[] block)
        {
            if (block.LongLength > options.Maximum - output.Length) throw new IOException("ERR_BUFFER_TOO_LARGE: The buffer exceeds maxOutputLength");
            output.Write(block);
            state.Advance(null, true);
        }
        return output.Length == output.Capacity ? output.GetBuffer() : output.ToArray();
    }
    public static Task<byte[]> task(Options options, byte[] data, bool supplied, byte[] dictionary) =>
        Task.Run(() => { using (options) return Whole(options, data, supplied, dictionary); });
    public static async Task<NativeCodec> step(NativeCodec state, byte[]? data, bool final)
    {
        try { await Task.Run(() => state.Advance(data, final)); return state; }
        catch { state.Dispose(); throw; }
    }
    public static uint crc32Native(ReadOnlySpan<byte> data, uint value) => streams_compression.crc32(data, value);
}
