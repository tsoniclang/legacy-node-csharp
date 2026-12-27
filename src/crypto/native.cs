namespace tsonic.node_csharp;
using System;
using System.Text;
using static crypto_state;

public static partial class crypto_native
{
    private static byte[] DecodeInput(string text, string encoding)
    {
        if (encoding == "hex" && (Encoding.UTF8.GetByteCount(text) & 1) != 0)
            throw new ArgumentException("ERR_INVALID_ARG_VALUE: Odd number of hexadecimal digits");
        return buffer.encodeText(text, encoding);
    }

    public static CipherHandle cipher(string name, ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => new(name, key, iv);
    public static byte[] cipherUpdateDataNative(CipherHandle h, ReadOnlySpan<byte> data) => h.Update(data);
    public static byte[] cipherUpdateTextNative(CipherHandle h, string data) => h.Update(Encoding.UTF8.GetBytes(data));
    public static byte[] cipherUpdateTextEncodingNative(CipherHandle h, string data, string encoding) => h.Update(DecodeInput(data, encoding));
    public static byte[] cipherFinalNative(CipherHandle h) => h.Finish();
    public static string cipherFinalTextNative(CipherHandle h, string encoding) => EncodeDigest(h.Finish(), encoding);
    public static void cipherSetAADNative(CipherHandle h, ReadOnlySpan<byte> bytes) => h.Aad(bytes);
    public static byte[] cipherGetAuthTagNative(CipherHandle h) => h.GetTag();
    public static void cipherSetAutoPaddingNative(CipherHandle h, bool enabled) => h.Padding(enabled);

    public static DecipherHandle decipher(string name, ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => new(name, key, iv);
    public static byte[] decipherUpdateDataNative(DecipherHandle h, ReadOnlySpan<byte> data) => h.Update(data);
    public static byte[] decipherUpdateTextNative(DecipherHandle h, string data) => h.Update(Encoding.UTF8.GetBytes(data));
    public static byte[] decipherUpdateTextEncodingNative(DecipherHandle h, string data, string encoding) => h.Update(DecodeInput(data, encoding));
    public static byte[] decipherFinalNative(DecipherHandle h) => h.Finish();
    public static string decipherFinalTextNative(DecipherHandle h, string encoding) => EncodeDigest(h.Finish(), encoding);
    public static void decipherSetAADNative(DecipherHandle h, ReadOnlySpan<byte> bytes) => h.Aad(bytes);
    public static void decipherSetAuthTagNative(DecipherHandle h, ReadOnlySpan<byte> bytes) => h.SetTag(bytes);
    public static void decipherSetAutoPaddingNative(DecipherHandle h, bool enabled) => h.Padding(enabled);
}
