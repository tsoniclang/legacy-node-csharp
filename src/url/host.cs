namespace tsonic.node_csharp;
using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;

public static class url_host
{
    private unsafe static readonly delegate* unmanaged[Cdecl]<uint, int*, nint> Open = (delegate* unmanaged[Cdecl]<uint, int*, nint>)HostIcu.Symbol("uidna_openUTS46");
    private unsafe static readonly delegate* unmanaged[Cdecl]<nint, void> Close = (delegate* unmanaged[Cdecl]<nint, void>)HostIcu.Symbol("uidna_close");
    private unsafe static readonly delegate* unmanaged[Cdecl]<nint, byte*, int, byte*, int, uint*, int*, int> Ascii = (delegate* unmanaged[Cdecl]<nint, byte*, int, byte*, int, uint*, int*, int>)HostIcu.Symbol("uidna_nameToASCII_UTF8");
    private unsafe static readonly delegate* unmanaged[Cdecl]<nint, byte*, int, byte*, int, uint*, int*, int> Unicode = (delegate* unmanaged[Cdecl]<nint, byte*, int, byte*, int, uint*, int*, int>)HostIcu.Symbol("uidna_nameToUnicodeUTF8");
    private sealed class Service
    {
        internal readonly nint Handle;
        internal Service()
        {
            int status = 0;
            unsafe { Handle = Open(4 | 8 | 16 | 32, &status); }
            if (status > 0 || Handle == 0) throw new InvalidOperationException($"ERR_ICU: uidna_openUTS46 {status}");
        }
        ~Service() { unsafe { if (Handle != 0) Close(Handle); } }
    }
    [ThreadStatic] private static Service? service;
    private static string? Convert(string domain, bool unicode)
    {
        Service owner = service ??= new();
        byte[] source = Encoding.UTF8.GetBytes(domain);
        byte[] output = new byte[Math.Max(128, source.Length)];
        unsafe
        {
            uint* info = stackalloc uint[4];
            while (true)
            {
                info[0] = 16; info[1] = info[2] = info[3] = 0;
                int status = 0;
                int length;
                fixed (byte* input = source, target = output)
                    length = (unicode ? Unicode : Ascii)(owner.Handle, input, source.Length, target, output.Length, info, &status);
                if (status == 15 && length > output.Length) { output = new byte[length]; continue; }
                if (status > 0) throw new InvalidOperationException($"ERR_ICU: domain conversion {status}");
                if ((info[1] & ~63U) != 0) return null;
                if (length < 0 || length > output.Length) throw new InvalidDataException("ERR_ICU: Invalid output length");
                return Encoding.UTF8.GetString(output.AsSpan(0, length));
            }
        }
    }
    public static string? nativeDomainToAscii(intl_icu.ICU service, string domain) => Convert(domain, false);
    public static string? nativeDomainToUnicode(intl_icu.ICU service, string domain) => Convert(domain, true);
}
