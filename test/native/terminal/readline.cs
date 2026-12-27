namespace tsonic.node_csharp;
using System;
public static class ReadlineProbe
{
    public static void Main()
    {
        var plain = new readline_platform.Editor("> ", false, 100, uint.MaxValue);
        plain.history(uint.MaxValue, true);
        var first = plain.read(new byte[] { 97, 13 });
        var second = plain.read(new byte[] { 10, 98 });
        var final = plain.read(null);
        if (first.Length != 1 || first[0] != "a" || second.Length != 0 || final.Length != 1 || final[0] != "b" || !plain.closed())
            throw new Exception("CRLF or maximum options");
        var editor = new readline_platform.Editor("$ ", true, 100, 8);
        editor.history(2, true);
        var lines = editor.write("ab\u0002X\n");
        if (lines.Length != 1 || lines[0] != "aXb" || !editor.output().Contains("aXb", StringComparison.Ordinal))
            throw new Exception("cursor edit");
        var emoji = editor.write("😀\u0002x\n");
        if (emoji.Length != 1 || emoji[0] != "x😀") throw new Exception("scalar cursor");
        editor.write("\u001b[A\n");
        editor.close();
        if (!editor.closed() || editor.read(null).Length != 0) throw new Exception("close");
    }
}
