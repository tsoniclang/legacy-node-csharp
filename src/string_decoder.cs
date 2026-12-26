namespace tsonic.node_csharp;
using System;
using System.Text;

public static class @string_decoder
{
    public sealed class NativeDecoder : IDisposable
    {
        private readonly string encoding;
        private byte[] pending = Array.Empty<byte>();
        public NativeDecoder(string encoding) { this.encoding = encoding; }
        public void Dispose() { pending = Array.Empty<byte>(); }

        public string read(ReadOnlySpan<byte> input, bool final)
        {
            if (pending.Length == 0) return Consume(input, final);
            // Six bytes can finish any pending UTF-8, UTF-16 or base64 group
            // and leave at most three new bytes for the next span.
            Span<byte> prefix = stackalloc byte[6];
            int carry = pending.Length;
            pending.CopyTo(prefix);
            if (input.Length <= prefix.Length - carry)
            {
                input.CopyTo(prefix[carry..]);
                return Consume(prefix[..(carry + input.Length)], final);
            }
            input[..(prefix.Length - carry)].CopyTo(prefix[carry..]);
            int end = Complete(prefix);
            string first = Decode(prefix[..end], encoding);
            return first + Consume(input[(end - carry)..], final);
        }

        private string Consume(ReadOnlySpan<byte> bytes, bool final)
        {
            int end = final ? bytes.Length : Complete(bytes);
            pending = bytes[end..].ToArray();
            return Decode(bytes[..end], encoding);
        }

        private int Complete(ReadOnlySpan<byte> bytes)
        {
            if (encoding is "base64" or "base64url") return bytes.Length / 3 * 3;
            if (encoding == "utf16le")
            {
                int end = bytes.Length / 2 * 2;
                if (end >= 2 && bytes[end - 1] is >= 0xd8 and <= 0xdb) end -= 2;
                return end;
            }
            if (encoding != "utf8") return bytes.Length;
            int start = Math.Max(0, bytes.Length - 3);
            for (int i = start; i < bytes.Length; i++)
            {
                if (Rune.DecodeFromUtf8(bytes[i..], out _, out _) == System.Buffers.OperationStatus.NeedMoreData)
                    return i;
            }
            return bytes.Length;
        }

        internal static string Decode(ReadOnlySpan<byte> bytes, string encoding)
        {
            switch (encoding)
            {
                case "hex": return Convert.ToHexStringLower(bytes);
                case "base64": return text_base64.encodeBytes(bytes, false);
                case "base64url": return text_base64.encodeBytes(bytes, true);
                case "latin1": return Encoding.Latin1.GetString(bytes);
                case "ascii":
                    char[] result = new char[bytes.Length];
                    for (int i = 0; i < bytes.Length; i++) result[i] = (char)(bytes[i] & 127);
                    return new string(result);
                case "utf16le": return Encoding.Unicode.GetString(bytes[..(bytes.Length & ~1)]);
                default: return Encoding.UTF8.GetString(bytes);
            }
        }
    }
}
