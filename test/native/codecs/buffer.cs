namespace tsonic.node_csharp;
using System;
public static class BufferProbe
{
    public static void Main()
    {
        if (!buffer.isUtf8Bytes(new byte[] { 0xf0, 0x9f, 0x98, 0x80 })) throw new Exception("valid UTF-8");
        if (buffer.isUtf8Bytes(new byte[] { 0xc0, 0x80 })) throw new Exception("invalid UTF-8");
        if (!buffer.encodeText(" AQ-ID== ", "base64").AsSpan().SequenceEqual(new byte[] { 1, 15, 136 })) throw new Exception("base64");
        if (!buffer.encodeText("aa00xz", "hex").AsSpan().SequenceEqual(new byte[] { 0xaa, 0 })) throw new Exception("hex");
        if (!buffer.transcodeBytes(new byte[] { 0xc3, 0xa9 }, "utf8", "utf16le").AsSpan().SequenceEqual(new byte[] { 0xe9, 0 })) throw new Exception("transcode");
        if (buffer.transcodeBytes([255], "ascii", "utf8") is not [239, 191, 189]) throw new Exception();
        if (buffer.transcodeBytes([255], "ascii", "utf16le") is not [255, 0]) throw new Exception();
        if (buffer.transcodeBytes([65, 0, 1], "utf16le", "latin1") is not [65]) throw new Exception();
        if (buffer.transcodeBytes([65, 0, 1], "utf16le", "utf16le") is not [65, 0, 253, 255]) throw new Exception();
        if (buffer.encodeText("ab1", "hex") is not [171]) throw new Exception();
        try { buffer.transcodeBytes([0, 216], "utf16le", "utf8"); throw new Exception(); }
        catch (ArgumentException e) when (e.Message.StartsWith("U_INVALID_CHAR_FOUND")) {}
    }
}
