namespace tsonic.node_csharp;
using System;

public static class Paths
{
    public static void Main()
    {
        Check("/a///b/../../..//", "/");
        Check("../../α/./🚀/../δ//", "../../α/δ/");
        Check("a/../", "");
        Check("a/b/../", "a/");
        Check("../x/../../y", "../../y");
        Check(".../.x/.", ".../.x");
        Check("/..", "/");
        string part = new string('界', 300) + "🌕";
        Check(part + "//./🚀/../x/", part + "/x/");
        Check("/" + part + "/../x", "/x");
        if (!ReferenceEquals(path_lexical.reduced(part, true, false, false), part))
            throw new Exception("unchanged path");
        if (path_lexical.reduced("../../a", false, false, false) != "a")
            throw new Exception("Windows root");
    }

    private static void Check(string input, string expected)
    {
        bool root = input.StartsWith('/');
        string actual = path_lexical.reduced(input, !root, root, input.EndsWith('/'));
        if (actual != expected) throw new Exception(input + " gave " + actual);
    }
}
