namespace tsonic.node_csharp;
using System;
using System.Runtime.InteropServices;

public static partial class http2_engine
{
#if TSONIC_MACOS
    private const string Library = "libnghttp2.14.dylib";
#else
    private const string Library = "libnghttp2.so.14";
#endif
    [LibraryImport(Library, EntryPoint = "nghttp2_version")]
    private static partial nint version(int minimum);
    [LibraryImport(Library, EntryPoint = "nghttp2_session_callbacks_new")]
    private static partial int session_callbacks_new(out nint callbacks);
    [LibraryImport(Library, EntryPoint = "nghttp2_session_callbacks_del")]
    private static partial void session_callbacks_del(nint callbacks);
    [LibraryImport(Library, EntryPoint = "nghttp2_option_new")]
    private static partial int option_new(out nint options);
    [LibraryImport(Library, EntryPoint = "nghttp2_option_del")]
    private static partial void option_del(nint options);
    [LibraryImport(Library, EntryPoint = "nghttp2_option_set_no_auto_window_update")]
    private static partial void option_set_no_auto_window_update(nint options, int value);
    [LibraryImport(Library, EntryPoint = "nghttp2_option_set_peer_max_concurrent_streams")]
    private static partial void option_set_peer_max_concurrent_streams(nint options, uint value);
    [LibraryImport(Library, EntryPoint = "nghttp2_session_server_new2")]
    private static partial int session_server_new2(out nint session, nint callbacks, nint data, nint options);
    [LibraryImport(Library, EntryPoint = "nghttp2_session_client_new2")]
    private static partial int session_client_new2(out nint session, nint callbacks, nint data, nint options);
    [LibraryImport(Library, EntryPoint = "nghttp2_session_del")]
    private static partial void session_del(nint session);
    [LibraryImport(Library, EntryPoint = "nghttp2_submit_settings")]
    private static partial int submit_settings(NativeSession session, byte flags, ReadOnlySpan<uint> settings, nuint count);
    [LibraryImport(Library, EntryPoint = "nghttp2_session_get_remote_settings")]
    private static partial uint session_get_remote_settings(NativeSession session, int index);
    [LibraryImport(Library, EntryPoint = "nghttp2_session_get_local_settings")]
    private static partial uint session_get_local_settings(NativeSession session, int index);
    [LibraryImport(Library, EntryPoint = "nghttp2_session_mem_recv2")]
    private static partial nint session_mem_recv2(NativeSession session, ReadOnlySpan<byte> input, nuint length);
    [LibraryImport(Library, EntryPoint = "nghttp2_session_mem_send2")]
    private unsafe static partial nint session_mem_send2(NativeSession session, byte** output);
    [LibraryImport(Library, EntryPoint = "nghttp2_session_consume_connection")]
    private static partial int session_consume_connection(NativeSession session, nuint count);
    [LibraryImport(Library, EntryPoint = "nghttp2_submit_headers")]
    private unsafe static partial int submit_headers(NativeSession session, byte flags, int id, Priority* priority, ReadOnlySpan<NameValue> fields, nuint count, nint data);
    [LibraryImport(Library, EntryPoint = "nghttp2_submit_data2")]
    private static partial int submit_data2(NativeSession session, byte flags, int id, in Provider provider);
    [LibraryImport(Library, EntryPoint = "nghttp2_session_consume_stream")]
    private static partial int session_consume_stream(NativeSession session, int id, nuint count);
    [LibraryImport(Library, EntryPoint = "nghttp2_submit_rst_stream")]
    private static partial int submit_rst_stream(NativeSession session, byte flags, int id, uint code);
    [LibraryImport(Library, EntryPoint = "nghttp2_submit_ping")]
    private static partial int submit_ping(NativeSession session, byte flags, ReadOnlySpan<byte> bytes);
    [LibraryImport(Library, EntryPoint = "nghttp2_session_get_last_proc_stream_id")]
    private static partial int session_get_last_proc_stream_id(NativeSession session);
    [LibraryImport(Library, EntryPoint = "nghttp2_submit_goaway")]
    private unsafe static partial int submit_goaway(NativeSession session, byte flags, int last, uint code, byte* data, nuint size);
    [LibraryImport(Library, EntryPoint = "nghttp2_session_callbacks_set_on_begin_headers_callback")]
    private static partial void session_callbacks_set_on_begin_headers_callback(nint callbacks, nint callback);
    [LibraryImport(Library, EntryPoint = "nghttp2_session_callbacks_set_on_header_callback")]
    private static partial void session_callbacks_set_on_header_callback(nint callbacks, nint callback);
    [LibraryImport(Library, EntryPoint = "nghttp2_session_callbacks_set_on_data_chunk_recv_callback")]
    private static partial void session_callbacks_set_on_data_chunk_recv_callback(nint callbacks, nint callback);
    [LibraryImport(Library, EntryPoint = "nghttp2_session_callbacks_set_on_frame_recv_callback")]
    private static partial void session_callbacks_set_on_frame_recv_callback(nint callbacks, nint callback);
    [LibraryImport(Library, EntryPoint = "nghttp2_session_callbacks_set_on_stream_close_callback")]
    private static partial void session_callbacks_set_on_stream_close_callback(nint callbacks, nint callback);
    [LibraryImport(Library, EntryPoint = "nghttp2_session_callbacks_set_on_frame_send_callback")]
    private static partial void session_callbacks_set_on_frame_send_callback(nint callbacks, nint callback);
    [LibraryImport(Library, EntryPoint = "nghttp2_session_callbacks_set_on_frame_not_send_callback")]
    private static partial void session_callbacks_set_on_frame_not_send_callback(nint callbacks, nint callback);
}
