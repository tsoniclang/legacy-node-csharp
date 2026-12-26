# @tsonic/node-csharp

This first slice provides the synchronous imports used by the Tsonic
command. Reference node-csharp.csproj from a net11.0 project. Paths follow
POSIX rules, text files use UTF-8, and the process streams support text
writes. The package is private while the remaining modules are pending.

The public signatures and portable path functions follow node-mojo.
The native filesystem boundary uses .NET and libc on Linux and macOS arm64.
The test program takes the single argument `check`.
