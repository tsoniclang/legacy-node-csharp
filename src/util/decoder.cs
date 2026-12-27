namespace tsonic.node_csharp;
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

public static class @util_decoder
{
    public sealed class LegacyDecoder : IDisposable
    {
        private nint handle;
        private readonly bool fatal;
        private unsafe readonly delegate* unmanaged<nint, void> close;
        private unsafe readonly delegate* unmanaged<nint, char**, char*, byte**, byte*, int*, byte, int*, void> decode;
        private unsafe readonly delegate* unmanaged<nint, void> reset;
        internal LegacyDecoder(string label, bool fatal)
        {
            this.fatal = fatal;
            if (label.Contains('\0'))
                throw new ArgumentException("ERR_ENCODING_NOT_SUPPORTED: " + label);
            unsafe
            {
                var open = (delegate* unmanaged<byte*, int*, nint> )HostIcu.Symbol("ucnv_open");
                close = (delegate* unmanaged<nint, void> )HostIcu.Symbol("ucnv_close");
                decode = (delegate* unmanaged<nint, char**, char*, byte**, byte*, int*, byte, int*, void> )HostIcu.Symbol("ucnv_toUnicode");
                reset = (delegate* unmanaged<nint, void> )HostIcu.Symbol("ucnv_resetToUnicode");
                var set = (delegate* unmanaged<nint, nint, nint, nint*, nint*, int*, void> )HostIcu.Symbol("ucnv_setToUCallBack");
                nint stop = HostIcu.Symbol("UCNV_TO_U_CALLBACK_STOP");
                byte[] name = Encoding.UTF8.GetBytes(label + '\0');
                int status = 0;
                fixed (byte* p = name)
                    handle = open(p, &status);
                if (status > 0 || handle == 0)
                {
                    if (handle != 0)
                    {
                        close(handle);
                        handle = 0;
                    }

                    throw new ArgumentException("ERR_ENCODING_NOT_SUPPORTED: " + label);
                }

                try
                {
                    status = 0;
                    set(handle, stop, 0, null, null, &status);
                    if (status > 0)
                        throw new IOException("ERR_ICU: Setting the converter stop action failed");
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }
        }

        public void Dispose()
        {
            nint current = handle;
            handle = 0;
            unsafe
            {
                if (current != 0)
                    close(current);
            }
            GC.SuppressFinalize(this);
        }

        ~LegacyDecoder()
        {
            Dispose();
        }

        internal string Read(ReadOnlySpan<byte> data, bool stream)
        {
            if (handle == 0)
                throw new ObjectDisposedException(nameof(LegacyDecoder));
            char[] units = new char[checked(data.Length + 4)];
            byte empty = 0;
            unsafe
            {
                fixed (byte* source = data)
                fixed (char* output = units)
                {
                    byte* current = data.IsEmpty ? &empty : source;
                    byte* end = current + data.Length;
                    char* dest = output;
                    char* limit = output + units.Length;
                    while (true)
                    {
                        int status = 0;
                        decode(handle, &dest, limit, &current, end, null, stream ? (byte)0 : (byte)1, &status);
                        if (status <= 0)
                            break;
                        if (status < 10 || status > 12)
                        {
                            reset(handle);
                            throw new IOException("ERR_ICU: ucnv_toUnicode " + status);
                        }

                        if (fatal)
                        {
                            reset(handle);
                            throw new ArgumentException("ERR_ENCODING_INVALID_ENCODED_DATA: The encoded data was not valid");
                        }

                        if (dest == limit)
                        {
                            reset(handle);
                            throw new IOException("ERR_ICU: No space for a replacement character");
                        }

                        *dest++ = '\ufffd';
                    }

                    return new string (output, 0, checked((int)(dest - output)));
                }
            }
        }
    }

    public static LegacyDecoder converter(intl_icu.ICU icu, string label, bool fatal)
    {
        ArgumentNullException.ThrowIfNull(icu);
        return new LegacyDecoder(label, fatal);
    }

    public static string convert(LegacyDecoder converter, ReadOnlySpan<byte> data, bool stream)
    {
        try
        {
            return converter.Read(data, stream);
        }
        finally
        {
            GC.KeepAlive(converter);
        }
    }
}
