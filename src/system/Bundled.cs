namespace tsonic.node_csharp;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

internal static class Bundled
{
    private static readonly Dictionary<string, nint> libraries = new(StringComparer.Ordinal);
    private static bool registered;

    // Register per provider assembly, before the first LibraryImport. A
    // missing bundled file never falls through to a system search.
    internal static void Require(string name, string operation)
    {
        lock (libraries)
        {
            if (libraries.ContainsKey(name)) return;
            if (!registered)
            {
                NativeLibrary.SetDllImportResolver(typeof(Bundled).Assembly, static (file, _, _) =>
                {
                    lock (libraries) return libraries.GetValueOrDefault(file);
                });
                registered = true;
            }
            string path = Path.Join(AppContext.BaseDirectory, name);
            if (!NativeLibrary.TryLoad(path, out nint handle))
                throw new DllNotFoundException($"{operation} requires {name} beside the program");
            libraries.Add(name, handle);
        }
    }
}
