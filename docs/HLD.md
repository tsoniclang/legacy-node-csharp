# Node modules for C#

The node: package uses the Tsonic modules and checked facts recorded in form.json. Its .NET 11 project compiles only the provider and enables trimming and AOT diagnostics. The SDK resolves it as a project reference. The structure check compares shared source bytes with their recorded commits.

Keep the command's synchronous file, path and process signatures. Path parsing is lexical. File metadata and symbolic links use the host filesystem. Standard output and error writes flush before returning.

## Timers and incremental decoding

Share the program dispatcher and timer handle with globals. An interval stores unread ticks. Releasing a pending timer on program shutdown cancels its task. Keep at most three bytes across decoder calls, and decode a complete span without copying when no bytes preceded it.

## Buffer

Use the block encoders on canonical input. Buffer accepts mixed base64 alphabets and ignores non-digits before the first pad. Transcoding replaces high ASCII with the replacement scalar except when widening to UTF-16. A malformed Unicode source fails when converting directly between UTF-8 and UTF-16.

The [CLR string limit](https://github.com/dotnet/runtime/blob/main/src/libraries/System.Private.CoreLib/src/System/String.cs) is 0x3fffffdf UTF-16 units. Report Array.MaxLength for byte buffers. These are the carriers that cross the .NET provider boundary.

## Paths and program context

Use the portable POSIX and Windows path algorithms. Working directory is a live process property. Environment reads and child snapshots share one locked table. A worker checks both the peer process of its inherited socket and the actual parent before taking the channel once. Process.WaitForExitAsync watches that parent until the program loop ends.

Use fixed-argument interop. On Apple silicon a C variadic argument goes on the stack, so a fixed .NET signature may only call such a function when the variable part is empty.

## URL and connection providers

Use the portable URL parsers and the same UTS 46 service as globals. URL replacement updates an attached search-parameter handle in place. The address, socket, pool and TLS providers are shared with globals at the pin in form.json. The connection queue owns serialization, with the asynchronous SslStream operations behind the TLS declarations.
