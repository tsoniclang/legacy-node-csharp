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
        byte[] dict = data[..64];
        foreach (string kind in new[] { "", "Raw" })
            if (!Run("inflate" + kind, Run("deflate" + kind, data, dict), dict).AsSpan().SequenceEqual(data))
                throw new Exception("dictionary");
        if (Z.crc32Native("123456789"u8, 0) != 0xcbf43926) throw new Exception("crc");
        try { Z.sync(new Z.Options("gunzip", 64, 127), Run("gzip", data), false, []); throw new Exception("maxOutputLength"); }
        catch (IOException e) when (e.Message.StartsWith("ERR_BUFFER_TOO_LARGE", StringComparison.Ordinal)) { }
    }
}
