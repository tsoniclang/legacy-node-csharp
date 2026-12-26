using System;
using System.Buffers;
using System.IO;
using System.IO.Compression;

internal sealed class CompressionFilter : IDisposable
{
    private BrotliEncoder brotliEncoder;
    private BrotliDecoder brotliDecoder;
    private readonly ZstandardEncoder? zstdEncoder;
    private readonly ZstandardDecoder? zstdDecoder;
    private readonly bool decode, zstd;
    private readonly CodecInput input = new();
    private readonly byte[] block;
    private bool boundary, disposed;

    internal CompressionFilter(zlib_native.Options options)
    {
        decode = options.Method.EndsWith("Decompress", StringComparison.Ordinal);
        zstd = options.Method.StartsWith("zstd", StringComparison.Ordinal);
        block = new byte[options.Chunk];
        if (zstd)
        {
            if (decode) zstdDecoder = new ZstandardDecoder();
            else zstdEncoder = new ZstandardEncoder(options.Level is 0 or null
                ? ZstandardCompressionOptions.DefaultQuality
                : Math.Clamp(options.Level.Value, ZstandardCompressionOptions.MinQuality, ZstandardCompressionOptions.MaxQuality));
        }
        else if (!decode)
        {
            if (options.Mode is < 0 or > 2) throw new ArgumentException("ERR_OUT_OF_RANGE: Invalid Brotli mode");
            brotliEncoder = new BrotliEncoder(options.Quality ?? 11, options.Window ?? 22);
        }
    }

    internal void Put(byte[] data, bool final)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        input.Begin(data, final);
    }

    private OperationStatus Process(ReadOnlySpan<byte> source, out int read, out int written)
    {
        if (zstd)
            return decode
                ? zstdDecoder!.Decompress(source, block, out read, out written)
                : zstdEncoder!.Compress(source, block, out read, out written, input.Final);
        return decode
            ? brotliDecoder.Decompress(source, block, out read, out written)
            : brotliEncoder.Compress(source, block, out read, out written, input.Final);
    }

    internal byte[]? Next()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        while (input.Pending)
        {
            if (boundary)
            {
                if (input.Offset == input.Data.Length) { input.Consumed(input.Final); return null; }
                zstdDecoder!.Reset();
                boundary = false;
            }
            var status = Process(input.Data.AsSpan(input.Offset), out int read, out int written);
            input.Offset += read;
            if (status == OperationStatus.InvalidData)
                throw new InvalidDataException(zstd ? "ZSTD_error: invalid data" : "Invalid Brotli data");
            if (status == OperationStatus.Done)
            {
                boundary = zstd && decode;
                if (input.Offset == input.Data.Length) input.Consumed(input.Final || decode && !zstd);
                else if (!boundary) throw new InvalidDataException("Unexpected bytes after compressed data");
            }
            else if (status == OperationStatus.NeedMoreData)
            {
                if (input.Final) throw new InvalidDataException("Z_BUF_ERROR: unexpected end of file");
                input.Consumed(false);
            }
            if (written != 0) return block.AsSpan(0, written).ToArray();
            if (input.Pending && read == 0) throw new InvalidDataException("Codec made no progress");
        }
        return null;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (zstd)
        {
            if (decode) zstdDecoder!.Dispose();
            else zstdEncoder!.Dispose();
        }
        else if (decode) brotliDecoder.Dispose();
        else brotliEncoder.Dispose();
    }
}
