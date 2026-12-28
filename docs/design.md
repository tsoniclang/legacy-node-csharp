# Low-level design of node: on C#

## 1. Common form

The [HLD](HLD.md) specifies the .NET 11 provider for Linux x64 and
macOS arm64. [Part 16](https://github.com/tsoniclang/tsonic/blob/main/spec/current/lld/16-our-libraries.md)
defines installation. Follow the [common Node design](https://github.com/tsoniclang/node-js/blob/main/docs/design.md)
for signatures, options, errors and completion order. Keep the public
Tsonic modules responsible for validation and portable behavior.
Use the C# provider for host operations and representations. Document
host differences in [differences.md](differences.md).

## 2. Module map

Resolve each `node:` name to the entry with that suffix under `src/`.
Only these files supply public imports. The module also owns its adjacent
rules and private source folder. The contracts and client paths refer to
node-js. Private `system`, `text` and `intl` supply host and value services.
The `network` modules supply the connection transport, `streams` supplies
codec operations and `performance` supplies the program clock.

| Layer | Public files | Responsibility | Contract | Clients |
| --- | --- | --- | --- | --- |
| values | `src/assert/strict.ts`, `src/assert.ts` | Compare values, throw assertion errors and check async failures in Tsonic. | [assert](https://github.com/tsoniclang/node-js/blob/main/docs/host/assert.md) | `contract/cases/assert` |
| values | `src/path/posix.ts`, `src/path/win32.ts`, `src/path.ts` | Apply the selected POSIX or Windows lexical rules. Read the live working directory only when resolving a relative path. | [path](https://github.com/tsoniclang/node-js/blob/main/docs/host/path.md) | `contract/cases/path` |
| values | `src/os.ts` | Publish host snapshots, interface addresses, CPU information and constants. | [os](https://github.com/tsoniclang/node-js/blob/main/docs/host/os.md) | `contract/cases/os` |
| values | `src/buffer.ts` | Check lengths and ranges before converting or copying bytes. | [buffer](https://github.com/tsoniclang/node-js/blob/main/docs/io/buffer.md) | `contract/cases/buffer` |
| values | `src/string_decoder.ts` | Keep incomplete input on the decoder between writes. | [string_decoder](https://github.com/tsoniclang/node-js/blob/main/docs/io/string_decoder.md) | `contract/cases/string_decoder` |
| delivery | `src/timers/promises.ts`, `src/timers.ts` | Schedule turns, deadlines and interval ticks on the program loop. | [timers](https://github.com/tsoniclang/node-js/blob/main/docs/io/timers.md) | `contract/cases/timers` |
| delivery | `src/events.ts` | Dispatch a registration snapshot in order and recheck membership before each call. | [events](https://github.com/tsoniclang/node-js/blob/main/docs/io/events.md) | `contract/cases/events` |
| delivery | `src/stream/consumers.ts`, `src/stream/promises.ts`, `src/stream.ts` | Share portable queues, watermarks, transforms and completion across all stream entry points. | [stream](https://github.com/tsoniclang/node-js/blob/main/docs/io/stream.md) | `contract/cases/stream` |
| services | `src/zlib.ts` | Bound each compression step and count output before appending a block. | [zlib](https://github.com/tsoniclang/node-js/blob/main/docs/io/zlib.md) | `contract/cases/zlib` |
| services | `src/fs/promises.ts`, `src/fs.ts` | Use the same host file operations for direct calls and jobs with owned inputs. | [fs](https://github.com/tsoniclang/node-js/blob/main/docs/io/fs.md) | `contract/cases/fs` |
| services | `src/process.ts` | Expose the program argument vector, environment, hooks, descriptors, status and measurements. | [process](https://github.com/tsoniclang/node-js/blob/main/docs/host/process.md) | `contract/cases/process` |
| services | `src/child_process.ts` | Launch once and hand each pipe to either its collector or its stream. | [child_process](https://github.com/tsoniclang/node-js/blob/main/docs/host/child_process.md) | `contract/cases/child_process` |
| services | `src/worker_threads.ts` | Send worker data and ordered messages over the inherited Unix socket. | [worker_threads](https://github.com/tsoniclang/node-js/blob/main/docs/host/worker_threads.md) | `contract/cases/worker_threads` |
| services | `src/tty.ts` | Use the standard descriptor and restore terminal settings on exit. | [tty](https://github.com/tsoniclang/node-js/blob/main/docs/io/tty.md) | `contract/cases/tty` |
| services | `src/readline.ts`, `src/readline/promises.ts` | Edit Unicode input, track display columns and retain bounded history. | [readline](https://github.com/tsoniclang/node-js/blob/main/docs/io/readline.md) | `contract/cases/readline` |
| services | `src/util.ts` | Keep portable formatting and conversion separate from the incremental legacy decoder. | [util](https://github.com/tsoniclang/node-js/blob/main/docs/host/util.md) | `contract/cases/util` |
| services | `src/perf_hooks.ts` | Measure monotonic time, dispatcher activity and delayed timer samples. | [perf_hooks](https://github.com/tsoniclang/node-js/blob/main/docs/host/perf_hooks.md) | `contract/cases/perf_hooks` |
| services | `src/console.ts` | Store counters, group depth and timings on the selected console. | [console](https://github.com/tsoniclang/node-js/blob/main/docs/host/console.md) | `contract/cases/console` |
| services | `src/crypto.ts` | Validate inputs and preserve the operation state across handle copies. | [crypto](https://github.com/tsoniclang/node-js/blob/main/docs/host/crypto.md) | `contract/cases/crypto` |
| services | `src/url.ts` | Parse in Tsonic and convert international host names in the provider. Update attached parameters in place. | [url](https://github.com/tsoniclang/node-js/blob/main/docs/host/url.md) | `contract/cases/url` |
| services | `src/querystring.ts` | Apply the legacy query escaping and repeated-key rules in Tsonic. | [querystring](https://github.com/tsoniclang/node-js/blob/main/docs/host/querystring.md) | `contract/cases/querystring` |
| network | `src/net.ts` | Select and retry addresses, then drive nonblocking reads and writes. | [net](https://github.com/tsoniclang/node-js/blob/main/docs/net/net.md) | `contract/cases/net` |
| network | `src/dns.ts`, `src/dns/promises.ts` | Separate system name lookup from resolver queries for individual record types. | [dns](https://github.com/tsoniclang/node-js/blob/main/docs/net/dns.md) | `contract/cases/dns` |
| network | `src/dgram.ts` | Keep the bound socket when changing its datagram peer. | [dgram](https://github.com/tsoniclang/node-js/blob/main/docs/net/dgram.md) | `contract/cases/dgram` |
| network | `src/tls.ts` | Run the handshake before publishing peer metadata and the selected protocol. | [tls](https://github.com/tsoniclang/node-js/blob/main/docs/net/tls.md) | `contract/cases/tls` |
| network | `src/http.ts` | Parse and frame HTTP/1 messages and manage connection leases. | [http](https://github.com/tsoniclang/node-js/blob/main/docs/net/http.md) | `contract/cases/http` |
| network | `src/https.ts` | Use the HTTP path with TLS and partition reuse by the secure options. | [https](https://github.com/tsoniclang/node-js/blob/main/docs/net/https.md) | `contract/cases/https` |
| network | `src/http2.ts` | Supply ordered frame events and let the portable driver grant stream credit. | [http2](https://github.com/tsoniclang/node-js/blob/main/docs/net/http2.md) | `contract/cases/http2` |

### Structure check

Run `npm run check:structure`. Verify internal module names and require
adjacent declarations and implementations for the rules files. Check
the shared network file set at the pinned globals-csharp revision. Its
native bytes may differ only in the provider namespace line. All other
shared inputs must match exactly. Pin the structure, package and SDK
parser checks themselves to that revision.

Group same-stem files with their directory. Permit at most 20 units in
each module or native test group. Exempt only public import names at
the root. Enforce the 600-line file limit and parse both native host
selections to check method length and signatures.

### Fixed inputs

Keep the portable signatures. The 16 wider native signatures in the HLD
follow fixed ABIs. They are the six shared imports (digest sign and verify
initializers, cipher initialization, getnameinfo and two deflateInit2_
bindings), posix_spawn, kevent, Scrypt, Pbkdf, c-ares Query, the two
nghttp2 submissions for headers and GOAWAY and the three frame callbacks
Field, Data and Read. A fixed signature for a variadic function may be
used only with an empty variadic part on Apple silicon.

### Source and test inventory

The `node-mojo` entry in [form.json](../form.json) lists every portable
source and rules file taken unchanged from that revision. The tables
below assign the remaining files to their module or test group. A native
file shared with the globals package has one row here. Its second pin
specifies the revision to compare, without assigning another owner.

Compare the portable paths plus all inventory rows with the full files
under `src/` and `test/` in both directions. Reject missing, additional
and duplicate entries. Exclude generated build directories. Check each
pin against its exact revision, independently of the current checkout.

#### Local declarations and rules

| File | Responsibility |
| --- | --- |
| `src/buffer.ts` | Convert Buffer inputs and dispatch UTF-8 through the program text provider. |
| `src/fs.rules.json` | Specify facts for synchronous filesystem operations. |
| `src/fs.ts` | Expose synchronous access to the provider including directory pages. |
| `src/fs/directory.rules.json` | Bind the two consuming array operations to the page owner. |
| `src/fs/directory.ts` | Declare the owned directory page and transfers of its arrays. |
| `src/fs/promises.rules.json` | Specify the task signatures and file job effects. |
| `src/fs/promises.ts` | Expose asynchronous file operations and unpack directory pages. |
| `src/network/tls.rules.json` | Specify the native session and asynchronous TLS operations. |
| `src/network/tls.ts` | Adapt the portable connection queue to SslStream sessions. |
| `src/os.rules.json` | Bind host measurements and snapshot readers. |
| `src/os.ts` | Convert the immutable machine snapshots into public OS values. |
| `src/path/lexical.rules.json` | Describe the borrowed text input and returned reduced path. |
| `src/path/lexical.ts` | Apply suffix and extension rules and delegate component reduction. |
| `src/system/host.rules.json` | Bind host selection and table access. |
| `src/system/host.ts` | Transfer error and signal rows through the host table. |
| `src/tls/handles.ts` | Prepare secure contexts, selection callbacks and server handles. |

#### Native sources

| File | Responsibility |
| --- | --- |
| `src/buffer.cs` | Check lengths, encode bytes and transcode text. |
| `src/child_process/spawn.cs` | Build the spawn actions and release temporary child descriptors. |
| `src/child_process/stream.cs` | Adapt nonblocking parent pipes to child streams and finish unread input. |
| `src/child_process/system.cs` | Prepare the child plan, transfer pipes and observe exit. |
| `src/console/state.cs` | Retain the default console state on the program thread. |
| `src/crypto/derivation.cs` | Apply cost and length checks and schedule key derivation jobs. |
| `src/crypto/evp.cs` | Own OpenSSL keys and contexts and translate provider failures. |
| `src/crypto/evp_native.cs` | Declare the fixed libcrypto entry points. |
| `src/crypto/evp_sign.cs` | Sign and verify final digests through OpenSSL. |
| `src/crypto/hash.cs` | Update and finalize hashes and keyed digests. |
| `src/crypto/keys.cs` | Import, generate and export keys and perform key agreement. |
| `src/crypto/native.cs` | Bind cipher and decipher construction, updates and final calls. |
| `src/crypto/openssl_hash.cs` | Supply incremental OpenSSL hashes outside the managed selection. |
| `src/crypto/random.cs` | Fill random buffers and obtain scalar random values. |
| `src/crypto/sign.cs` | Retain the running digest until a key is applied at finalization. |
| `src/crypto/state.cs` | Hold mutable operation state and enforce finalization. |
| `src/crypto/transform.cs` | Accept cipher input, additional data, tags and final blocks. |
| `src/dns/cares.cs` | Declare c-ares calls and their native data layouts. |
| `src/dns/native.cs` | Own resolver settings, queries and independent answer records. |
| `src/dns/pump.cs` | Drive each resolver channel through readiness, cancellation and timeout. |
| `src/events/registry.cs` | Register program hooks and recheck live listeners during delivery. |
| `src/events/signals.cs` | Post signal notifications to the program loop and retire the last registration. |
| `src/events/terminal.cs` | Preserve and restore terminal mode around raw input. |
| `src/events/transport.cs` | Refresh or cancel a scheduled turn and deliver uncaught failures. |
| `src/events/wake.cs` | Wake pending waiters when a portable event changes state. |
| `src/events/warning.cs` | Queue and flush process warnings. |
| `src/fs.cs` | Read paths, metadata and directory entries and perform synchronous file operations. |
| `src/fs/copy.cs` | Check entry identity, link policy and source kind before copying. |
| `src/fs/directory.cs` | Transfer the sorted name and kind arrays through a single directory page. |
| `src/fs/extra.cs` | Adapt optional metadata, access and ownership operations. |
| `src/fs/handle.cs` | Own an open file and coordinate positioned and sequential jobs. |
| `src/fs/inotify.cs` | Open watches, report queued names and wake pending readers on close. |
| `src/fs/promises.cs` | Transfer inputs to asynchronous file operations and publish results. |
| `src/fs/remove.cs` | Traverse and remove directory entries relative to retained descriptors. |
| `src/http/clock.cs` | Cache the UTC response date for the current second. |
| `src/http/pool.cs` | Track active sockets and idle connections by agent generation. |
| `src/http2/engine.cs` | Own the session, submit frames and transfer queued events. |
| `src/http2/frames.cs` | Copy borrowed header and data fields and retain outgoing body providers. |
| `src/http2/nghttp2.cs` | Declare session, frame and callback entry points. |
| `src/intl/icu.cs` | Supply the program's internationalization handle. |
| `src/net/options.cs` | Hold the address-family preference and connection attempt limit. |
| `src/network/address.cs` | Convert socket addresses and ports without losing the address family. |
| `src/network/context.cs` | Build TLS contexts and enforce protocol and certificate policies. |
| `src/network/framing.cs` | Find the contiguous ASCII prefix of a byte span. |
| `src/network/options.cs` | Configure socket flags, multicast memberships and buffer sizes. |
| `src/network/path.cs` | Keep the bound Unix path associated with its original directory. |
| `src/network/pool.cs` | Select eligible idle connections, enforce limits and expire or close entries. |
| `src/network/socket.cs` | Own descriptors and perform nonblocking stream and datagram operations. |
| `src/network/tls.cs` | Own negotiated sessions, handle the handshake and transfer encrypted traffic. |
| `src/os.cs` | Obtain processor, memory, user and interface information. |
| `src/path/lexical.cs` | Compact UTF-16 path components without growing the input. |
| `src/perf_hooks/samples.cs` | Read utilization and maintain delay samples. |
| `src/performance/clock.cs` | Expose the program clock, observer registrations and timeline. |
| `src/process.cs` | Expose argument, environment and exit state to the program. |
| `src/process/accounts.cs` | Resolve user and group identities and handle credential changes. |
| `src/process/cgroup.cs` | Resolve the Linux memory controller and visible ancestor limits. |
| `src/process/metrics.cs` | Sample CPU, memory, process age and resource counters. |
| `src/process/native.cs` | Adapt standard descriptors, terminal status and output. |
| `src/process/title.cs` | Keep the full process title and truncate only the native thread name. |
| `src/readline/edit.cs` | Maintain the edit buffer, selection, cursor and history. |
| `src/readline/platform.cs` | Bind the line editor and terminal column measurements. |
| `src/stream.cs` | Read and change default watermarks. |
| `src/stream/native.cs` | Give each adoption its own read, pause and close state. |
| `src/stream/readiness.cs` | Wait for descriptor readiness and observe a detached stream. |
| `src/streams/compression.cs` | Bind the shared zlib engine and expose CRC and dictionary operations. |
| `src/streams/input.cs` | Track the current input block, consumption, final state and error. |
| `src/string_decoder.cs` | Decode complete spans and retain an unfinished sequence. |
| `src/system/Bundled.cs` | Locate a required packaged native library beside the program. |
| `src/system/DarwinQueue.cs` | Register Darwin queue events and return owned handles. |
| `src/system/DescriptorWait.cs` | Serialize poll registrations, wakeups and waiter retirement. |
| `src/system/Descriptors.cs` | Duplicate and configure descriptors for nonblocking ownership. |
| `src/system/Dispatch.cs` | Attach service state and shutdown actions to the program dispatcher. |
| `src/system/HostError.cs` | Map host codes and socket failures to public error names. |
| `src/system/Kept.cs` | Retain a pending dispatcher operation until delivery or shutdown. |
| `src/system/context.cs` | Read the working directory, environment and worker context. |
| `src/system/environment.cs` | Synchronize environment access and produce child snapshots. |
| `src/system/host.cs` | Expose host selection, error names and signal constants. |
| `src/system/worker.cs` | Own worker startup metadata, verify parent identity and take the inherited channel once. |
| `src/text/base64.cs` | Convert byte arrays to and from base64. |
| `src/text/join.cs` | Join byte spans with checked lengths. |
| `src/timers.cs` | Arm, refresh and cancel program callbacks. |
| `src/timers/handles.cs` | Share timer registration, cancellation and reference state. |
| `src/timers/tokens.cs` | Bind public timeout and immediate handles to their registrations. |
| `src/timers/wait.cs` | Deliver one-shot waits and count pending interval ticks. |
| `src/tls.cs` | Report negotiated protocol, cipher and peer certificate data. |
| `src/tls/handles.cs` | Retain prepared secure contexts. |
| `src/tls/peer.cs` | Decode peer names and alternative names in encoded order. |
| `src/url/host.cs` | Convert host labels between ASCII and Unicode. |
| `src/url/params.cs` | Maintain URL fields and the attached parameter sequence. |
| `src/util/decoder.cs` | Preserve state while decoding legacy encodings. |
| `src/worker_threads/endpoint.cs` | Coordinate each port's reader, writer and pending messages. |
| `src/worker_threads/frames.cs` | Frame messages and track descriptor positions in buffered data. |
| `src/worker_threads/native.cs` | Create ports, expose parent data and register broadcast channels. |
| `src/worker_threads/transport.cs` | Pass and receive descriptors and retain outstanding Darwin transfers. |
| `src/zlib/filters.cs` | Drive bounded Brotli and Zstandard operations. |
| `src/zlib/native.cs` | Select the codec and connect synchronous and worker steps. |

#### Test files

| File | Responsibility |
| --- | --- |
| `test/support/Command.cs` | Exercise command paths, symlinks, program arguments and file data. |
| `test/cost/http.cs` | Measure direct HTTP operations with paired inputs. |
| `test/cost/node.cs` | Measure direct Node operations with paired inputs. |
| `test/architecture/limits/Program.cs` | Parse both host selections and enforce signature and method limits. |
| `test/architecture/limits/limits.csproj` | Select the installed SDK parser for the limits check. |
| `test/native/codecs/Crypto.cs` | Exercise cipher, key and derivation operations. |
| `test/native/codecs/CryptoHash.cs` | Exercise digest updates and finalization. |
| `test/native/codecs/Zlib.cs` | Exercise block processing, output limits and codec completion. |
| `test/native/codecs/buffer.cs` | Check byte and text conversions. |
| `test/native/codecs/string_decoder.cs` | Check split input and final decoder output. |
| `test/native/network/Datagram.cs` | Exercise datagram peer and socket behavior. |
| `test/native/network/DnsProbe.cs` | Check resolver replies, failures and channel lifetime. |
| `test/native/network/Http2.cs` | Exercise session callbacks, frames and shutdown. |
| `test/native/network/NetOptions.cs` | Check address-family defaults and selection limits. |
| `test/native/network/Network.cs` | Exercise local socket communication and readiness. |
| `test/native/network/Pool.cs` | Check connection reuse, expiry and shutdown. |
| `test/native/network/Tls.cs` | Check negotiation and secure data transfer. |
| `test/native/network/Url.cs` | Check URL and parameter handles. |
| `test/native/system/Child.cs` | Exercise process launch and captured pipes. |
| `test/native/system/Environment.cs` | Check environment updates and child snapshots. |
| `test/native/system/FileErrors.cs` | Check filesystem error paths and codes. |
| `test/native/system/FileWatch.cs` | Check notification delivery and close. |
| `test/native/system/Files.cs` | Exercise file metadata, content and directory access. |
| `test/native/system/FilesFindings.cs` | Check file regressions across direct and asynchronous operations. |
| `test/native/system/Interrupt.cs` | Check interrupted waits and their completion. |
| `test/native/system/Listeners.cs` | Exercise registration and removal during delivery. |
| `test/native/system/OperatingSystem.cs` | Check snapshots, host values and resource limits. |
| `test/native/system/Paths.cs` | Check path dialects and reduced components. |
| `test/native/system/PerfHooks.cs` | Check counters, delay samples and observer delivery when the current context changes. |
| `test/native/system/Standard.cs` | Exercise standard descriptors and terminal state. |
| `test/native/system/TimerWait.cs` | Check pending timers and cancellation. |
| `test/native/system/WatchOrder.cs` | Check delivery order for queued filesystem events. |
| `test/native/system/Worker.cs` | Exercise message ports and worker handoff. |
| `test/native/system/WriteFailure.cs` | Check write errors and retained stream state. |
| `test/native/terminal/readline.cs` | Exercise line editing and measured columns. |
| `test/native/terminal/util.cs` | Exercise legacy text conversion. |
| `test/architecture/package.mjs` | Verify native release stamps, licences and architecture. |
| `test/architecture/native/approved.tsv` | Record exact source approvals and their reasons. |
| `test/architecture/native/remaining.tsv` | Freeze the unapproved source inventory. |
| `test/architecture/structure.mjs` | Check pins, namespaces, module units and the file inventory. |

## 3. Native rules

Build [node-csharp.csproj](../node-csharp.csproj) as a project reference.
Compile only `src/**/*.cs` under `tsonic.node_csharp`. Keep trimming and
NativeAOT analysis enabled and treat warnings as errors. The installed
package and source stem determine the native declaration binding.
Resolve the checked receiver, argument and failure facts before calling
a provider. A handle is used only by the package that created it.

Transfer arrays with typed results when a provider must return a variable
number of entries. Never resize a borrowed Tsonic list. In particular
the same `DirectoryPage` owns names and kinds for sync and async results.
Take each array once, preserving index correspondence. The OS snapshots
use immutable pages. Release a page even on early return.

## 4. Operations and failures

### Dispatch and event delivery

Create one registry per program dispatcher. Snapshot registrations in
order, skip removed entries and retain an active listener until its
return. Signal handlers post to the dispatcher. The final removal ends
the registration and wakes a pending reader. Flush warnings before
`beforeExit` and restore terminal state during shutdown. A timer or
descriptor can wake the program. Main and background work determine its
lifetime. A timer handle shares cancellation and unread interval ticks.

Each performance observer uses the program loop captured at registration
for both delivery and shutdown. Recording can run on any thread. Post one
notification per batch to the registered loop even if the current
synchronization context changes. Preserve entry order within each batch.

Start a poll thread and interrupt pipe on the first descriptor wait of
the program. Append under the waiter lock and coalesce wake bytes.
Retry interrupted operations against the original deadline. Only the
waiter retires subscriptions and retained handles after poll returns.
Wake it on shutdown and cancel outstanding requests.

### Values and process context

Use the shared UTF-8 conversion for Buffer.from and the block encoders
for canonical inputs. Permit mixed base64 alphabets before the first
pad. Keep at most three incomplete input bytes in the incremental
decoder. Enforce the CLR string limit and Array.MaxLength separately.
Use ICU converters for legacy text. Edit Unicode scalars and release
the private column-width locale when the editor closes.

Use the selected POSIX or Windows root and suffix rules. Reduce UTF-16
path components without exceeding input length. Reuse unchanged input,
use stack storage up to 256 units and return rented storage on every exit.
Read the current directory live. Synchronize environment access and
child snapshots. Flush standard output and error writes before return.
Only the main thread updates host exit status.

Resolve accounts once for both process and OS. Omit inactive interfaces.
On Linux use CPU affinity and CLOCK_BOOTTIME. Take the least finite
controller limit across visible ancestors and apply each ancestor's
usage before bounding available bytes by MemAvailable or sysinfo.
On Darwin sample free, inactive and purgeable pages together and report
only free pages for os.freemem. Release acquired Mach ports and arrays.
Keep the full process title when truncating the native thread name.
For loop utilization compare monotonic time and dispatcher idle time
from the same program. Keep eleven significant bits for delay samples.

### Files and streams

Use one FileStream per open file. Closing rejects new calls and waits
for existing users. Use the shared kernel cursor unless a position is
given. Explicit positions use RandomAccess or pread and pwrite to
preserve pipe errors. Recheck reopened append identity. Preserve Linux
append and Darwin positioned-write behavior. Sort directory bytes before
decoding names. Apply that order to kinds. Check device and inode before
copy. An alias succeeds for copyFile and fails for cp. Preserve original
times only when requested.

A stream closes only the file it owns. Standard descriptors stay open.
After open retry the first read before sleeping. Apply the inclusive end
even without a start. On error release an automatic handle before waking
a waiter. Manual close leaves the handle and stored failure with its
caller. Cancel a pending adoption on shutdown. Drain accepted watch
events before errors. For individual files, bind inotify or EVFILT_VNODE
to the watched entry so a new entry at the same path cannot replace it.

### Child processes and message ports

Select descriptors and working directory in posix_spawn actions without
changing the parent. Only parent pipe ends are nonblocking. Watch a
Linux process descriptor or a Darwin process event. Poll input, output,
error, exit and one deadline through collection. Reaping cannot discard
captured output. On timeout or overflow interrupt only the collector's
pipes. A transferred stream keeps its own pipe.

When a worker starts another invocation of this program, the worker
provider selects the absolute dotnet host of the loaded shared runtime,
its runtime version and the on-disk entry assembly. Use a private argument
prefix for this launch. After the existing parent and socket checks, expose
the original executable and worker argument vector through process.execPath
and process.argv. A nested invocation follows the same rule. The executable
in a spawn plan is the first argument, including after selecting the host.

Leave the requested environment untouched. Runtime discovery must never
add a variable to the program, a thread or a child process. Keep ordinary
executable launch for other programs, self-contained deployments, NativeAOT
and single files. A framework-dependent single file has no separate entry
assembly and still requires runtime discovery by its own app host.

Validate the inherited worker channel against both the peer and actual
parent, then take it once. Observe the parent until loop shutdown.
Deliver initial worker data before messages. Keep one reader, one writer
and one FIFO per endpoint. Read a one-byte tag and little-endian uint32
length, then the complete frame. Port transfer adds counted unread bytes,
unsent bytes and descriptor positions. `0xffffffff` denotes reader state.
Validate ordered output offsets and the maximum of 253 descriptors
before handoff. On acceptance stop the old endpoint and resume inherited
writes before new messages. Keep the dispatch payload live throughout
delivery. Copy byte data at send and give each listener a separate array.
Darwin retains outstanding descriptors until the receipt pipe reaches EOF.

### Resolution and transport

Validate each resolver address and optional decimal port before changing
the list. Snapshot settings per c-ares query. Drive sockets and deadlines
on the waiter and wake both waits on cancellation. Destroy the channel
before publishing a detached answer, including on shutdown.

Use portable URL parsing with UTS 46 for host names. Preserve an attached
parameter handle through URL replacement. Keep retries in Tsonic and
serialize secure traffic through the connection queue. Disconnecting a
datagram peer preserves the socket and receiver. Prefer dual stack for
IPv6 when permitted. Deliver SNI selection on the dispatcher. SslStream
does not supply the peer protocol list to an ALPN callback. Reject such
a callback at server construction. Check negotiated cipher and protocol
against policy before exposing either endpoint. Preserve the encoded
order of peer attributes.

Track HTTP active sockets and reusable connections under their agent.
Detach each completed lease before pooling. Destruction closes active
sockets in reverse order and advances the generation. Never pool a
connection from an older generation. Retain global agents through loop
shutdown. Managers and leases own custom agents. Timer and shutdown
references to idle pools are weak.

An HTTP/2 session closing its own socket ends a pending receive quietly.
Other readers still report premature closure. Check the session state
after the read before feeding received data or handling peer EOF.

nghttp2 callbacks may only copy fields or payload into ordered events.
Release the session before freeing its callback context. Return
connection credit after input processing and stream credit as the
portable consumer reads. Keep the submitted body rooted until the last
chunk or stream close.

### Stateful operations

Choose the algorithm provider before updating the handle. Borrow the
HMAC key only for creation. A digest releases that keyed state and
further HMAC reads return empty bytes. A repeated hash finalization
fails. A decipher may return bytes on update. Treat them as authenticated
only after finalization succeeds.

An async codec step retains its input and state through completion.
Reuse a cleared scratch block for whole-input calls and check the output
limit before every append. Stop Brotli at the first complete stream.
For Zstandard preserve up to three undecided bytes at a frame boundary
and resume the next valid or skippable frame across writes.

## 5. Native dependencies

Use .NET 11 for managed incremental hashes, supported keys, the random
source, SslStream, Brotli and Zstandard. Use the pinned zlib adapter
for zlib formats, CRC and dictionaries. Use OpenSSL 3 for remaining
key types, digests, scrypt and cipher modes requiring its streaming API.
Use the shared host ICU conversion service and libc for column widths.

`native/releases.json` pins sources. `native/build.mjs` verifies hashes
and prepares c-ares and nghttp2 1.69 or later for each host. Apply
`native/linux.json` for the common glibc 2.27 inputs. Reject newer
symbol dependencies. Include both licences. On Linux resolve system
libcrypto.so.3. On macOS use the same libcrypto asset as globals-csharp.
Copy the selected runtime assets beside the program at build and publish
including NativeAOT. Resolve bundled files there on first use and name
the failing operation and missing file in the error.

## 6. Tests

### Source and dependency checks

Use the shared source check in `libs/test/architecture/native.mjs`.
Run `npm run check:native` with the libraries repository next to this
one or set `TSONIC_LIBS` to that checkout. Freeze unapproved content by
digest and line count. Never admit a new entry in the replacement list.
The publication check rejects remaining files shipped by this package.

Run the native source check from the architecture test. Inventory tracked
and unignored new files across the repository, including tests. Compare
each C#, Rust and Mojo source against one of two disjoint lists under
`test/architecture/native/`. The approved list starts empty. A future
entry must name its exact file, purpose, reason ets cannot implement it
and the recorded approval of all three core reviewers. The replacement
list records the existing paths and line counts. It can only shrink.
Check it against the base revision so a new path or a raised limit cannot
pass by being added to the list. Require the recorded count to match the
file. Report missing, unexpected and changed files. Reject handwritten C.
Compiler output in ignored build directories is outside the inventory.

List the direct and indirect dependencies of each shipping configuration.
Check package identity, provenance and resolved version against the
approved graph, including native artifacts outside the package manager.
An unrecognized dependency or missing evidence fails verification.

### Contract checks

Run node-js clients for each public entry, comparing failure codes,
output and completion. Include directory-page ordering in direct and
promise calls, canceled waits, active agent destruction and expiry of
a released custom agent. Run the command probe on real filesystem input.

### Native controls

Use the native codec, network, system and terminal groups for direct
provider behavior on both hosts. Run the SDK checks for both host
selections. Launch a worker with a replacement environment on a user-local
runtime. Verify the executable, argument vector, parent identity, messages
and the environment seen by the worker and its own ordinary child.
Exercise absent, empty and explicitly supplied runtime roots.
Independently verify release stamps, versions, binary and
licence digests and architecture before packing.

### Paired measurements

Use the cost programs with the same inputs and observation points as
the corresponding Tsonic client. Count the emitted client separately
from provider and runtime files. Record any difference in completion.

## Native service lifetime

Keep the registry and service roots with their program dispatcher.
Cancellation retires timer waits and wakes the poll thread. Weakly track
ports, drain accepted writes on explicit close and release all queued
descriptors of live endpoints at shutdown.

## Native resource lifetime

Follow target part 06. Every platform owner supports immediate Dispose.
A consuming operation assumes its remaining release responsibility.
Release the root of a managed-only record when the owner ends. Keep
SafeHandles and callback contexts through the last operation that can
use them. Never close a borrowed stream descriptor on detachment.
