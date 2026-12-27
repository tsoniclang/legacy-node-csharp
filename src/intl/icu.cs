namespace tsonic.node_csharp;
using System;
using System.Globalization;
using System.Runtime.InteropServices;

public static class intl_icu
{
    internal static ArgumentException Invalid(string reason) => new("ERR_INVALID_ARG_VALUE: " + reason);

    public sealed class ICU { internal ICU() { } }
    public sealed class NativeIntl { internal NativeIntl() { } }
    [ThreadStatic] private static ICU? service;
    [ThreadStatic] private static NativeIntl? international;

    public static ICU common()
    {
        if (service != null) return service;
        _ = HostIcu.Symbol("u_getVersion");
        return service = new();
    }

    public static NativeIntl intl()
    {
        if (international != null) return international;
        _ = common();
        _ = HostIcu.Symbol("ucol_open");
        return international = new();
    }
}

// ICU exports are resolved by version at runtime. Pin each buffer while its function pointer runs.
internal static partial class HostIcu
{
    private sealed record Installation(nint Core, nint International, string Suffix);
    private static readonly Lazy<Installation> host = new(Find);

    [LibraryImport("libdl.so.2", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint dlopen(string name, int flags);

    private static Installation Find()
    {
        if (OperatingSystem.IsMacOS())
        {
            if (NativeLibrary.TryLoad("/usr/lib/libicucore.A.dylib", out var handle))
                return new(handle, handle, "");
        }
        else
        {
            // Force globalization initialization and acquire only already loaded DSOs.
            _ = CultureInfo.CurrentCulture.CompareInfo.Version;
            const int LoadedOnly = 4 | 2; // RTLD_NOLOAD | RTLD_NOW
            for (int major = 99; major >= 74; major--)
            {
                nint core = dlopen($"libicuuc.so.{major}", LoadedOnly);
                if (core == 0) continue;
                nint intl = dlopen($"libicui18n.so.{major}", LoadedOnly);
                if (intl != 0) return new(core, intl, "_" + major);
                NativeLibrary.Free(core);
            }
        }
        throw new InvalidOperationException("ERR_ICU_MISSING: matching host ICU common and i18n libraries required");
    }

    internal static nint Symbol(string name)
    {
        var icu = host.Value;
        string symbol = name + icu.Suffix;
        if (NativeLibrary.TryGetExport(icu.Core, symbol, out var entry) ||
            NativeLibrary.TryGetExport(icu.International, symbol, out entry)) return entry;
        throw new InvalidOperationException($"ERR_ICU_MISSING: missing {symbol}");
    }
}
