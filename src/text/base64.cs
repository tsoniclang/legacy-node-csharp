namespace tsonic.node_csharp;
using System;
using System.Buffers.Text;

public static class text_base64
{
    public static string encodeBytes(ReadOnlySpan<byte> data, bool url)
    {
        return url ? Base64Url.EncodeToString(data) : Convert.ToBase64String(data);
    }
    public static byte[]? decodeText(string text, bool url)
    {
        if (url)
        {
            if (text.AsSpan().ContainsAnyExcept(UrlAlphabet) || !Base64Url.IsValid(text)) return null;
            return Base64Url.DecodeFromChars(text);
        }
        if (Base64.IsValid(text, out int size))
        {
            var result = GC.AllocateUninitializedArray<byte>(size);
            if (Convert.TryFromBase64Chars(text, result, out int written) && written == size) return result;
        }
        return Forgiving(text);
    }

    private static readonly System.Buffers.SearchValues<char> UrlAlphabet =
        System.Buffers.SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_");

    // Ordinary base64 also accepts missing padding, form feed and ignored low bits.
    private static byte[]? Forgiving(string text)
    {
        var output = new byte[(int)((long)text.Length * 3 / 4)];
        int used = 0;
        int bits = 0, pending = 0, padding = 0;
        foreach (char c in text)
        {
            if (c is '\t' or '\n' or '\f' or '\r' or ' ') continue;
            if (c == '=' && padding < 2) { padding++; continue; }
            int n = c switch
            {
                >= 'A' and <= 'Z' => c - 'A',
                >= 'a' and <= 'z' => c - 'a' + 26,
                >= '0' and <= '9' => c - '0' + 52,
                '+' => 62,
                '/' => 63,
                _ => -1
            };
            if (n < 0 || padding != 0) return null;
            pending = (pending << 6) | n;
            bits += 6;
            if (bits >= 8)
            {
                bits -= 8;
                output[used++] = (byte)(pending >> bits);
                pending &= (1 << bits) - 1;
            }
        }
        if (bits == 6 || (padding != 0 && bits != padding * 2)) return null;
        Array.Resize(ref output, used);
        return output;
    }
}
