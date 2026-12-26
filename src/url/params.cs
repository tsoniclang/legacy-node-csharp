namespace tsonic.node_csharp;
using System;
using System.Collections.Generic;

public static class url_params
{
    public sealed class URLSearchParamsHandle
    {
        private List<string> entries;
        private bool dirty;
        public URLSearchParamsHandle(string[] entries) { this.entries = new(entries); }
        public uint count() => checked((uint)(entries.Count / 2));
        public string name(uint index) => entries[checked((int)index * 2)];
        public string value(uint index) => entries[checked((int)index * 2 + 1)];
        public void append(string name, string value) { entries.Add(name); entries.Add(value); dirty = true; }
        public void replace(string[] items, bool changed) { entries = new(items); dirty = changed; }
        public bool changed() => dirty;
    }
    public sealed class Authority
    {
        internal readonly string Scheme, Username, Password;
        internal readonly string? Host;
        internal readonly int? Port;
        public Authority(string scheme, string username, string password, string? host, int? port)
        { Scheme = scheme; Username = username; Password = password; Host = host; Port = port; }
    }
    public sealed class Location
    {
        internal readonly string Path;
        internal readonly bool Opaque;
        internal readonly string? Query, Fragment;
        internal readonly string[] Entries;
        public Location(string path, bool opaque, string? query, string? fragment, string[] entries)
        { Path = path; Opaque = opaque; Query = query; Fragment = fragment; Entries = entries; }
    }
    public sealed class URLHandle
    {
        private Authority origin = new("", "", "", null, null);
        private string pathname = "";
        private bool isOpaque;
        private string? search, hash;
        private URLSearchParamsHandle? handle;
        public string scheme() => origin.Scheme;
        public string username() => origin.Username;
        public string password() => origin.Password;
        public string? host() => origin.Host;
        public int? port() => origin.Port;
        public string path() => pathname;
        public bool opaque() => isOpaque;
        public string? query() => search;
        public string? fragment() => hash;
        public URLSearchParamsHandle? parameters() => handle;
        public URLSearchParamsHandle attach(string[] entries) => handle = new(entries);
        public void replace(Authority authority, Location location)
        {
            origin = authority; pathname = location.Path; isOpaque = location.Opaque;
            search = location.Query; hash = location.Fragment;
            handle?.replace(location.Entries, false);
        }
        public void setAuthority(Authority authority) => origin = authority;
        public void setPath(string path) => pathname = path;
        public void setQuery(string? query, string[] entries) { search = query; handle?.replace(entries, false); }
        public void setFragment(string? fragment) => hash = fragment;
    }
}
