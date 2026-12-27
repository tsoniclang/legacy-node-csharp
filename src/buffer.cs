namespace tsonic.node_csharp;
using System;
using System.Text;
using System.Text.Unicode;

public static class @buffer
{
    public static ulong maxLengthNative() => (ulong)Array.MaxLength;
    public static uint stringMaxLengthNative() => 0x3fffffdf;

    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);
    private static readonly Encoding StrictUtf16 = new UnicodeEncoding(false, false, true);
    private static readonly Encoding SourceAscii = Encoding.GetEncoding(20127,
        EncoderFallback.ReplacementFallback, new DecoderReplacementFallback("\uFFFD"));

    private static string Name(string label) => label.ToLowerInvariant() switch
    {
        "utf-8" => "utf8",
        "ucs2" or "ucs-2" or "utf-16le" => "utf16le",
        "binary" => "latin1",
        var n => n
    };

    public static bool isAsciiBytes(ReadOnlySpan<byte> bytes) => Ascii.IsValid(bytes);
    public static bool isUtf8Bytes(ReadOnlySpan<byte> bytes) => Utf8.IsValid(bytes);

    private static int Count(string text)
    {
        if (Ascii.IsValid(text)) return text.Length;
        int count = 0;
        foreach (var _ in text.EnumerateRunes()) count++;
        return count;
    }

    public static uint byteLengthText(string text, string encoding)
    {
        switch (Name(encoding))
        {
            case "utf16le": return (uint)text.Length * 2;
            case "ascii": case "latin1": return (uint)Count(text);
            case "hex": return (uint)Encoding.UTF8.GetByteCount(text) / 2;
            case "base64": case "base64url":
                int padding = text.EndsWith("==", StringComparison.Ordinal) ? 2 : text.EndsWith('=') ? 1 : 0;
                return (uint)((Encoding.UTF8.GetByteCount(text) - padding) * 3L / 4);
            default: return (uint)Encoding.UTF8.GetByteCount(text);
        }
    }

    // Buffer accepts mixed alphabets, skips invalid characters and stops at the first pad.
    private static byte[] Base64(string text)
    {
        if (System.Buffers.Text.Base64.IsValid(text)) return Convert.FromBase64String(text);
        if (System.Buffers.Text.Base64Url.IsValid(text) && !text.Contains('='))
            return System.Buffers.Text.Base64Url.DecodeFromChars(text);
        byte[] result = new byte[(int)(text.Length * 3L / 4)];
        int bits = 0, pending = 0, written = 0;
        foreach (char c in text)
        {
            if (c == '=') break;
            int n = c switch
            {
                >= 'A' and <= 'Z' => c - 'A',
                >= 'a' and <= 'z' => c - 'a' + 26,
                >= '0' and <= '9' => c - '0' + 52,
                '+' or '-' => 62,
                '/' or '_' => 63,
                _ => -1
            };
            if (n < 0) continue;
            pending = pending << 6 | n;
            bits += 6;
            if (bits < 8) continue;
            bits -= 8;
            result[written++] = (byte)(pending >> bits);
            pending &= (1 << bits) - 1;
        }
        Array.Resize(ref result, written);
        return result;
    }

    private static byte[] Narrow(string text, int limit)
    {
        if (Ascii.IsValid(text)) return Encoding.ASCII.GetBytes(text);
        byte[] result = new byte[Count(text)];
        int i = 0;
        foreach (var rune in text.EnumerateRunes())
            result[i++] = rune.Value <= limit ? unchecked((byte)rune.Value) : (byte)'?';
        return result;
    }

    public static byte[] encodeText(string text, string encoding)
    {
        switch (Name(encoding))
        {
            case "ascii": case "latin1": return Narrow(text, int.MaxValue);
            case "utf16le": return Encoding.Unicode.GetBytes(text);
            case "hex":
                byte[] bytes = new byte[text.Length / 2];
                Convert.FromHexString(text, bytes, out _, out int written);
                Array.Resize(ref bytes, written);
                return bytes;
            case "base64": case "base64url": return Base64(text);
            default: return Encoding.UTF8.GetBytes(text);
        }
    }

    private static bool Valid(string s) => s is "utf8" or "utf16le" or "ascii" or "latin1";

    public static byte[] transcodeBytes(ReadOnlySpan<byte> data, string source, string destination)
    {
        if (data.IsEmpty) return [];
        string from = Name(source), to = Name(destination);
        if (!Valid(from) || !Valid(to)) throw new ArgumentException("U_ILLEGAL_ARGUMENT_ERROR: unsupported transcoding");
        if (from == "utf16le" && to != "utf16le")
        {
            if (data.Length == 1 && to == "utf8")
                throw new ArgumentException("U_INVALID_CHAR_FOUND: incomplete UTF-16LE source");
            data = data[..(data.Length & ~1)];
        }
        var decoder = from switch
        {
            "utf8" => to == "utf16le" ? StrictUtf8 : Encoding.UTF8,
            "utf16le" => to == "utf8" ? StrictUtf16 : Encoding.Unicode,
            "ascii" when to != "utf16le" => SourceAscii,
            _ => Encoding.Latin1
        };
        try
        {
            var text = decoder.GetString(data);
            return to switch
            {
                "ascii" => Narrow(text, 127),
                "latin1" => Narrow(text, 255),
                _ => encodeText(text, to)
            };
        }
        catch (DecoderFallbackException)
        {
            string name = from == "utf8" ? "UTF-8" : "UTF-16LE";
            throw new ArgumentException($"U_INVALID_CHAR_FOUND: invalid {name} source");
        }
    }
}
