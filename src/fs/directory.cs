namespace tsonic.node_csharp;
using System;

public static class fs_directory
{
    public sealed class DirectoryPage : IDisposable
    {
        private string[] names;
        private byte[] kinds;

        internal DirectoryPage(string path) => (names, kinds) = fs.ReadDirectory(path);
        public string[] takeNames() { var result = names; names = []; return result; }
        public byte[] takeKinds() { var result = kinds; kinds = []; return result; }
        public void Dispose() { names = []; kinds = []; }
    }
}
