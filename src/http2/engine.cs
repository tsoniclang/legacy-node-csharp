namespace tsonic.node_csharp;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using static Http2Frames;

public static partial class http2_engine
{
    private static void Check(int status) { if (status < 0) throw new InvalidDataException($"ERR_HTTP2_SESSION_ERROR: nghttp2 returned {status}"); }
    [StructLayout(LayoutKind.Sequential)] private struct Priority { internal int Parent, Weight; internal byte Exclusive; }
    [StructLayout(LayoutKind.Sequential)] private struct NameValue { internal unsafe byte* Name; internal unsafe byte* Value; internal nuint NameLength, ValueLength; internal byte Flags; }
    [StructLayout(LayoutKind.Sequential)] private struct Provider { internal nint Source; internal unsafe delegate* unmanaged[Cdecl]<nint,int,byte*,nuint,uint*,nint,nint,nint> Read; }
    public sealed class NativeSession : SafeHandle
    {
        internal readonly Context Data;
        private GCHandle context;
        public override bool IsInvalid => handle == 0;

        internal NativeSession(bool server, uint maximum, uint limit) : base(0, true)
        {
            Bundled.Require(Library, "HTTP/2");
            if (version(0x014500) == 0)
                throw new InvalidOperationException("ERR_HTTP2_SESSION_ERROR: libnghttp2 1.69 or later is required");
            Data = new(limit);
            context = GCHandle.Alloc(Data);
            nint callbacks = 0, options = 0;
            try
            {
                Check(session_callbacks_new(out callbacks));
                SetCallbacks(callbacks);
                Check(option_new(out options));
                option_set_no_auto_window_update(options, 1);
                option_set_peer_max_concurrent_streams(options, maximum);
                nint session = 0, data = GCHandle.ToIntPtr(context);
                Check(server ? session_server_new2(out session, callbacks, data, options)
                             : session_client_new2(out session, callbacks, data, options));
                SetHandle(session);
            }
            catch { context.Free(); throw; }
            finally
            {
                if (options != 0) option_del(options);
                if (callbacks != 0) session_callbacks_del(callbacks);
            }
        }

        protected override bool ReleaseHandle()
        {
            session_del(handle);
            context.Free();
            return true;
        }
    }

    private static void SetCallbacks(nint c)
    {
        unsafe
        {
            session_callbacks_set_on_begin_headers_callback(c,
                (nint)(delegate* unmanaged[Cdecl]<nint,Header*,nint,int>)&Begin);
            session_callbacks_set_on_header_callback(c,
                (nint)(delegate* unmanaged[Cdecl]<nint,Header*,byte*,nuint,byte*,nuint,byte,nint,int>)&Field);
            session_callbacks_set_on_data_chunk_recv_callback(c,
                (nint)(delegate* unmanaged[Cdecl]<nint,byte,int,byte*,nuint,nint,int>)&Data);
            session_callbacks_set_on_frame_recv_callback(c,
                (nint)(delegate* unmanaged[Cdecl]<nint,Header*,nint,int>)&Receive);
            session_callbacks_set_on_stream_close_callback(c,
                (nint)(delegate* unmanaged[Cdecl]<nint,int,uint,nint,int>)&Closed);
            session_callbacks_set_on_frame_send_callback(c,
                (nint)(delegate* unmanaged[Cdecl]<nint,Header*,nint,int>)&Sent);
            session_callbacks_set_on_frame_not_send_callback(c,
                (nint)(delegate* unmanaged[Cdecl]<nint,Header*,int,nint,int>)&Unsent);
        }
    }

    public sealed class NativeEvent
    {
        internal readonly Event Value;
        internal NativeEvent(Event value) => Value = value;
    }

    public static NativeSession nativeSession(bool server, uint maximum, uint limit) => new(server, maximum, limit);
    public static void nativeSubmit(NativeSession s, ReadOnlySpan<uint> settings)
    {
        if (settings.Length % 2 != 0) throw new InvalidDataException("ERR_HTTP2_SESSION_ERROR: Incomplete settings");
        Check(submit_settings(s, 0, settings, (nuint)(settings.Length / 2)));
    }

    public static uint[] nativeSettings(NativeSession s, bool peer)
    {
        uint[] values = new uint[6];
        for (int i = 0; i < values.Length; i++)
            values[i] = peer ? session_get_remote_settings(s, i + 1) : session_get_local_settings(s, i + 1);
        return values;
    }

