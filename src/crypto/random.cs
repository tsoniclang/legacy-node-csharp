namespace tsonic.node_csharp;
using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Threading.Tasks;

public static partial class crypto_native
{
    public static void randomFillSyncNative(Span<byte> buffer) => RandomNumberGenerator.Fill(buffer);
    public static Task<byte[]> randomFillNative(byte[] buffer) => Task.Run(() => { RandomNumberGenerator.Fill(buffer); return buffer; });
    public static byte[] randomList(uint count)
    {
        byte[] result = new byte[checked((int)count)];
        RandomNumberGenerator.Fill(result);
        return result;
    }
    public static string uuidText() => Guid.NewGuid().ToString("D");
    public static bool nodeTimingSafeEqual(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        if (a.Length != b.Length) throw new ArgumentException("ERR_CRYPTO_TIMING_SAFE_EQUAL_LENGTH: Input buffers must have the same byte length");
        return CryptographicOperations.FixedTimeEquals(a, b);
    }
    public static uint nodeRandomInt(uint minimum, uint maximum)
    {
        if (maximum <= minimum) throw new ArgumentOutOfRangeException(nameof(maximum));
        ulong range = (ulong)maximum - minimum;
        ulong ceiling = (1UL << 32) / range * range;
        Span<byte> bytes = stackalloc byte[4];
        uint random;
        do { RandomNumberGenerator.Fill(bytes); random = BinaryPrimitives.ReadUInt32LittleEndian(bytes); }
        while ((ulong)random >= ceiling);
        return minimum + (uint)((ulong)random % range);
    }
}
