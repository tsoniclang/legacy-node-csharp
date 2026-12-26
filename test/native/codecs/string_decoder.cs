namespace tsonic.node_csharp;
using System;
using D = string_decoder.NativeDecoder;
public static class DecoderProbe
{
    public static void Main()
    {
        using var utf8 = new D("utf8");
        if (utf8.read(new byte[] { 0xf0, 0x9f }, false) != "" || utf8.read(new byte[] { 0x98, 0x80 }, false) != "😀") throw new Exception("UTF-8 split");
        using var utf16 = new D("utf16le");
        if (utf16.read(new byte[] { 0x3d, 0xd8, 0x00 }, false) != "" || utf16.read(new byte[] { 0xde }, true) != "😀") throw new Exception("UTF-16 split");
        if (utf8.read([0xe2], false) != "" ||
            utf8.read([0x82, 0xac, 0xf0, 0x9f, 0x98, 0x80, 65], true) != "€😀A")
            throw new Exception("split UTF-8 prefix and next scalar");
        if (utf16.read([0x3d, 0xd8, 0], false) != "" ||
            utf16.read([0xde, 0x3d, 0xd8, 0, 0xde, 97, 0], true) != "😀😀a")
            throw new Exception("split UTF-16 prefix and next scalar");
        using var base64 = new D("base64");
        if (base64.read(new byte[] { 1 }, false) != "" || base64.read(new byte[] { 2, 3, 4 }, true) != "AQIDBA==") throw new Exception("base64 split");
    }
}
