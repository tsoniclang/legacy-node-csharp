namespace tsonic.node_csharp;
using System;
public static class UtilDecoderProbe
{
    public static void Main()
    {
        using var c = util_decoder.converter(intl_icu.common(), "shift_jis", true);
        if (util_decoder.convert(c, new byte[] { 0x82, 0xa0 }, false) != "あ") throw new Exception("normal Shift JIS");
        if (util_decoder.convert(c, new byte[] { 0x82 }, true) != "") throw new Exception("partial Shift JIS");
        if (util_decoder.convert(c, new byte[] { 0xa0 }, false) != "あ") throw new Exception("split Shift JIS");
        try { util_decoder.convert(c, new byte[] { 0x82 }, false); throw new Exception("accepted malformed Shift JIS"); }
        catch (ArgumentException error) when (error.Message.StartsWith("ERR_ENCODING_INVALID_ENCODED_DATA", StringComparison.Ordinal)) { }
        if (util_decoder.convert(c, new byte[] { 0x82, 0xa0 }, false) != "あ") throw new Exception("fatal reset");
        using var tolerant = util_decoder.converter(intl_icu.common(), "shift_jis", false);
        if (util_decoder.convert(tolerant, new byte[] { 0x82 }, false) != "�") throw new Exception("replacement");
    }
}
