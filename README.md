# @tsonic/node-csharp

This package provides the Tsonic `node:` modules for .NET 11 on Linux x64
and macOS on Apple silicon. Reference `node-csharp.csproj` from the program.
The project copies the native libraries for the selected runtime beside
the program on build and publish, including NativeAOT.

DNS and HTTP/2 need no separate installation. The package includes c-ares
and nghttp2. macOS builds use libcrypto 3 from @tsonic/globals-csharp for operations outside
.NET cryptography. Linux uses the system libcrypto.so.3. Install an updated
package to receive fixes for bundled libraries. See [host differences](docs/differences.md).

To prepare a package from source, keep globals-csharp beside this repository.
Run `npm run build:native` on each supported host with a C toolchain, make,
pkg-config, Perl, curl and tar. Linux also needs GCC and dpkg-deb to unpack the checksummed build inputs in `native/linux.json`. The sysroot stays under `.temp`. Collect both runtime folders before running
`node test/package.mjs` in each repository. The release pins and checksums
are in `native/releases.json`. The generated binaries stay out of Git.
