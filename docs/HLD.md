# Node modules for C#

## Rules for the native source transition

Use one source in ets for runtime and library operations with the same
contract. Compile it to each target and use the target's own operations
where they meet the contract. Share a Rust host operation only after
individual approval when the target lacks it. Exclude TLS transport.
Keep plain HTTP and reject a secure transport before connecting, including
after a redirect. The error is `ERR_TLS_UNAVAILABLE: TLS is not part of the library`.

Descriptions of existing handwritten providers below record the migration
baseline. They grant no approval for additional native code. Retire these
providers as their checked replacements pass behavior and cost comparisons.
Only project code and target-owner dependencies are admissible. Review
indirect dependencies individually. No new C implementation or binding is
permitted. Every handwritten C#, Rust or Mojo file and function needs
explicit core approval, including tests.

The node: package uses the Tsonic modules and checked facts recorded in form.json. Its .NET 11 project compiles only the provider and enables trimming and AOT diagnostics. The SDK resolves it as a project reference. The structure check compares shared source bytes with their recorded commits.

Keep the command's synchronous file, path and process signatures. Path parsing is lexical. File metadata and symbolic links use the host filesystem. Standard output and error writes flush before returning.

## Timers and incremental decoding

Share the program dispatcher and timer handle with globals. An interval stores unread ticks. Releasing a pending timer on program shutdown cancels its task. Keep at most three bytes across decoder calls, and decode a complete span without copying when no bytes preceded it.

## Buffer

Use the block encoders on canonical input. Buffer accepts mixed base64 alphabets and ignores non-digits before the first pad. Transcoding replaces high ASCII with the replacement scalar except when widening to UTF-16. A malformed Unicode source fails when converting directly between UTF-8 and UTF-16.

