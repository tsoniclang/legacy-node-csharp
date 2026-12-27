namespace tsonic.node_csharp;
using System;
internal static class UrlProbe
{
    internal static void Main()
    {
        var url = new url_params.URLHandle();
        if (url.scheme() != "" || url.username() != "" || url.password() != "" || url.host() != null || url.port() != null)
            throw new Exception("empty authority");
        var paramsAlias = url.attach(["a", "1"]);
        paramsAlias.append("b", "2");
        if (!paramsAlias.changed() || paramsAlias.count() != 2) throw new Exception("parameter mutation");
        for (int i = 0; i < 100; i++) paramsAlias.append("a", "b");
        if (paramsAlias.count() != 102 || paramsAlias.value(101) != "b") throw new Exception("growth");
        url.setQuery("x=4", ["x", "4"]);
        if (!ReferenceEquals(paramsAlias, url.parameters()) || paramsAlias.changed() || paramsAlias.name(0) != "x") throw new Exception("query alias");
        url.replace(new("https", "", "", "example.org", null), new("/", false, null, null, []));
        if (url.scheme() != "https" || url.host() != "example.org") throw new Exception("assigned authority");
        if (!ReferenceEquals(paramsAlias, url.parameters()) || paramsAlias.count() != 0) throw new Exception("replacement alias");
    }
}
