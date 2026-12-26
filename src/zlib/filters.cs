namespace tsonic.node_csharp;
using System;
using System.Buffers;
using System.Buffers.Binary;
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
    private readonly int chunk;
    private byte[]? buffer;
    private bool boundary, disposed;
    private byte[] prefix = [];

    internal CompressionFilter(zlib_native.Options options)
    {
        decode = options.Method.EndsWith("Decompress", StringComparison.Ordinal);
        zstd = options.Method.StartsWith("zstd", StringComparison.Ordinal);
        chunk = options.Chunk;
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
        if (input.Ended) return;
        if (prefix.Length != 0)
        {
            data = [..prefix, ..data];
            prefix = [];
        }
        input.Begin(data, final);
    }

    private OperationStatus Process(ReadOnlySpan<byte> source, Span<byte> block, out int read, out int written)
    {
        if (zstd)
            return decode
                ? zstdDecoder!.Decompress(source, block, out read, out written)
                : zstdEncoder!.Compress(source, block, out read, out written, input.Final);
        return decode
            ? brotliDecoder.Decompress(source, block, out read, out written)
            : brotliEncoder.Compress(source, block, out read, out written, input.Final);
    }

    private bool BeginFrame(ReadOnlySpan<byte> remaining)
    {
        if (remaining.Length < 4)
        {
            if (!input.Final) prefix = remaining.ToArray();
            input.Consumed(input.Final);
            return false;
        }
        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(remaining);
        if (magic != 0xfd2fb528 && (magic & 0xfffffff0) != 0x184d2a50)
        {
            input.Consumed(true);
            return false;
        }
        zstdDecoder!.Reset();
        boundary = false;
        return true;
    }

    internal byte[]? Next()
    {
        buffer ??= GC.AllocateUninitializedArray<byte>(chunk);
        int count = ReadBlock(input.Data, buffer);
        return count == 0 ? null : buffer.AsSpan(0, count).ToArray();
    }

    internal void BeginFinal() => input.Begin([], true);
    internal bool Pending => input.Pending;
    internal int ReadBlock(ReadOnlySpan<byte> data, Span<byte> block)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        while (input.Pending)
        {
            if (boundary && !BeginFrame(data[input.Offset..])) return 0;
            var status = Process(data[input.Offset..], block, out int read, out int written);
            input.Offset += read;
            if (status == OperationStatus.InvalidData)
                throw new InvalidDataException(zstd ? "ZSTD_error: invalid data" : "Invalid Brotli data");
            if (status == OperationStatus.Done)
            {
                boundary = zstd && decode;
                if (decode && !zstd || input.Offset == data.Length) input.Consumed(input.Final || decode && !zstd);
                else if (!boundary) throw new InvalidDataException("Unexpected bytes after compressed data");
            }
            else if (status == OperationStatus.NeedMoreData)
            {
                if (input.Final) throw new InvalidDataException("Z_BUF_ERROR: unexpected end of file");
                input.Consumed(false);
            }
            if (written != 0) return written;
            if (input.Pending && read == 0) throw new InvalidDataException("Codec made no progress");
        }
        return 0;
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