    public static void nativeFeed(NativeSession s, ReadOnlySpan<byte> bytes)
    {
        int off = 0;
        while (off < bytes.Length)
        {
            nint n = session_mem_recv2(s, bytes[off..], (nuint)(bytes.Length - off));
            if (n <= 0 || n > bytes.Length - off)
                throw new InvalidDataException($"ERR_HTTP2_SESSION_ERROR: Invalid HTTP/2 input ({n})");
            off += (int)n;
        }
        if (s.Data.Received == 0) return;
        Check(session_consume_connection(s, checked((nuint)s.Data.Received)));
        s.Data.Received = 0;
    }

    public static byte[] nativeOutput(NativeSession s)
    {
        using var output = new MemoryStream();
        while (output.Length < 65536)
        {
            unsafe
            {
                byte* p = null;
                nint n = session_mem_send2(s, &p);
                if (n == 0) break;
                if (n < 0) throw new InvalidDataException($"ERR_HTTP2_SESSION_ERROR: Invalid HTTP/2 output ({n})");
                output.Write(new ReadOnlySpan<byte>(p, checked((int)n)));
            }
        }
        GC.KeepAlive(s);
        if (output.Length == 0) return [];
        return output.Capacity == output.Length ? output.GetBuffer() : output.ToArray();
    }
    public static NativeEvent? nativeNext(NativeSession s) => s.Data.Events.TryDequeue(out var e) ? new(e) : null;
    public static uint eventKind(NativeEvent e) => e.Value.Kind;
    public static uint eventStream(NativeEvent e) => (uint)e.Value.Stream;
    public static uint eventCode(NativeEvent e) => e.Value.Code;
    public static byte[] eventBytes(NativeEvent e)
    {
        byte[] result = e.Value.Data;
        e.Value.Data = [];
        return result;
    }
    public static string[] eventFields(NativeEvent e)
    {
        string[] result = e.Value.Fields;
        e.Value.Fields = [];
        return result;
    }

    public static uint nativeHeaders(NativeSession s, int id, ReadOnlySpan<string> fields, bool ending, bool exclusive)
    {
        if (fields.Length % 2 != 0) throw new InvalidDataException("ERR_HTTP2_SESSION_ERROR: Incomplete field record");
        int length = 0;
        foreach (var field in fields) length = checked(length + Encoding.UTF8.GetByteCount(field));
        var bytes = GC.AllocateUninitializedArray<byte>(checked(length + 1));
        var entries = new NameValue[fields.Length / 2];
        unsafe
        {
            // Header entries point into the encoded bytes until nghttp2 copies the fields.
            fixed (byte* data = bytes)
            {
                int off = 0;
                for (int i = 0; i < entries.Length; i++)
                {
                    entries[i].Name = data + off;
                    int n = Encoding.UTF8.GetBytes(fields[2 * i], bytes.AsSpan(off));
                    entries[i].NameLength = (nuint)n;
                    off += n;
                    entries[i].Value = data + off;
                    n = Encoding.UTF8.GetBytes(fields[2 * i + 1], bytes.AsSpan(off));
                    entries[i].ValueLength = (nuint)n;
                    off += n;
                }
                Priority priority = new() { Weight = 16, Exclusive = 1 };
                int result = submit_headers(s, ending ? (byte)1 : (byte)0, id,
                    exclusive ? &priority : null, entries, (nuint)entries.Length, 0);
                Check(result);
                return (uint)result;
            }
        }
    }

    public static void nativeData(NativeSession s, uint id, byte[] bytes, bool ending)
    {
        int key = (int)id;
        if (!s.Data.Bodies.TryAdd(key, new Body(bytes)))
            throw new InvalidOperationException("ERR_HTTP2_STREAM_ERROR: A write is already pending");
        unsafe
        {
            Provider source = new() { Read = &Read };
            try { Check(submit_data2(s, ending ? (byte)1 : (byte)0, key, in source)); }
            catch { s.Data.Bodies.Remove(key); throw; }
        }
    }
    public static void nativeConsume(NativeSession s, uint id, uint count) =>
        Check(session_consume_stream(s, (int)id, count));
    public static void nativeReset(NativeSession s, uint id, uint code) =>
        Check(submit_rst_stream(s, 0, (int)id, code));
    public static void nativePing(NativeSession s, ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != 8) throw new InvalidDataException("ERR_HTTP2_PING_LENGTH: A ping payload must be eight bytes");
        Check(submit_ping(s, 0, bytes));
    }
    public unsafe static void nativeGoaway(NativeSession s) =>
        Check(submit_goaway(s, 0, session_get_last_proc_stream_id(s), 0, null, 0));
}
