namespace tsonic.node_csharp;
using System;

public static class text_join
{
    public static byte[] joinBytes(ReadOnlySpan<byte[]> parts)
    {
        int size = 0;
        foreach (var bytes in parts)
        {
            if (bytes.Length > Array.MaxLength - size)
                throw new ArgumentException("ERR_OUT_OF_RANGE: The buffer is too large");
            size += bytes.Length;
        }
        byte[] output = GC.AllocateUninitializedArray<byte>(size);
        int offset = 0;
        foreach (var bytes in parts)
        {
            bytes.AsSpan().CopyTo(output.AsSpan(offset));
            offset += bytes.Length;
        }
        return output;
    }
}
