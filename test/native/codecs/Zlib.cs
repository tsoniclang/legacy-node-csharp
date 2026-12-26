namespace tsonic.node_csharp;
using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Z = zlib_native;

internal static class ZlibProbe
{
    private static byte[] Run(string method, byte[] bytes, byte[]? dictionary = null)
        => Z.sync(new Z.Options(method, 64, null), bytes, dictionary != null, dictionary ?? []);

    private static async Task<byte[]> Stream(string method, byte[] data)
    {
        using var codec = new Z.NativeCodec(new Z.Options(method, 64, null), false, []);
        using var output = new MemoryStream();
        for (int offset = 0; offset <= data.Length; )
        {
            int count = Math.Min(57, data.Length - offset);
            bool final = count == 0;
            var state = await Z.step(codec, data.AsSpan(offset, count).ToArray(), final);
            while (state.take() is { } block)
            {
                output.Write(block);
                state = await Z.step(state, null, final);
            }
            if (final) break;
            offset += count;
        }
        return output.ToArray();
    }

    public static async Task Main()
    {
        byte[] data = new byte[513];
        new Random(37).NextBytes(data);
        foreach (var (encode, decode) in new[] { ("deflate","inflate"), ("deflateRaw","inflateRaw"),
            ("gzip","gunzip"), ("brotliCompress","brotliDecompress"), ("zstdCompress","zstdDecompress") })
        {
            byte[] bytes = Run(encode, data);
            if (!Run(decode, bytes).AsSpan().SequenceEqual(data)) throw new Exception("round trip " + encode);
            var asyncBytes = await Z.task(new Z.Options(encode, 64, null), data, false, []);
            if (!asyncBytes.AsSpan().SequenceEqual(bytes)) throw new Exception("task " + encode);
            var exact = new Z.Options(decode, 64, data.Length);
            if (!Z.sync(exact, bytes, false, []).AsSpan().SequenceEqual(data)) throw new Exception("limit " + decode);
            try
            {
                Z.sync(new Z.Options(decode, 64, data.Length - 1), bytes, false, []);
                throw new Exception("accepted excess " + decode);
            }
            catch (IOException e) when (e.Message.StartsWith("ERR_BUFFER_TOO_LARGE", StringComparison.Ordinal)) { }
            byte[] compressed = await Stream(encode, data);
            byte[] result = await Stream(decode, compressed);
            if (!result.AsSpan().SequenceEqual(data)) throw new Exception("stream " + encode);
            if (Run(decode, Run(encode, [])).Length != 0) throw new Exception("empty " + encode);
            try { Run(decode, bytes[..^1]); throw new Exception("truncated " + encode); }
            catch (InvalidDataException) { }
            if (encode is "zstdCompress" or "gzip")
            {
                if (!Run(decode, [..bytes, ..bytes]).AsSpan().SequenceEqual([..data, ..data])) throw new Exception("members " + decode);
                if ((await Stream(decode, [..bytes, ..bytes])).Length != 2 * data.Length) throw new Exception("stream members");
            }
        }
        CheckTrailing("brotli", data);
        CheckTrailing("zstd", data);
        byte[] dict = data[..64];
        foreach (string kind in new[] { "", "Raw" })
            if (!Run("inflate" + kind, Run("deflate" + kind, data, dict), dict).AsSpan().SequenceEqual(data))
                throw new Exception("dictionary");
        if (Z.crc32Native("123456789"u8, 0) != 0xcbf43926) throw new Exception("crc");
        try { Z.sync(new Z.Options("gunzip", 64, 127), Run("gzip", data), false, []); throw new Exception("maxOutputLength"); }
        catch (IOException e) when (e.Message.StartsWith("ERR_BUFFER_TOO_LARGE", StringComparison.Ordinal)) { }
    }

    private static void CheckTrailing(string name, byte[] data)
    {
        byte[] frame = Run(name + "Compress", data);
        string decoder = name + "Decompress";
        if (!Run(decoder, [..frame, .."junk"u8]).AsSpan().SequenceEqual(data)) throw new Exception("trailing " + name);
        for (int split = 0; split < 4; split++)
        {
            using var codec = new Z.NativeCodec(new Z.Options(decoder, 64, null), false, []);
            using var output = new MemoryStream();
            void Add(byte[] chunk)
            {
                Z.step(codec, chunk, false).GetAwaiter().GetResult();
                while (codec.take() is { } bytes) { output.Write(bytes); Z.step(codec, null, false).GetAwaiter().GetResult(); }
            }
            Add([..frame, ..frame.AsSpan(0, split)]);
            Add(frame[split..]);
            Add("junk"u8.ToArray());
            if (output.Length != data.Length * (name == "zstd" ? 2 : 1)) throw new Exception("split " + name);
        }
        if (name == "zstd" && Run(decoder, [..frame, 0x50, 0x2a, 0x4d, 0x18, 1, 0, 0, 0, 0xaa, ..frame]).Length != data.Length * 2)
            throw new Exception("skippable member");
    }
}