The [CLR string limit](https://github.com/dotnet/runtime/blob/main/src/libraries/System.Private.CoreLib/src/System/String.cs) is 0x3fffffdf UTF-16 units. Report Array.MaxLength for byte buffers. These are the carriers that cross the .NET provider boundary.

## Paths and program context

Keep the portable POSIX and Windows root and suffix rules. Both use
path_lexical.reduced to compact slash-separated components on UTF-16 units.
The output never exceeds the input. Reuse unchanged text, use stack space
up to 256 units and return larger rented buffers on every exit. Buffer.from
uses text.toBytes for UTF-8, including its aliases and the empty encoding.
Other encodings keep the provider's scalar and byte rules.

Working directory is a live process property. Environment reads and child snapshots share one locked table. A worker checks both the peer process of its inherited socket and the actual parent before taking the channel once. Process.WaitForExitAsync watches that parent until the program loop ends.

Use fixed-argument interop. On Apple silicon a C variadic argument goes on the stack, so a fixed .NET signature may only call such a function when the variable part is empty.

## URL and connection providers

Use the portable URL parsers and the same UTS 46 service as globals. URL replacement updates an attached search-parameter handle in place. The address, socket, pool and TLS providers are shared with globals at the pin in form.json. The connection queue owns serialization, with the asynchronous SslStream operations behind the TLS declarations. Verify the negotiated protocol and cipher against the requested policy before exposing either end of the connection.

## Files and streams

One FileStream owns each open file. Positioned I/O uses RandomAccess. Close rejects new work and waits for existing users. Append checks the identity of the reopened descriptor before use. A directory page transfers the names and kinds arrays together because the C# provider cannot resize a borrowed Tsonic list. FileSystemWatcher delivers path changes to a locked queue. Its native host can coalesce events.

A stream adoption owns its file only when requested. Standard descriptors stay open. Reads honor inclusive ranges. Cancellation at loop shutdown releases an opened descriptor even when the program has yet to adopt it.

Use File.Copy after checking device and inode. copyFile succeeds on an alias of the source. cp rejects the same entry. Use utimensat with the original times for preserveTimestamps and the current time otherwise. Without a position, write appends on both hosts. With a position, pwrite leaves the cursor unchanged. Linux appends because O_APPEND wins, while macOS writes at the supplied position. Keep the original UTF-8 names in blocks while reading a directory. Directory pages and simple lists share one bytewise sort before decoding.

## Event delivery

One registry belongs to the program loop. It holds the listener during a call and releases it after removal and return. A dispatch snapshots registration order and skips removed entries. PosixSignalRegistration only posts a notification to the program loop. A timer, listener or I/O source can wake a waiting program. Only main and background work determine program lifetime. The last removal unregisters the signal and wakes the pending read. The runtime invokes the program exit and failure hooks. Flush queued warnings before beforeExit and restore terminal attributes at exit.

Start one poll thread and one interrupt pipe on the first descriptor wait of each program. Append requests under the waiter lock and coalesce wakeups into one byte. Only the waiter retires subscriptions and releases retained handles after poll returns. Program termination wakes the thread and cancels remaining waits. Interrupted system calls retry with the original deadlines.

## Process and operating system

Use one account lookup for process and OS. Read Linux CPU affinity for available parallelism. On Darwin use Mach thread and VM counters and release the returned ports and processor information. Darwin system uptime subtracts the boot time in whole seconds from wall seconds, as in Node. Linux uses CLOCK_BOOTTIME. Process uptime advances from a single sample of the process start time on a nanosecond monotonic clock. Only the main thread sets the host exit code. The two heap figures describe the managed heap because the .NET allocator owns Tsonic objects. An immutable page carries CPU and network arrays across the provider boundary without resizing borrowed lists.

## Network modules

Socket addresses and connection retries use the portable net and dgram modules. The TLS provider reads the host certificate fields in encoded order, preserving repeated attributes. SNI selection runs on the dispatcher. A server with an ALPN callback fails at construction because SslStream cannot return the peer list to that callback. HTTP and HTTPS use the shared Tsonic framing, pooling and timeout logic on these sockets. Each agent closes its active sockets in reverse registration order and increments its generation on destruction. Only the two global agents are kept by loop shutdown registrations. Custom agents live as long as their managers and leases. Timers and shutdown hooks refer weakly to idle pools.

DNS records come from c-ares. Each query snapshots its server and bind settings and owns one channel. The program waiter monitors its sockets and deadline. The asynchronous pump destroys the channel before publishing completion, even during dispatcher shutdown. Only an independent DNS record survives for the program to read. Cancellation wakes the descriptor wait and the portable waiter.

HTTP/2 uses LibraryImport for nghttp2 1.69 or later. A SafeHandle releases the session before freeing the callback context. Frame callbacks copy names, values and bodies while they are valid and only enqueue events. The portable driver controls stream credit. Connection credit is returned after processing input. A submitted body stays rooted until its last chunk or stream close.

## Crypto

Share the OpenSSL entry points and key ownership code with globals. The selected algorithm determines the provider before any operation. Use IncrementalHash for the .NET digests and HMAC, managed key and agreement APIs for RSA and named EC keys and the host random source. Use OpenSSL 3 for algorithm enumeration, other digests, scrypt, key types outside these APIs and incremental modes that require the Node combination of padding, AAD, tag and finalization. Stream decrypted bytes from update and require a successful final call before treating them as authenticated. A finished handle cannot accept more input.

## Native dependencies

Ship c-ares and nghttp2 1.69 or later with the npm package for Linux x64 and macOS arm64. For macOS arm64 take OpenSSL 3 libcrypto from the globals-csharp dependency. Both projects copy the same source file so publishing a combined program produces one asset. Linux uses the system libcrypto.so.3. The package build verifies pinned source hashes, builds the shared libraries and includes the upstream licences. A security release of OpenSSL requires a new release of globals-csharp.

The provider project selects runtimes/<rid>/native assets and copies them beside the program on build and publish, including NativeAOT. Resolve a bundled asset only there on first use and report the operation and file if absent. Users need no separate DNS or HTTP/2 installation. Build both Linux libraries against the same unpacked glibc 2.27 headers and libraries. Reject newer glibc requirements during packaging.

Use the kernel cursor for sequential I/O, including reads after append. RandomAccess handles explicit positions on regular files. Use pread and pwrite on pipes to retain ESPIPE for a supplied offset. A missing start with an end limit still uses the shared cursor. Retrying the first read after open is part of the stream wait condition. Linux file watches use inotify on the selected inode because watching the parent by name follows a replacement. Drain accepted changes before reporting a watch error.

## Terminal and performance

Legacy text decoding uses the shared host ICU installation and its converter API to preserve the same supported labels and invalid-sequence behavior as Mojo. The readline editor uses .NET strings and Rune values for scalar editing, and libc wcwidth with a private locale for terminal columns. Closing the editor releases the locale.

Readline shares the incremental UTF-8 decoder with string_decoder. A file
stream releases its automatic handle before waking a waiter on failure.
A caller using manual close retains the handle and sees the same stored error.

The first utilization sample records the dispatcher idle counter and
monotonic time for that program. A repeating program timer samples delay.
The histogram uses the same eleven significant bits as the other targets.

## Compression

Use the pinned streams adapter for the zlib formats, CRC and dictionaries.
Complete calls borrow input until the last block. They reuse one cleared
scratch block, growing a separate output only when a second block is
needed. Check maxOutputLength before collecting each block.
The .NET 11 Brotli and Zstandard encoders and decoders work incrementally
on bounded blocks. Each asynchronous step transfers the input and codec
until the host operation completes. The Zstandard decoder resets at a
frame boundary and accepts the next frame in the same or a later chunk.

Brotli stops at the first complete stream. After a Zstandard frame,
retain up to three bytes across writes to distinguish the next standard
or skippable frame from trailing data. macOS watches an individual file
with EVFILT_VNODE on an event-only descriptor, so a replacement at the
old name cannot take over the watch. The kernel thread name is bounded
at a UTF-8 boundary. The process API retains the full title.

## Child processes

Use posix_spawn to select inherited descriptors and working directory
without changing the caller's state. Only the parent ends of pipes are
nonblocking. A fixed-argument .NET system call sets the flag. The child
gets the requested standard descriptors and, for workers, the channel.

Poll the Linux process descriptor or Darwin process event with the same
waiter used by the pipes. The synchronous pump services input, output,
errors, exit and a single deadline together. A pipe goes to its stream or
stays with the collector. Reaping the process does not discard its output.

## Provider namespace

All native source files declare `tsonic.node_csharp`. The package name determines the namespace. Pinned native sources agree byte for byte after this line. Provider handles remain local to the package that created them.

Keep the deadline active through output collection, including after the
direct child exits. A timeout or an output limit retires only the pipes
still owned by the collector. One read buffer serves both output streams.

Validate each DNS server as a single IP literal and optional decimal port
before replacing the resolver list. Datagram disconnect changes the peer
on the existing socket and leaves the receiving task active. IPv6 sockets
start in dual-stack mode where available unless the caller opts out.

## Platform ownership and process limits

Part 06 requires an immediate Dispose operation for each platform owner. For a record holding only managed data the release of its root ends its lifetime. A consuming call takes over the record. URL parameter replacement keeps the transferred array until growth is needed.

On Linux, resolve the process memory controller from its membership and mount root. Apply the lowest finite hard or soft limit at the process and each visible ancestor, accounting for each level's usage when reporting available bytes. Limit the result to MemAvailable, using sysinfo when that field is absent. On macOS, os.freemem counts free pages. The process can also use inactive and purgeable pages. Read both counts from the same host statistics call. Omit inactive network interfaces.

Borrow the key only during HMAC creation. The provider owns its keyed state and leaves the caller’s bytes untouched. An HMAC digest releases its key and returns empty bytes on subsequent reads. A hash rejects repeated finalization.

## Workers and message ports

Each worker runs the program as a separate process, using the child provider and its dispatcher. One inherited Unix stream endpoint carries worker data first and then messages. The ordinary child monitor owns shutdown and exit status. Each endpoint has one reader, one writer and one FIFO. Explicit close finishes accepted writes. The dispatcher tracks ports weakly so an abandoned pair can be collected. Shutdown releases every queued descriptor on live ports.

Use the common five-byte header and SCM_RIGHTS layout of Mojo and Rust. A transferred port carries undelivered reader bytes, unsent writer bytes and their descriptor positions before the message payload. A table entry of 0xFFFFFFFF belongs to the reader. Other entries are nondecreasing offsets in the writer bytes. Validate the counts and offsets and at most 253 descriptors before changing ownership. After acceptance stop the original endpoint immediately. The receiving task resumes inherited writes ahead of new messages. A listener keeps its current payload until dispatch ends. Copy byte slices at the send boundary and give each listener its own array.

On macOS, keep the sent descriptors until a receipt pipe reports EOF. The receiver closes its copy of the pipe writer when it takes the descriptors. This prevents Darwin from reclaiming a socket whose only remaining references are in flight. A program that depends on delivery must wait for a reply before exiting.

## Native release checks

Pin the release manifest and the prepack check from globals-csharp. The
native builder stages c-ares and nghttp2 here and macOS libcrypto with
globals-csharp. Check the source stamp, version, binary digest, target
architecture and license digest for every required library on both hosts.
The Linux build also checks the glibc symbol versions.

Native probes are grouped by subject under `test/native`. The system group
covers files, processes and timers. The network group covers addresses and
connections. The codecs group covers buffers, crypto and compression. Terminal
probes stay together. Only the source root groups public modules by their
import names. The 20-unit limit applies within each module and test folder.

`npm run check:structure` uses the folder and method checks pinned from
globals-csharp. The C# check uses the installed SDK parser for Linux and
macOS declarations. Shared Tsonic signatures stay at their original pins.

The sixteen native signatures above five inputs are fixed by their ABI.
Six are shared with globals-csharp, namely `EVP_DigestSignInit_ex`,
`EVP_DigestVerifyInit_ex`, `EVP_CipherInit_ex`, `getnameinfo` and both
`deflateInit2_` imports. The other ten are `posix_spawn`, `kevent`,
the OpenSSL imports `Scrypt` and `Pbkdf`, c-ares `Query`, the nghttp2
imports `submit_headers` and `submit_goaway`, and the corresponding frame
callbacks `Field`, `Data` and `Read`.
